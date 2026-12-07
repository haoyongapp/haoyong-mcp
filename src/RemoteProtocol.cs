using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HaoyongVideo.Core.Resources;

namespace HaoyongVideo.Core.Remote;

/// <summary>One request read from the pipe.</summary>
public sealed record RemoteRequest(JsonElement? Id, string Command, JsonElement Arguments);

/// <summary>
/// The pipe between the running app and haoyong-mcp.exe: one JSON object per line each way.
/// <code>
/// → {"id":1,"cmd":"seek","args":{"position":90}}
/// ← {"id":1,"ok":true,"result":{"seeking":true}}
/// ← {"id":1,"ok":false,"error":{"code":"no_video","message":"No video is open."}}
/// </code>
/// The first request is <c>hello</c> (<c>{"client":"an AI app"}</c>): the app shows who is
/// connected. The pipe is for the signed-in Windows user only and never for another PC.
/// </summary>
public static class RemoteProtocol
{
    public const int Version = 1;

    /// <summary>A line longer than this ends the connection (nothing the tools send comes near it).</summary>
    public const int MaxLine = 256 * 1024;

    public const int MaxClientName = 40;

    /// <summary>The pipe's name: one per Windows user (its SID), and one per data folder for a test
    /// copy run with HAOYONG_DATA_DIR, so it never meets the user's own app.</summary>
    public static string PipeName(string userSid, string? dataDirOverride)
    {
        var name = "HaoyongVideo.mcp." + userSid;
        if (dataDirOverride is not { Length: > 0 } dir) return name;
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant()));
        return name + "." + Convert.ToHexString(hash, 0, 6);
    }

    /// <summary>A request line; null when it isn't one (not JSON, no "cmd").</summary>
    public static RemoteRequest? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("cmd", out var cmd) || cmd.ValueKind != JsonValueKind.String) return null;
            JsonElement? id = root.TryGetProperty("id", out var i) && i.ValueKind is JsonValueKind.Number or JsonValueKind.String ? i.Clone() : null;
            var args = root.TryGetProperty("args", out var a) && a.ValueKind == JsonValueKind.Object ? a.Clone() : JsonSerializer.SerializeToElement(new JsonObject());
            return new RemoteRequest(id, cmd.GetString()!, args);
        }
        catch (JsonException) { return null; }
    }

    public static string Request(int id, string command, JsonElement? arguments)
    {
        var o = new JsonObject { ["id"] = id, ["cmd"] = command };
        if (arguments is { ValueKind: JsonValueKind.Object } a) o["args"] = JsonNode.Parse(a.GetRawText());
        return Line(o);
    }

    public static string Ok(JsonElement? id, JsonObject result) =>
        Line(new JsonObject { ["id"] = IdNode(id), ["ok"] = true, ["result"] = result });

    /// <summary>The failure, its message in the app's language.</summary>
    public static string Failed(JsonElement? id, RemoteException e) => Failed(id, e.Code, Localization.L(e.Key));

    public static string Failed(JsonElement? id, string code, string message) =>
        Line(new JsonObject { ["id"] = IdNode(id), ["ok"] = false, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } });

    private static JsonNode? IdNode(JsonElement? id) => id is { } i ? JsonNode.Parse(i.GetRawText()) : null;

    // One line, non-ASCII as it is (titles are often Chinese): easier on whoever reads the answer.
    private static readonly JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string Line(JsonNode node) => node.ToJsonString(Compact);

    /// <summary>The name an AI app gives itself, made safe to show: one line, no control
    /// characters, at most <see cref="MaxClientName"/> long. Null when nothing is left.</summary>
    public static string? ClientName(string? name)
    {
        if (name is null) return null;
        var clean = new StringBuilder();
        foreach (var c in name)
        {
            if (char.IsControl(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;
            clean.Append(c);
        }
        var text = clean.ToString().Trim();
        if (text.Length > MaxClientName) text = text[..MaxClientName].TrimEnd() + "…";
        return text.Length > 0 ? text : null;
    }

    /// <summary>The host of an address (all that is told or logged of a stream); "" when it has none.</summary>
    public static string HostOf(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var u) ? u.Host : "";

    /// <summary>Reads one line (UTF-8, ended by \n) of at most <see cref="MaxLine"/> bytes. Null at
    /// the end of the stream; throws <see cref="InvalidDataException"/> for a longer line.</summary>
    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken cancel)
    {
        using var line = new MemoryStream();
        var one = new byte[1];
        // Byte by byte: requests are small and rare, and nothing after the line is read ahead.
        while (true)
        {
            var read = await stream.ReadAsync(one.AsMemory(0, 1), cancel).ConfigureAwait(false);
            if (read == 0) return line.Length == 0 ? null : Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length);
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
            if (line.Length >= MaxLine) throw new InvalidDataException("line too long");
            line.WriteByte(one[0]);
        }
    }

    public static Task WriteLineAsync(Stream stream, string line, CancellationToken cancel) =>
        stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), cancel).AsTask();
}
