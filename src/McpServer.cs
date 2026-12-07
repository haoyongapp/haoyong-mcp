using System.Text.Json;
using System.Text.Json.Nodes;

namespace HaoyongVideo.Core.Remote;

/// <summary>A tool an AI app is offered: a command (<see cref="RemoteCommands"/>) under the same
/// name, described for the model, with the JSON Schema of its arguments.</summary>
public sealed record McpTool(string Name, string Description, string Schema)
{
    public bool ReadOnly => RemoteCommands.Names[Name];
}

/// <summary>What the app answered a tool call: its result, or why not (in the app's language).</summary>
public readonly record struct McpAnswer(bool Ok, string Text);

/// <summary>
/// The MCP side of haoyong-mcp.exe (Model Context Protocol over stdio: JSON-RPC 2.0, one message
/// per line): initialize, ping, tools/list and tools/call. A call is passed to the running app
/// through <see cref="Forward"/>; its answer comes back as the tool's text.
/// </summary>
public sealed class McpServer(Func<string, JsonElement, Task<McpAnswer>> forward, string version)
{
    public static readonly string[] ProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private const string Index = "{'type':'integer','minimum':0,'description':'Index of the item in the list (the first is 0).'}";
    private const string Paging = "'offset':{'type':'integer','minimum':0,'description':'First item to return (default 0).'},'limit':{'type':'integer','minimum':1,'maximum':100,'description':'How many items (default 30).'}";

    private static string Object(string properties = "", string required = "") =>
        // (Written with ' for " above, to stay readable; no text in a schema has an apostrophe.)
        ("{'type':'object','properties':{" + properties + "}" + (required.Length > 0 ? ",'required':[" + required + "]" : "") + ",'additionalProperties':false}").Replace('\'', '"');

    /// <summary>The tools, in the order they are listed. Not offered: signing in or out, installing
    /// plugins, changing settings. No answer holds a stream's address.</summary>
    public static readonly IReadOnlyList<McpTool> Tools =
    [
        new("status", "What Haoyong Video is playing: title, file path or page link, position and duration in seconds, paused, volume, speed, audio and subtitle tracks (with ids), whether AI subtitle translation is on, and the playlist position.", Object()),
        new("open", "Open and play a video: a full file path, a folder, or an http/https/rtsp link (a web page an installed plugin can open, or a stream). Answers at once; call status to see when it has loaded.",
            Object("'location':{'type':'string','description':'Full file or folder path, or a link.'}", "'location'")),
        new("play", "Resume playback.", Object()),
        new("pause", "Pause playback.", Object()),
        new("seek", "Jump in the open video: to a position, or by a number of seconds from where it is.",
            Object("'position':{'type':'number','minimum':0,'description':'Seconds from the start.'},'by':{'type':'number','description':'Seconds to move; negative goes back.'}")),
        new("set_volume", "Set the volume (0 to 100) and/or mute.",
            Object("'volume':{'type':'number','minimum':0,'maximum':100},'muted':{'type':'boolean'}")),
        new("set_speed", "Set the playback speed (0.25 to 4; 1 is normal).",
            Object("'speed':{'type':'number','minimum':0.25,'maximum':4}", "'speed'")),
        new("next", "Play the next video (in the playlist, the folder or the Discover list the current one came from).", Object()),
        new("previous", "Play the previous video.", Object()),
        new("select_subtitle", "Show a subtitle track by its id from status, or turn subtitles off by leaving id out.",
            Object("'id':{'type':'integer','description':'A subtitle track id from status. Leave out for no subtitles.'}")),
        new("select_audio", "Switch to an audio track by its id from status.",
            Object("'id':{'type':'integer'}", "'id'")),
        new("set_translation", "Turn AI translation of the shown subtitles on or off. Turning it on loads a model on this PC and may first ask the user in the app; call status to see when it is on.",
            Object("'on':{'type':'boolean'}", "'on'")),
        new("playlist", "The playlist: each item's index, title, duration and file path or page link, and which one is playing.", Object()),
        new("playlist_add", "Add videos to the end of the playlist without playing them: full file paths, folders (their videos) or links.",
            Object("'locations':{'type':'array','items':{'type':'string'},'minItems':1,'maxItems':200}", "'locations'")),
        new("playlist_remove", "Remove items from the playlist by index (from playlist). The files themselves are not touched.",
            Object("'indexes':{'type':'array','items':{'type':'integer','minimum':0},'minItems':1}", "'indexes'")),
        new("playlist_clear", "Remove every item from the playlist. The files themselves are not touched.", Object()),
        new("playlist_play", "Play the playlist item at an index.", Object("'index':" + Index, "'index'")),
        new("discover_lists", "The Discover tab: installed plugins that offer lists of online videos, each plugin's lists, and which list is shown.", Object()),
        new("discover_items", "One page of videos from a Discover list. Give list (and plugin) from discover_lists to show that list; leave them out for the list already shown. Items have an index, title, uploader, duration and page link; has_more says whether discover_more can load further items.",
            Object("'plugin':{'type':'string','description':'Plugin id; default: the plugin shown.'},'list':{'type':'string','description':'List id from discover_lists.'}," + Paging)),
        new("discover_more", "Load the next page of the Discover list shown and return the new items.", Object("'limit':{'type':'integer','minimum':1,'maximum':100}")),
        new("discover_search", "Search the shown plugin's site (when can_search is true) and return the first results as a Discover list.",
            Object("'query':{'type':'string','maxLength':100}," + Paging, "'query'")),
        new("discover_open", "Choose an item of the Discover list shown, as a double click does: a video plays; an item that is itself a list (is_list, such as a person) opens that list and returns its items.",
            Object("'index':" + Index + "," + Paging, "'index'")),
        new("discover_uploader", "Open the list of other videos by the uploader of an item (when the item has has_uploader_list) and return its items.",
            Object("'index':" + Index + "," + Paging, "'index'")),
        new("discover_back", "Go back from a list opened from an item or a search to the list it was opened from.", Object(Paging)),
        new("discover_control", "Choose an option in one of the shown list's drop-downs (controls in the answer of discover_items, such as a sort order); the list loads again.",
            Object("'id':{'type':'string'},'value':{'type':'string'}," + Paging, "'id','value'")),
        new("discover_play", "Play the video at an index of the Discover list shown.", Object("'index':" + Index, "'index'")),
    ];

