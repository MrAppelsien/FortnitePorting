using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Models.Installation;
using Newtonsoft.Json.Linq;

namespace FortnitePorting.Cli;

public class CliSettings
{
    private readonly JObject _settings;

    private CliSettings(JObject settings)
    {
        _settings = settings;

        var profiles = settings.SelectToken("Installation.Profiles")?.Children<JObject>().ToArray() ?? [];
        var profile = profiles.FirstOrDefault(profile => profile.Value<bool>("IsSelected"))
                      ?? profiles.FirstOrDefault()
                      ?? throw new InvalidOperationException("The settings have no installation profile: set one up in Fortnite Porting first.");
        Installation = profile.ToObject<InstallationSettings>()! with
        {
            MainKey = profile.SelectToken("MainKey.KeyString")?.Value<string>() ?? string.Empty,
            ExtraKeys = profile["ExtraKeys"]?.Children<JObject>().Select(key => key.Value<string>("KeyString")).OfType<string>().ToArray() ?? []
        };

        var application = settings["Application"];
        Folders = AppFolders.For(application?.Value<bool>("UseAppDataPath") is true, application?.Value<string>("AppDataPath"));
        AssetsRoot = Folders.AssetsRoot(application?.Value<bool>("UseAssetsPath") is true, application?.Value<string>("AssetsPath"));
    }

    public static CliSettings Load(FileInfo file)
    {
        if (!file.Exists)
            throw new FileNotFoundException($"No settings at {file.FullName}: set up an installation in Fortnite Porting first, or pass --settings.");

        return new CliSettings(JObject.Parse(File.ReadAllText(file.FullName)));
    }

    public InstallationSettings Installation { get; }
    public AppFolders Folders { get; }
    public string AssetsRoot { get; }
    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(_settings.SelectToken("Developer.RequestTimeoutSeconds")?.Value<int>() ?? 60);

    public JObject PluginSettings(EExportLocation location) => _settings.SelectToken($"ExportSettings.{SettingsName(location)}") as JObject
        ?? throw new InvalidOperationException($"The settings have no {SettingsName(location)} export settings: open them once in Fortnite Porting.");

    public ExportSettings CreateExportSettings(EExportLocation location)
    {
        var settings = PluginSettings(location).ToObject<ExportSettings>()!;
        return location.IsFolder ? settings : settings.ForPlugin();
    }

    private static string SettingsName(EExportLocation location) => location switch
    {
        EExportLocation.Blender => "Blender",
        EExportLocation.Unreal => "Unreal",
        _ => "Folder"
    };
}
