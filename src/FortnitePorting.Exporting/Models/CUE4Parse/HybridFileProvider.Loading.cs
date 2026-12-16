using System.Net.Http.Headers;
using CUE4Parse.Encryption.Aes;
using CUE4Parse.MappingsProvider.Usmap;
using CUE4Parse.UE4.AssetRegistry;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Versions;
using CUE4Parse.Utils;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Installation;
using FortnitePorting.Shared.Extensions;
using Serilog;
using UE4Config.Parsing;

namespace FortnitePorting.Models.CUE4Parse;

public partial class HybridFileProvider
{
    public const EGame LATEST_GAME_VERSION = EGame.GAME_UE6_0;

    private static readonly List<DirectoryInfo> InstalledBundleDirectories =
    [
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame", "Saved", "PersistentDownloadDir", "GameCustom", "InstalledBundles"))
    ];

    public InstallationSettings Installation { get; private set; } = new();

    public static HybridFileProvider Create(InstallationSettings installation)
    {
        var provider = installation.FortniteVersion switch
        {
            EFortniteVersion.LatestOnDemand => new HybridFileProvider(new VersionContainer(LATEST_GAME_VERSION)),
            EFortniteVersion.LatestInstalled => new HybridFileProvider(installation.ArchiveDirectory, InstalledBundleDirectories, new VersionContainer(LATEST_GAME_VERSION)),
            _ => new HybridFileProvider(installation.ArchiveDirectory, [], new VersionContainer(installation.UnrealVersion)),
        };

        provider.Installation = installation;
        provider.LoadOnDemandTocs = installation.TextureStreaming;
        provider.LoadExtraDirectories = installation.LoadInstalledBundles;
        provider.ReadNaniteData = installation.LoadNaniteData;
        return provider;
    }

    public static IoStoreOnDemandOptions CreateOnDemandOptions(DirectoryInfo cacheFolder, string? epicToken, TimeSpan timeout) => new()
    {
        ChunkHostUri = new Uri("https://egdownload.fastly-edge.com/", UriKind.Absolute),
        ChunkCacheDirectory = cacheFolder,
        Authorization = new AuthenticationHeaderValue("Bearer", epicToken),
        Timeout = timeout
    };

    public static string ParseTocPath(string onDemandText)
    {
        if (string.IsNullOrEmpty(onDemandText)) return string.Empty;

        var onDemandIni = new ConfigIni();
        onDemandIni.Read(new StringReader(onDemandText));
        return onDemandIni
            .Sections.FirstOrDefault(section => section.Name?.Equals("Endpoint") ?? false)?
            .Tokens.OfType<InstructionToken>().FirstOrDefault(token => token.Key.Equals("TocPath"))?
            .Value.Replace("\"", string.Empty) ?? string.Empty;
    }

    public async Task<string> GetInstalledTocPathAsync()
    {
        var onDemandPath = Path.Combine(Installation.ArchiveDirectory, @"..\..\..\Cloud\IoStoreOnDemand.ini");
        return File.Exists(onDemandPath) ? ParseTocPath(await File.ReadAllTextAsync(onDemandPath)) : string.Empty;
    }

    public async Task LoadTextureStreamingAsync(string tocPath, DirectoryInfo cacheFolder, Func<string, string, Task<FileInfo?>> download)
    {
        Log.Information("Found toc path: {tocPath}", tocPath);

        var tocName = tocPath.SubstringAfterLast("/");
        var onDemandFile = new FileInfo(Path.Combine(cacheFolder.FullName, tocName));
        if (!onDemandFile.Exists || onDemandFile.Length == 0)
        {
            await download($"https://download.epicgames.com/{tocPath}", onDemandFile.FullName);
        }

        await RegisterVfsAsync(new IoChunkToc(onDemandFile.FullName, Versions));
        await MountAsync();
    }

    public async Task LoadKeysAsync(FortniteVersionKeys? keys)
    {
        switch (Installation.FortniteVersion)
        {
            case EFortniteVersion.LatestInstalled:
            case EFortniteVersion.LatestOnDemand:
            {
                if (keys?.MainKey is null)
                {
                    await LoadLocalKeysAsync();
                    break;
                }

                Log.Information("Submitting Main Key {Key}", keys.MainKey.Key);
                await SubmitKeyAsync(new FGuid(), new FAesKey(keys.MainKey.Key));

                foreach (var key in keys.ExtraKeys)
                {
                    Log.Information("Submitting Dynamic Key {Key} with GUID {Guid}", key.Key, key.GUID);
                    await SubmitKeyAsync(new FGuid(key.GUID), new FAesKey(key.Key));
                }

                await LoadLocalExtraKeysAsync();

                break;
            }
            default:
            {
                await LoadLocalKeysAsync();
                break;
            }
        }
    }

