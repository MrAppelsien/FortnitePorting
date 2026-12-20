using System.CommandLine;
using System.Reflection;
using System.Text;
using FortnitePorting.Exporting;
using Newtonsoft.Json;
using Serilog;
using Serilog.Events;

namespace FortnitePorting.Cli;

internal static class Program
{
    public static readonly string Version = "v" + typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        var settingsOption = new Option<FileInfo>("--settings")
        {
            Description = "Fortnite Porting's settings file, for the installation and export settings",
            DefaultValueFactory = _ => AppFolders.SettingsFile,
            Recursive = true
        };
        var verboseOption = new Option<bool>("--verbose") { Description = "Log everything, not only warnings and errors", Recursive = true };

        var searchOption = new Option<string?>("--search") { Description = Outfits.SEARCH_DESCRIPTION };
        var outfitsCommand = new Command("outfits", Outfits.LIST_DESCRIPTION) { searchOption };
        outfitsCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), async () =>
        {
            using var files = await GameFiles.LoadAsync(CliSettings.Load(result.GetValue(settingsOption)!));
            foreach (var line in await Outfits.ListAsync(files, result.GetValue(searchOption), cancellationToken))
                Console.WriteLine(line);
        }));

        var weaponSearchOption = new Option<string?>("--search") { Description = Weapons.SEARCH_DESCRIPTION };
        var weaponsCommand = new Command("weapons", Weapons.LIST_DESCRIPTION) { weaponSearchOption };
        weaponsCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), async () =>
        {
            using var files = await GameFiles.LoadAsync(CliSettings.Load(result.GetValue(settingsOption)!));
            foreach (var line in await Weapons.ListAsync(files, result.GetValue(weaponSearchOption), cancellationToken))
                Console.WriteLine(line);
        }));

        var findSearchArgument = new Argument<string>("search") { Description = Assets.SEARCH_DESCRIPTION };
        var limitOption = new Option<int>("--limit") { Description = Assets.LIMIT_DESCRIPTION, DefaultValueFactory = _ => Assets.DefaultLimit };
        var findCommand = new Command("find", Assets.FIND_DESCRIPTION) { findSearchArgument, limitOption };
        findCommand.SetAction((result, _) => Run(result.GetValue(verboseOption), async () =>
        {
            using var files = await GameFiles.LoadAsync(CliSettings.Load(result.GetValue(settingsOption)!));
            foreach (var path in Assets.Find(files, result.GetValue(findSearchArgument)!, result.GetValue(limitOption)))
                Console.WriteLine(path);
        }));

        var pathArgument = new Argument<string>("path") { Description = Assets.PATH_DESCRIPTION };
        var rowOption = new Option<string?>("--row") { Description = Assets.ROW_DESCRIPTION };
        var dumpCommand = new Command("dump", Assets.DUMP_DESCRIPTION) { pathArgument, rowOption };
        dumpCommand.SetAction((result, _) => Run(result.GetValue(verboseOption), async () =>
        {
            using var files = await GameFiles.LoadAsync(CliSettings.Load(result.GetValue(settingsOption)!));
            Console.WriteLine(await Assets.DumpAsync(files, result.GetValue(pathArgument)!, result.GetValue(rowOption)));
        }));

        var idArgument = new Argument<string>("id") { Description = Outfits.ID_DESCRIPTION };
        var styleOption = new Option<string[]>("--style") { Description = Outfits.STYLES_DESCRIPTION };
        var targetOption = new Option<ExportTarget>("--to") { Description = Outfits.TARGET_DESCRIPTION, DefaultValueFactory = _ => ExportTarget.Blender };
        var jsonOption = new Option<FileInfo?>("--json") { Description = "Write the data the plugin would get to this file instead of sending it" };
        var exportCommand = new Command("export", "Export one outfit") { idArgument, styleOption, targetOption, jsonOption };
        exportCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), async () =>
        {
            var styles = Outfits.ParseStyles(result.GetValue(styleOption) ?? []);
            var settings = CliSettings.Load(result.GetValue(settingsOption)!);
            using var files = await GameFiles.LoadAsync(settings);
            Console.WriteLine(await Outfits.ExportAsync(settings, files, result.GetValue(idArgument)!, styles, result.GetValue(targetOption), result.GetValue(jsonOption), cancellationToken));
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
            new Command("list", "List assets") { outfitsCommand, weaponsCommand },
            findCommand,
            dumpCommand,
            exportCommand,
            mcpCommand
        };

        // without a timeout Ctrl+C kills the process before the action sees its cancellation
        return await root.Parse(args).InvokeAsync(new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromSeconds(3) });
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

    public static bool IsUserError(Exception e) => e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException or HttpRequestException or JsonException;
}
