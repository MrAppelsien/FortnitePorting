using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Objects.Core.Math;
using FortnitePorting.CUE4Parse.Models.Fortnite.GameFeature;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Providers;
using FortnitePorting.Models.CUE4Parse;
using Serilog;

namespace FortnitePorting.Cli;

public class GameFiles(HybridFileProvider provider, AppFolders folders) : IExportAssetProvider, IDisposable
{
    public AbstractVfsFileProvider Provider => provider;
    public List<FPartialAssetData> AssetRegistry { get; } = [];
    public List<UAnimMontage> MaleLobbyMontages { get; } = [];
    public List<UAnimMontage> FemaleLobbyMontages { get; } = [];
    public Dictionary<int, FColor> BeanstalkColors { get; } = [];
    public Dictionary<int, FLinearColor> BeanstalkMaterialProps { get; } = [];
    public Dictionary<int, FVector> BeanstalkAtlasTextureUVs { get; } = [];
    public FileInfo BinkaDecoderFile => folders.BinkaDecoder;
    public FileInfo RadaDecoderFile => folders.RadaDecoder;
    public FileInfo VgmStreamFile => folders.VgmStream;

    public static async Task<GameFiles> LoadAsync(CliSettings settings)
    {
        var installation = settings.Installation;
        if (installation.FortniteVersion is EFortniteVersion.LatestOnDemand)
            throw new NotSupportedException("On-demand installations aren't supported by the CLI: use an installed one.");

        if (!Directory.Exists(installation.ArchiveDirectory))
            throw new DirectoryNotFoundException($"The archive directory {installation.ArchiveDirectory} does not exist: set it in Fortnite Porting's installation settings.");

        var folders = settings.Folders;
        folders.Data.Create();
        folders.Cache.Create();

        ObjectTypeRegistry.RegisterEngine(typeof(UFortGameFeatureData).Assembly);

        var files = new GameFiles(HybridFileProvider.Create(installation), folders);
        try
        {
            await files.MountAsync(settings.RequestTimeout);
            return files;
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    private async Task MountAsync(TimeSpan requestTimeout)
    {
        var installation = provider.Installation;
        provider.StatusChanged += status => Log.Debug("{Status}", status);

        var version = installation.FortniteVersion is EFortniteVersion.LatestInstalled ? await ApiClient.FortniteVersionAsync() : null;
        Log.Information("Fortnite {Version}, archive {Path}", version?.Version ?? installation.UnrealVersion.ToString(), installation.ArchiveDirectory);

        if (installation.TextureStreaming)
            provider.OnDemandOptions = HybridFileProvider.CreateOnDemandOptions(folders.Cache, (await ApiClient.EpicAuthTokenAsync())?.Token, requestTimeout);

        await provider.InitializeAsync();

        if (installation.TextureStreaming)
        {
            try
            {
                if (await provider.GetInstalledTocPathAsync() is { Length: > 0 } tocPath)
                    await provider.LoadTextureStreamingAsync(tocPath, folders.Cache, ApiClient.DownloadFileAsync);
            }
            catch (Exception e)
            {
                Log.Warning("Texture streaming failed, exporting without streamed textures: {Message}", e.Message);
            }
        }

        await provider.LoadKeysAsync(version?.Keys);

        if (!provider.LoadVirtualPathsAndCulture())
            Log.Warning("Failed to load language {Language}", installation.GameLanguage);

        await provider.LoadMappingsAsync(version?.Mappings, folders.Data, ApiClient.DownloadFileAsync);
        await this.LoadExportAssetsAsync();
        AssetRegistry.AddRange(await provider.LoadAssetRegistriesAsync());
    }

    public void Dispose() => provider.Dispose();
}
