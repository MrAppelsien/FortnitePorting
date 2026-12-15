using System.ComponentModel;
using FortnitePorting.Models;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FortnitePorting.Cli;

internal static class Mcp
{
    public static async Task RunAsync(CliSettings settings, CancellationToken cancellationToken)
    {
        // stdout carries the protocol
        Console.SetOut(Console.Error);

        var files = new Lazy<Task<GameFiles>>(() => GameFiles.LoadAsync(settings));
        using var exporting = new SemaphoreSlim(1, 1);

        var options = new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "FortnitePorting", Version = FPVersion.FromEntryAssembly().GetDisplayString() },
            ToolCollection =
            [
                McpServerTool.Create(
                    ([Description("Only the outfits whose id or name contains this")] string? search = null) =>
                        Report(async () => string.Join('\n', await Program.ListOutfitsAsync(await files.Value, search))),
                    new McpServerToolCreateOptions { Name = "list_outfits", Description = "Each outfit's id, name and styles (Channel=Style)", ReadOnly = true }),
                McpServerTool.Create(
                    ([Description("The outfit's id, e.g. Character_PlantStand")] string id,
                        [Description("Styles as Channel=Style, e.g. Progressive=Stage2; a channel left out gets its first style")] string[]? styles = null,
                        [Description("Blender, Unreal or AssetsFolder")] EExportLocation to = EExportLocation.Blender,
                        CancellationToken cancellationToken = default) => Report(async () =>
                    {
                        var chosenStyles = Program.ChosenStyles(to, styles ?? []);
                        await exporting.WaitAsync(cancellationToken);
                        try
                        {
                            return await Program.ExportOutfitAsync(settings, await files.Value, id, chosenStyles, to, null, cancellationToken);
                        }
                        finally
                        {
                            exporting.Release();
                        }
                    }),
                    new McpServerToolCreateOptions { Name = "export_outfit", Description = "Export one outfit to Blender or Unreal running the Fortnite Porting plugin, or to the assets folder" })
            ]
        };

        await using var server = McpServer.Create(new StdioServerTransport("FortnitePorting"), options);
        try
        {
            await server.RunAsync(cancellationToken);
        }
        finally
        {
            if (files is { IsValueCreated: true, Value.IsCompletedSuccessfully: true })
                files.Value.Result.Dispose();
        }
    }

    private static async Task<string> Report(Func<Task<string>> tool)
    {
        try
        {
            return await tool();
        }
        catch (Exception e) when (Program.IsUserError(e))
        {
            throw new McpException(e.Message);
        }
    }
}