    private const string Instructions =
        "Controls the Haoyong Video player running on this PC. Times are in seconds; list indexes start at 0. " +
        "Call status first to see what is open. The user sees everything you do in the player window. " +
        "Stream addresses are never returned: refer to videos by title, file path or page link.";

    /// <summary>The name the AI app gave in initialize (shown in the player's window).</summary>
    public string? ClientName { get; private set; }

    /// <summary>Handles one message; null when nothing is answered (a notification, or not a request).</summary>
    public async Task<string?> HandleAsync(string line)
    {
        JsonNode? id = null;
        string? method;
        JsonElement parameters = default;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Error(null, -32600, "Invalid Request");
            var hasId = root.TryGetProperty("id", out var i) && i.ValueKind is JsonValueKind.Number or JsonValueKind.String;
            if (hasId) id = JsonNode.Parse(i.GetRawText());
            method = root.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            if (method is null) return hasId && !root.TryGetProperty("result", out _) && !root.TryGetProperty("error", out _) ? Error(id, -32600, "Invalid Request") : null;
            if (!hasId) return null; // a notification (notifications/initialized, cancelled…)
            if (root.TryGetProperty("params", out var p)) parameters = p.Clone();
        }
        catch (JsonException) { return Error(null, -32700, "Parse error"); }

        switch (method)
        {
            case "initialize":
            {
                var asked = Text(parameters, "protocolVersion");
                if (parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("clientInfo", out var info))
                    ClientName = RemoteProtocol.ClientName(Text(info, "title") ?? Text(info, "name"));
                return Result(id, new JsonObject
                {
                    ["protocolVersion"] = asked is not null && ProtocolVersions.Contains(asked) ? asked : ProtocolVersions[0],
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "haoyong-video", ["title"] = "Haoyong Video", ["version"] = version },
                    ["instructions"] = Instructions,
                });
            }
            case "ping": return Result(id, new JsonObject());
            case "tools/list":
            {
                var tools = new JsonArray();
                foreach (var t in Tools)
                    tools.Add(new JsonObject
                    {
                        ["name"] = t.Name, ["description"] = t.Description, ["inputSchema"] = JsonNode.Parse(t.Schema),
                        ["annotations"] = new JsonObject { ["readOnlyHint"] = t.ReadOnly, ["destructiveHint"] = t.Name is "playlist_clear" or "playlist_remove", ["openWorldHint"] = t.Name.StartsWith("discover_", StringComparison.Ordinal) || t.Name == "open" },
                    });
                return Result(id, new JsonObject { ["tools"] = tools });
            }
            case "tools/call":
            {
                var name = Text(parameters, "name");
                if (name is null || Tools.All(t => t.Name != name)) return Error(id, -32602, "Unknown tool: " + name);
                var arguments = parameters.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object ? a : JsonSerializer.SerializeToElement(new JsonObject());
                McpAnswer answer;
                try { answer = await forward(name, arguments).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
                {
                    answer = new(false, e.Message);
                }
                return Result(id, new JsonObject
                {
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = answer.Text }),
                    ["isError"] = !answer.Ok,
                });
            }
            default: return Error(id, -32601, "Method not found: " + method);
        }
    }

    private static string? Text(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Result(JsonNode? id, JsonObject result) =>
        RemoteProtocol.Line(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });

    private static string Error(JsonNode? id, int code, string message) =>
        RemoteProtocol.Line(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } });
}