    private async Task LoadLocalKeysAsync()
    {
        var mainEncryptionKey = string.IsNullOrWhiteSpace(Installation.MainKey) ? new FAesKey(new byte[32]) : new FAesKey(Installation.MainKey);

        Log.Information("Submitting Local Main Key {Key}", mainEncryptionKey.KeyString);
        await SubmitKeyAsync(new FGuid(), mainEncryptionKey);

        await LoadLocalExtraKeysAsync();
    }

    private async Task LoadLocalExtraKeysAsync()
    {
        foreach (var vfs in UnloadedVfs.ToArray())
        {
            foreach (var extraKey in Installation.ExtraKeys)
            {
                if (string.IsNullOrWhiteSpace(extraKey)) continue;

                var extraEncryptionKey = new FAesKey(extraKey);
                if (!vfs.TestAesKey(extraEncryptionKey)) continue;

                Log.Information("Submitting Local Extra Key {Key} with GUID {Guid} for {FileName}", extraEncryptionKey, vfs.EncryptionKeyGuid, vfs.Name);
                await SubmitKeyAsync(vfs.EncryptionKeyGuid, extraEncryptionKey);
            }
        }
    }

    public bool LoadVirtualPathsAndCulture()
    {
        LoadVirtualPaths();
        PostMount();

        return Installation.GameLanguage is ELanguage.English || TryChangeCulture(GetLanguageCode(Installation.GameLanguage));
    }

    public async Task LoadMappingsAsync(FortniteVersionMappings? mappings, DirectoryInfo dataFolder, Func<string, string, Task<FileInfo?>> download)
    {
        var mappingsPath = Installation.FortniteVersion switch
        {
            EFortniteVersion.LatestInstalled or EFortniteVersion.LatestOnDemand => await GetEndpointMappingsAsync(mappings, dataFolder, download) ?? GetLocalMappings(dataFolder),
            _ when Installation.UseMappingsFile && File.Exists(Installation.MappingsFile) => Installation.MappingsFile,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(mappingsPath))
        {
            Log.Information("Failed to load mappings, path is empty");
            return;
        }

        MappingsContainer = new FileUsmapTypeMappingsProvider(mappingsPath, StringComparer.Ordinal);
        Log.Information("Loaded Mappings: {Path}", mappingsPath);
    }

    private static async Task<string?> GetEndpointMappingsAsync(FortniteVersionMappings? mappings, DirectoryInfo dataFolder, Func<string, string, Task<FileInfo?>> download)
    {
        if (mappings?.Url is null) return null;

        var mappingsFilePath = Path.Combine(dataFolder.FullName, mappings.Url.SubstringAfterLast("/"));
        if (File.Exists(mappingsFilePath) && new FileInfo(mappingsFilePath).GetFileHashMD5().Equals(mappings.Md5Hash))
            return mappingsFilePath;

        var createdFile = await download(mappings.Url, mappingsFilePath);
        if (createdFile is not { Exists: true }) return null;

        File.SetCreationTime(mappingsFilePath, DateTime.Now);

        return mappingsFilePath;
    }

    private static string? GetLocalMappings(DirectoryInfo dataFolder)
    {
        var usmapFiles = dataFolder.GetFiles("*.usmap");
        if (usmapFiles.Length <= 0) return null;

        var latestUsmap = usmapFiles.MaxBy(x => x.CreationTime);
        return latestUsmap?.FullName;
    }

    public async Task<List<FPartialAssetData>> LoadAssetRegistriesAsync()
    {
        var assetDatas = new List<FPartialAssetData>();
        var assetRegistries = Files
            .Where(x => x.Key.Contains("AssetRegistry", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var (path, file) in assetRegistries)
        {
            if (!path.EndsWith(".bin")) continue;
            if (path.Contains("Editor", StringComparison.OrdinalIgnoreCase)) continue;

            StatusChanged?.Invoke($"Loading {file.Path}");
            var assetArchive = await file.SafeCreateReaderAsync();
            if (assetArchive is null) continue;

            try
            {
                var assetRegistry = new FPartialAssetRegistryState(assetArchive);
                assetDatas.AddRange(assetRegistry.PreallocatedAssetDataBuffers);
                Log.Information("Loaded Asset Registry: {FilePath}", file.Path);
            }
            catch (Exception e)
            {
                Log.Warning("Failed to load asset registry: {FilePath}", file.Path);
                Log.Error(e.ToString());
            }
        }

        return assetDatas;
    }
}
