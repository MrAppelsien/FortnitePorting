using CUE4Parse.UE4.Versions;
using Newtonsoft.Json;

namespace FortnitePorting.Models.Installation;

public record InstallationSettings
{
    public EFortniteVersion FortniteVersion { get; init; } = EFortniteVersion.LatestInstalled;
    public string ArchiveDirectory { get; init; } = string.Empty;
    public EGame UnrealVersion { get; init; } = EGame.GAME_UE6_0;
    public ELanguage GameLanguage { get; init; } = ELanguage.English;
    public bool UseTextureStreaming { get; init; } = true;
    public bool LoadInstalledBundles { get; init; } = true;
    public bool LoadNaniteData { get; init; } = true;
    public bool UseMappingsFile { get; init; }
    public string MappingsFile { get; init; } = string.Empty;
    [JsonIgnore] public string MainKey { get; init; } = string.Empty;
    [JsonIgnore] public string[] ExtraKeys { get; init; } = [];

    public bool TextureStreaming => FortniteVersion is EFortniteVersion.LatestInstalled && UseTextureStreaming;
}
