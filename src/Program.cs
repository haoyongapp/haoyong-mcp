using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using HaoyongVideo.Core.Remote;
using HaoyongVideo.Core.Resources;

namespace HaoyongVideo.Mcp;

/// <summary>
/// haoyong-mcp.exe: MCP over standard input and output (one JSON-RPC message per line), each tool
/// call passed to the running Haoyong Video over its pipe (RemoteProtocol.cs).
/// Nothing but protocol messages goes to standard output. It connects to the app at the first
/// tool call, so an AI app that merely has it set up shows nothing in the player.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class Program
{
    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(2), AnswerWithin = TimeSpan.FromSeconds(75);

    private static async Task<int> Main(string[] args)
    {
        if (args.Contains("--version")) { Console.WriteLine(Version); return 0; }
        UseAppLanguage();
        using var app = new AppLink();
        McpServer? server = null;
        server = new McpServer((name, arguments) => app.CallAsync(name, arguments, server?.ClientName), Version);

        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        try
        {
            while (await RemoteProtocol.ReadLineAsync(input, CancellationToken.None) is { } read)
            {
                var line = read.TrimStart('﻿'); // a shell that pipes a file in may put a byte order mark first
                if (line.Trim().Length == 0) continue;
                if (await server.HandleAsync(line) is { } answer)
                {
                    await RemoteProtocol.WriteLineAsync(output, answer, CancellationToken.None);
                    await output.FlushAsync();
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { return 1; } // the AI app went, or sent something that isn't MCP
        return 0;
    }

    private static string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "";

    private static string? DataDirOverride => Environment.GetEnvironmentVariable("HAOYONG_DATA_DIR") is { Length: > 0 } dir ? dir : null;

    /// <summary>The messages this program writes itself are in the language the app is set to
    /// (Settings › General › Language), else Windows'.</summary>
    private static void UseAppLanguage()
    {
        try
        {
            var dir = DataDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaoyongVideo");
            var file = Path.Combine(dir, "settings.json");
            if (!File.Exists(file)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("language", out var l)
                && l.ValueKind == JsonValueKind.String && l.GetString() is { Length: > 0 } language)
                CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = new CultureInfo(language);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or CultureNotFoundException) { }
    }

    /// <summary>The connection to the running app: made at the first call, made again after the
    /// app was closed and opened.</summary>
    private sealed class AppLink : IDisposable
    {
        private NamedPipeClientStream? _pipe;
        private int _nextId;

        public void Dispose() => _pipe?.Dispose();

        public async Task<McpAnswer> CallAsync(string command, JsonElement arguments, string? clientName)
        {
            for (var attempt = 0; ; attempt++)
            {
                if (_pipe is null && await ConnectAsync(clientName) is { } why) return new(false, why);
                var pipe = _pipe!;
                using var limit = new CancellationTokenSource(AnswerWithin);
                try { await RemoteProtocol.WriteLineAsync(pipe, RemoteProtocol.Request(++_nextId, command, arguments), limit.Token); }
                catch (Exception e) when (e is IOException or ObjectDisposedException)
                {
                    // The app was closed since the last call (nothing was sent): connect again, once.
                    Drop();
                    if (attempt == 0) continue;
                    return new(false, Localization.L("Haoyong Video didn't answer. Try again."));
                }
                try
                {
                    if (await RemoteProtocol.ReadLineAsync(pipe, limit.Token) is { } line) return Read(line);
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or InvalidDataException or ObjectDisposedException) { }
                Drop(); // an answer that comes late must not be taken for the next call's
                return new(false, Localization.L("Haoyong Video didn't answer. Try again."));
            }
        }

        private void Drop()
        {
            _pipe?.Dispose();
            _pipe = null;
        }

        /// <summary>Connects and says who is calling; the reason, in words, when it can't.</summary>
        private async Task<string?> ConnectAsync(string? clientName)
        {
            var name = RemoteProtocol.PipeName(WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName, DataDirOverride);
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.ConnectAsync((int)ConnectWithin.TotalMilliseconds);
                using var limit = new CancellationTokenSource(AnswerWithin);
                var hello = JsonSerializer.SerializeToElement(new System.Text.Json.Nodes.JsonObject { ["client"] = clientName });
                await RemoteProtocol.WriteLineAsync(pipe, RemoteProtocol.Request(++_nextId, "hello", hello), limit.Token);
                if (await RemoteProtocol.ReadLineAsync(pipe, limit.Token) is null) throw new IOException();
                _pipe = pipe;
                return null;
            }
            catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
            {
                pipe.Dispose();
                // No pipe: the app isn't open, or it is and the switch in its settings is off.
                return Localization.L(AppIsRunning()
                    ? "AI control is off. In Haoyong Video, turn on Settings › General › Let AI apps control the player."
                    : "Haoyong Video isn't running. Open it and try again.");
            }
        }

        private static bool AppIsRunning()
        {
            try
            {
                var found = Process.GetProcessesByName("HaoyongVideo");
                foreach (var p in found) p.Dispose();
                return found.Length > 0;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        }

        /// <summary>The app's answer as the tool's text: the result as JSON, or why not.</summary>
        private static McpAnswer Read(string line)
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True && root.TryGetProperty("result", out var result))
                    return new(true, result.GetRawText());
                if (root.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var message) && message.GetString() is { } text)
                    return new(false, text);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
            return new(false, Localization.L("Haoyong Video didn't answer. Try again."));
        }
    }
}
