using System.ComponentModel;
using System.Net;
using System.Text.Json;
using FortnitePorting.Models;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;

namespace FortnitePorting.Cli;

internal static class Mcp
{
    public const int DefaultPort = 24680;

    public static async Task RunAsync(CliSettings settings, int? port, CancellationToken cancellationToken)
    {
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

        try
        {
            if (port is null)
            {
                // stdout carries the protocol
                Console.SetOut(Console.Error);
                await using var server = McpServer.Create(new StdioServerTransport("FortnitePorting"), options);
                await server.RunAsync(cancellationToken);
            }
            else
            {
                _ = Task.Run(() => files.Value);
                await ServeHttpAsync(port.Value, options, cancellationToken);
            }
        }
        finally
        {
            if (files is { IsValueCreated: true, Value.IsCompletedSuccessfully: true })
                files.Value.Result.Dispose();
        }
    }

    private static async Task ServeHttpAsync(int port, McpServerOptions options, CancellationToken cancellationToken)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        await using var stop = cancellationToken.Register(listener.Stop);
        Console.WriteLine($"Serving MCP at http://localhost:{port}/mcp until Ctrl+C. Add it to your assistant with:");
        foreach (var (assistant, command) in ReadmeClientCommands())
            Console.WriteLine($"  {assistant,-12} {command.Replace($"localhost:{DefaultPort}", $"localhost:{port}")}");
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _ = HandleAsync(context, options, cancellationToken);
        }
    }

    // the README's table of assistants, so the two can't disagree
    private static IEnumerable<(string Assistant, string Command)> ReadmeClientCommands()
    {
        using var readme = new StreamReader(typeof(Mcp).Assembly.GetManifestResourceStream("README.md")!);
        return readme.ReadToEnd().Split('\n')
            .Where(line => line.StartsWith('|') && line.Contains($"localhost:{DefaultPort}/mcp"))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(cells => (cells[1], cells[2].Trim('`')))
            .ToList();
    }

    // ponytail: stateless Streamable HTTP, so no server-to-client notifications; sessions if a tool ever needs them
    private static async Task HandleAsync(HttpListenerContext context, McpServerOptions options, CancellationToken cancellationToken)
    {
        using var response = context.Response;
        try
        {
            if (context.Request.HttpMethod != "POST")
            {
                response.StatusCode = (int) HttpStatusCode.MethodNotAllowed;
                response.AddHeader("Allow", "POST");
                return;
            }

            // only browsers send an Origin: keep web pages away from the tools
            if (context.Request.Headers["Origin"] is not null)
            {
                response.StatusCode = (int) HttpStatusCode.Forbidden;
                return;
            }

            var message = await JsonSerializer.DeserializeAsync(context.Request.InputStream, McpJsonUtilities.DefaultOptions.GetTypeInfo<JsonRpcMessage>(), cancellationToken);
            if (message is not JsonRpcRequest)
            {
                response.StatusCode = (int) HttpStatusCode.Accepted;
                return;
            }

            if (context.Request.Headers["MCP-Protocol-Version"] is { } protocolVersion)
                (message.Context ??= new()).ProtocolVersion = protocolVersion;

            await using var transport = new StreamableHttpServerTransport { Stateless = true };
            await using var server = McpServer.Create(transport, options);
            _ = server.RunAsync(cancellationToken);
            response.ContentType = "text/event-stream";
            response.AddHeader("Cache-Control", "no-cache, no-store");
            await transport.HandlePostRequestAsync(message, response.OutputStream, cancellationToken);
        }
        catch (JsonException)
        {
            response.StatusCode = (int) HttpStatusCode.BadRequest;
        }
        catch (Exception e) when (e is HttpListenerException or OperationCanceledException)
        {
            // the client or the server went away
        }
        catch (Exception e)
        {
            Log.Error(e, "MCP request failed");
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
