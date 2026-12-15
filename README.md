> [!NOTE]
> This fork builds `FortnitePorting.Cli`, a command line tool for Fortnite Porting: it lists and exports outfits without the GUI, from scripts (see [Command Line](#command-line)) or as an MCP server for AI assistants (see [MCP Server](#mcp-server)). This fork's [releases](https://github.com/svaningelgem/FortnitePorting/releases) hold only that tool, rebuilt every week on the latest Fortnite Porting. For the app itself, go to [h4lfheart/FortnitePorting](https://github.com/h4lfheart/FortnitePorting/releases/latest). To build the tool yourself, clone this fork and follow [Building from Source](#building-from-source).

<div align="center">

# Fortnite Porting


[![Discord](https://img.shields.io/discord/866821077769781249?logo=discord&logoColor=white&label=Discord&color=7289da)](https://discord.gg/fortniteporting)
[![Blender](https://img.shields.io/badge/Blender-4.2+-blue?logo=blender&logoColor=white&color=orange)](https://www.blender.org/download/)
[![Unreal](https://img.shields.io/badge/Unreal-5.8-blue?logo=unreal-engine&logoColor=white&color=white)](https://www.unrealengine.com/en-US/download)
[![Release](https://img.shields.io/github/release/h4lfheart/FortnitePorting)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/h4lfheart/FortnitePorting/total?color=green)](../../releases)

<img alt="Fortnite Porting" src=".github/cover.png" />

</div>

## Requirements

- Windows x64
- A local Fortnite installation or wifi strong enough for On-Demand mode
- [Blender 4.2+](https://www.blender.org/download/) and/or [Unreal Engine 5.8+](https://www.unrealengine.com/en-US/download) for live import

Blender and Unreal Engine are only required when exporting directly to those applications. Assets can also be exported to a folder.

> [!NOTE]
> Community-maintained forks are available for other platforms: [FortnitePortingMac](https://github.com/skythumbnails/FortnitePortingMac) and [FortnitePorting-linux](https://github.com/fclivaz42/FortnitePorting-linux). These are not officially supported by this repository.

## Installation

Download the latest release from [GitHub Releases](../../releases/latest).

> [!IMPORTANT]
> Direct export to **Blender** and **Unreal Engine** requires their respective companion plugins. Install and manage them from the **Plugin** Tab inside Fortnite Porting.

## Quick Start

1. Download and launch `FortnitePorting.exe`.
2. Complete the initial setup using **Latest Installed**, **On-Demand**, or a **Custom** installation.
3. If exporting to Blender or Unreal Engine, install the appropriate companion plugin from the **Plugin** Tab.
4. Open the **Assets** Tab, select an item, choose an export target, and export.

## Export Targets

| Target | Details |
| --- | --- |
| **Blender** | Live import through the Fortnite Porting Blender extension |
| **Unreal Engine** | Live import through the Fortnite Porting and UEFormat plugins |
| **Assets Folder** | Offline export to the default Fortnite Porting assets directory while maintaining folder structure |
| **Custom Folder** | Offline export to a directory of your choice without maintaining folder structure |

## Command Line

`FortnitePorting.Cli` exports without the GUI, from scripts. It uses the installation and export settings set up in Fortnite Porting, so set those up in the app first. Download it from this fork's [releases](https://github.com/svaningelgem/FortnitePorting/releases), rebuilt every week on the latest Fortnite Porting, or build it from source (see below). `FortnitePorting.Cli.exe` needs the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0); `FortnitePorting.Cli.SelfContained.exe` brings its own.

```sh
FortnitePorting.Cli list outfits --search korra
FortnitePorting.Cli export Character_PlantStand --style Progressive=Stage2 --to Blender
FortnitePorting.Cli export Character_PlantStand --json korra.json
```

`list outfits` prints each outfit's id, name and styles as `Channel=Style`. `export` exports one outfit per run, with the styles given (the first of each channel otherwise), to `Blender`, `Unreal` or `AssetsFolder`; `--json` writes the data the plugin would get to a file instead.

### MCP Server

`FortnitePorting.Cli` is also an [MCP](https://modelcontextprotocol.io) server, so AI assistants such as Claude Code, Codex, Gemini CLI or opencode can look up outfits and export them for you, e.g. "export Korra's second progressive style to Blender".

Start it and leave its window open:

```sh
FortnitePorting.Cli mcp
```

It loads the game files right away and serves them at `http://localhost:24680/mcp` (`--port` picks another port) until you press Ctrl+C. On start it also prints the commands below. Only programs on your PC can reach it, and web pages can't. Point your assistant at it once:

| Assistant | Command |
| --- | --- |
| Claude Code | `claude mcp add --transport http fortnite-porting http://localhost:24680/mcp` |
| Codex | `codex mcp add fortnite-porting --url http://localhost:24680/mcp` |
| Gemini CLI | `gemini mcp add --transport http fortnite-porting http://localhost:24680/mcp` |
| opencode | `opencode mcp add fortnite-porting --url http://localhost:24680/mcp` |

With `--stdio`, `mcp` talks over stdin and stdout instead, so the assistant starts it whenever it needs it (and loads the game files again each time), e.g. `claude mcp add fortnite-porting -- C:\Tools\FortnitePorting.Cli.exe mcp --stdio`; `codex mcp add` and `opencode mcp add` take the same `-- <command>`. Clients configured in JSON take:

```json
{
  "mcpServers": {
    "fortnite-porting": { "command": "C:\\Tools\\FortnitePorting.Cli.exe", "args": ["mcp", "--stdio"] }
  }
}
```

`--settings <file>` uses another settings file and `--verbose` logs more, in both modes. The server offers two tools:

| Tool | Arguments | Does |
| --- | --- | --- |
| `list_outfits` | `search` (optional) | Lists each outfit's id, name and styles as `Channel=Style` |
| `export_outfit` | `id`; `styles` (optional, e.g. `["Progressive=Stage2"]`); `to`: `Blender` (default), `Unreal` or `AssetsFolder` | Exports the outfit and says where it went |

Exports run one at a time. To export to Blender or Unreal, it must be running with the Fortnite Porting plugin.

---

## Building from Source

Fortnite Porting requires the [.NET SDK](https://dotnet.microsoft.com/download) and currently targets Windows x64.

Clone the repository with its submodules:

```sh
git clone https://github.com/h4lfheart/FortnitePorting --recursive
```

From the repository root, publish a self-contained build:

```sh
dotnet publish FortnitePorting -c Release --self-contained -r win-x64 -o "./Release" -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeNativeLibrariesForSelfExtract=true
```

The command line tool publishes the same way:

```sh
dotnet publish FortnitePorting.Cli -c Release --self-contained -r win-x64 -o "./Release" -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeNativeLibrariesForSelfExtract=true
```

## Links

- [Website](https://fortniteporting.app)
- [Discord](https://discord.gg/fortniteporting)
- [GitHub](https://github.com/h4lfheart/FortnitePorting)
- [X / Twitter](https://twitter.com/FortnitePorting)
- [Support on Ko-fi](https://ko-fi.com/h4lfheart)

## License

Fortnite Porting is distributed under the [GNU General Public License v3.0](LICENSE).

Fortnite Porting is an independent project and is not affiliated with, endorsed by, or sponsored by Epic Games. Fortnite and related marks are trademarks of Epic Games. You are responsible for ensuring that your use of exported assets complies with applicable licenses and terms.

---

## Contributors

- [Chippy](https://github.com/Bmarquez1997) - Material system and export feature development.
- [Ghost](https://github.com/GhostScissors) - RADA and BINKA audio decoders and asset deserialization fixes.
- [Asval](https://github.com/4sval) - Inspiration for Fortnite Porting and a primary contributor to [CUE4Parse](https://github.com/FabianFG/CUE4Parse).
- [GMatrix](https://github.com/GMatrixGames) - AES key and mapping infrastructure through UEDB.
- [Marcel](https://github.com/Ka1serM) - Unreal Engine and UEFormat plugins, world export features, and project inspiration.
- [MountainFlash](https://github.com/MinshuG) - Inspiration for the project's early automation.
- [RedHaze](https://github.com/RedHaze) - Pose Asset processing and UEFormat pose export groundwork.

Thank you to everyone who has contributed to Fortnite Porting throughout its development!!
