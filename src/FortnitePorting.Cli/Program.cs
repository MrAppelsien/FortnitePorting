using System.Collections.Concurrent;
using System.CommandLine;
using CUE4Parse.UE4.Assets.Exports;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Models;
using FortnitePorting.Models.Export;
using FortnitePorting.Services;
using Newtonsoft.Json;
using Serilog;
using Serilog.Events;

namespace FortnitePorting.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var settingsOption = new Option<FileInfo>("--settings")
        {
            Description = "Fortnite Porting's settings file, for the installation and export settings",
            DefaultValueFactory = _ => AppFolders.SettingsFile,
            Recursive = true
        };
        var verboseOption = new Option<bool>("--verbose") { Description = "Log everything, not only warnings and errors", Recursive = true };

        var searchOption = new Option<string?>("--search") { Description = "Only the outfits whose id or name contains this" };
        var outfitsCommand = new Command("outfits", "Each outfit's id, name and styles (Channel=Style)") { searchOption };
        outfitsCommand.SetAction((result, _) => Run(result.GetValue(verboseOption), async () =>
        {
            using var files = await GameFiles.LoadAsync(CliSettings.Load(result.GetValue(settingsOption)!));
            foreach (var line in await ListOutfitsAsync(files, result.GetValue(searchOption)))
                Console.WriteLine(line);
        }));

        var idArgument = new Argument<string>("id") { Description = "The outfit's id, e.g. Character_PlantStand" };
        var styleOption = new Option<string[]>("--style") { Description = "A style as Channel=Style, e.g. Progressive=Stage2; a channel left out gets its first style" };
        var targetOption = new Option<EExportLocation>("--to") { Description = "Blender, Unreal or AssetsFolder", DefaultValueFactory = _ => EExportLocation.Blender };
        var jsonOption = new Option<FileInfo?>("--json") { Description = "Write the data the plugin would get to this file instead of sending it" };
        var exportCommand = new Command("export", "Export one outfit") { idArgument, styleOption, targetOption, jsonOption };
        exportCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), async () =>
        {
            var location = result.GetValue(targetOption);
            var styles = ChosenStyles(location, result.GetValue(styleOption) ?? []);
            var settings = CliSettings.Load(result.GetValue(settingsOption)!);
            using var files = await GameFiles.LoadAsync(settings);
            Console.WriteLine(await ExportOutfitAsync(settings, files, result.GetValue(idArgument)!, styles, location, result.GetValue(jsonOption), cancellationToken));
        }));

        var portOption = new Option<int>("--port") { Description = "Serve at http://localhost:<port>/mcp", DefaultValueFactory = _ => Mcp.DefaultPort };
        var stdioOption = new Option<bool>("--stdio") { Description = "Serve over stdin and stdout instead, for a client that starts it itself" };
        var mcpCommand = new Command("mcp", "Serve list outfits and export to MCP clients, loading the game files once") { portOption, stdioOption };
        mcpCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), () =>
            Mcp.RunAsync(CliSettings.Load(result.GetValue(settingsOption)!), result.GetValue(stdioOption) ? null : result.GetValue(portOption), cancellationToken)));

        var root = new RootCommand("Fortnite Porting without the GUI")
        {
            settingsOption,
            verboseOption,
            new Command("list", "List assets") { outfitsCommand },
            exportCommand,
            mcpCommand
        };

        return await root.Parse(args).InvokeAsync();
    }

    private static async Task<int> Run(bool verbose, Func<Task> action)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? LogEventLevel.Verbose : LogEventLevel.Warning)
            .WriteTo.Console(standardErrorFromLevel: LogEventLevel.Verbose)
            .CreateLogger();

        try
        {
            await action();
            return 0;
        }
        catch (OperationCanceledException)
        {
            Log.Error("Cancelled");
            return 130;
        }
        catch (Exception e) when (IsUserError(e))
        {
            Log.Error("{Message}", e.Message);
            return 1;
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    public static bool IsUserError(Exception e) => e is ArgumentException or InvalidOperationException or IOException or NotSupportedException or HttpRequestException or JsonException;

    public static async Task<List<string>> ListOutfitsAsync(GameFiles files, string? search)
    {
        var outfits = new ConcurrentBag<(UObject Asset, string Name)>();
        await Parallel.ForEachAsync(RegistryFilter.Outfits.Apply(files.AssetRegistry),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) },
            async (entry, _) =>
            {
                if (await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath) is { } asset)
                    outfits.Add((asset, DisplayName(asset)));
            });

        return outfits
            .Where(outfit => search is null || outfit.Asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || outfit.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(outfit => outfit.Asset.Name, StringComparer.OrdinalIgnoreCase)
            .Select(outfit =>
            {
                var styles = Styles.Of(outfit.Asset).Select(channel => channel.Options.Length > 0
                    ? $"{channel.Key}={string.Join("|", channel.Options.Select(option => $"{option.Key} ({option.Name})"))}"
                    : $"{channel.Key}=(can't be chosen yet)");
                return $"{outfit.Asset.Name}\t{outfit.Name}\t{string.Join("; ", styles)}";
            })
            .ToList();
    }

    public static Dictionary<string, string> ChosenStyles(EExportLocation location, IEnumerable<string> styleArguments)
    {
        if (location is EExportLocation.CustomFolder)
            throw new ArgumentException("CustomFolder needs the app's folder picker: use AssetsFolder");

        return styleArguments
            .Select(style => style.Split('=', 2))
            .ToDictionary(
                parts => parts.Length == 2 ? parts[0] : throw new ArgumentException($"A style is Channel=Style, not {string.Join('=', parts)}"),
                parts => parts[1],
                StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<string> ExportOutfitAsync(CliSettings settings, GameFiles files, string id, IReadOnlyDictionary<string, string> chosenStyles, EExportLocation location, FileInfo? jsonFile, CancellationToken cancellationToken)
    {
        var entry = RegistryFilter.Outfits.Apply(files.AssetRegistry).FirstOrDefault(data => data.AssetName.Text.Equals(id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"No outfit {id}: see list outfits");
        var asset = await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath)
                    ?? throw new InvalidOperationException($"Failed to load {entry.ObjectPath}");
        var styles = Styles.Select(Styles.Of(asset), chosenStyles);

        using var meta = new ExportDataMeta
        {
            Version = FPVersion.FromEntryAssembly().GetDisplayString(),
            ExportLocation = location,
            AssetsRoot = settings.AssetsRoot,
            Settings = settings.CreateExportSettings(location),
            Provider = files
        };
        await using var _ = cancellationToken.Register(meta.Cancel);

        var session = new ExportSession(meta);
        var data = await session.RunAsync([session.CreateExport(DisplayName(asset), asset, EExportType.Outfit, styles)]);
        meta.CancellationToken.ThrowIfCancellationRequested();

        if (location.IsFolder && jsonFile is null)
            return meta.AssetsRoot;

        var payload = data.ToPluginPayload(settings.PluginSettings(location));
        if (jsonFile is not null)
        {
            await File.WriteAllTextAsync(jsonFile.FullName, JsonConvert.SerializeObject(payload), cancellationToken);
            return jsonFile.FullName;
        }

        using var client = new ExportClient(location.ServerType);
        if (!await client.IsRunning())
            throw new InvalidOperationException($"The {location} plugin isn't listening on port {(int) location.ServerType}: start {location} with the Fortnite Porting plugin first.");

        await client.SendDataAsync(payload, EExportCommandType.Data);
        return $"Sent {asset.Name} to {location}";
    }

    private static string DisplayName(UObject asset) => asset.GetDisplayName() is { Length: > 0 } name ? name : asset.Name;
}
