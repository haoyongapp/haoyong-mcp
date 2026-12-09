# Haoyong Video MCP server

Control a video player with your AI assistant. [Haoyong Video](https://video.haoyong.app/en/) for
Windows has a built-in [MCP](https://modelcontextprotocol.io) server, `haoyong-mcp`. An assistant
on the same PC can open videos, play, pause, seek, change subtitles and manage the playlist in the
running player.

- **Local.** The player and `haoyong-mcp` talk over a named pipe on your PC. No network port.
- **Off by default.** You turn it on in the player's settings.
- **Free.** So is the player: no ads, no account.

> "What's playing?" · "Skip to the 20-minute mark" · "Add every video in this folder to the playlist"

## Requirements

- Windows 10 (version 2004) or later, or Windows 11, 64-bit (x64)
- [Haoyong Video from the Microsoft Store](https://apps.microsoft.com/detail/9N3VB634PH8P), version 1.2.2 or later
- An AI assistant or agent that can start a local (stdio) MCP server

The server ships inside the player. There is nothing else to install.

## Set up

1. In Haoyong Video, open **Settings › General › AI apps** and turn on **Let AI apps control the player**.
2. Add `haoyong-mcp` to your assistant. It is a stdio server with no arguments.

Apps that use an `mcpServers` settings file:

```json
{
  "mcpServers": {
    "haoyong-video": { "command": "haoyong-mcp" }
  }
}
```

Codex:

```
codex mcp add haoyong-video -- haoyong-mcp
```

Claude Code:

```
claude mcp add haoyong-video -- haoyong-mcp
```

If your assistant can't find the command by name, give it the full path:
`%LOCALAPPDATA%\Microsoft\WindowsApps\haoyong-mcp.exe`. Restart the assistant after adding the server.

3. Keep the player open and ask your assistant something.

## Install as an extension (.mcpb)

Apps that install MCP Bundles can take `haoyong-video-<version>.mcpb` from the
[latest release](https://github.com/haoyongapp/haoyong-mcp/releases/latest). It holds the same `haoyong-mcp.exe`, built to run on its own.
You still need the player installed, open, and the switch in its settings turned on.

## Tools

| Tool | What it does |
| --- | --- |
| `status` | What is playing: title, position, duration, paused, volume, speed, audio and subtitle tracks, place in the playlist |
| `open` | Opens a file, a folder, or an http, https or rtsp link |
| `play`, `pause` | Starts or pauses playback |
| `seek` | To a position, or by a number of seconds |
| `set_volume` | Volume 0 to 100, and mute |
| `set_speed` | 0.25× to 4× |
| `next`, `previous` | The next or previous video |
| `select_subtitle`, `select_audio` | Chooses a track; subtitles can be turned off |
| `set_translation` | Turns on-device AI translation of the subtitles on or off |
| `playlist` | Lists the playlist and says which item is playing |
| `playlist_add`, `playlist_remove`, `playlist_clear`, `playlist_play` | Changes the playlist. Files are never deleted |

Nine more tools (`discover_*`) browse and search the lists of plugins the user has installed in the player.

## What an assistant cannot do

- Change settings, or turn the switch on by itself
- Delete files
- Install or remove plugins, or sign in to a website
- Start the player: if it is closed or the switch is off, the tools only say so

## Privacy

- Only your Windows account can connect, and connections from the network are refused. Up to four assistants at once.
- Your assistant receives the text the tools return, such as titles and file paths. What it does with that text depends on the assistant you use.
- An assistant can see the host name of a stream; the full address stays in the player.
- Videos in private folders are returned without name or path.
- While an assistant is connected, its name shows in the player's title bar.

## Source

This repository holds the source of `haoyong-mcp.exe`, the program an assistant starts. It speaks
MCP on its standard input and output and passes each tool call to the running player over the
player's named pipe. The same program ships inside Haoyong Video for Windows, so most people never
need to build it. The player itself is not open source.

To build it yourself (needs the .NET 10 SDK):

```
dotnet build src -c Release
```

Then use the full path of `src\bin\Release\net10.0\haoyong-mcp.exe` as the command.

- `src/McpServer.cs`: the MCP side and the list of tools
- `src/RemoteProtocol.cs`: the lines exchanged with the player over the pipe
- `src/Program.cs`: the connection to the player
- `mcpb/`: the bundle manifest and `pack.sh`, which builds the .mcpb file
- `server.json`: the entry in the MCP Registry

Licensed under the [MIT License](LICENSE).

## Glama

[![haoyongapp/haoyong-mcp MCP server](https://glama.ai/mcp/servers/haoyongapp/haoyong-mcp/badges/score.svg)](https://glama.ai/mcp/servers/haoyongapp/haoyong-mcp)

The server is [listed on Glama](https://glama.ai/mcp/servers/haoyongapp/haoyong-mcp), where you can browse its tools and see its quality score.

## More

- [Setup page](https://video.haoyong.app/en/mcp/) · [Help center](https://video.haoyong.app/en/help/) · [Privacy policy](https://video.haoyong.app/en/privacy/)
- Questions and problems: open an issue here, or write to support@haoyong.app

[![Listed on mcpservers.org](https://mcpservers.org/badge.svg)](https://mcpservers.org/servers/haoyongapp/haoyong-mcp)

[简体中文说明](https://video.haoyong.app/mcp/)
