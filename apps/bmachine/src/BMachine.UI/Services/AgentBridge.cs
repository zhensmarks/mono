using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BMachine.UI.Services;

/// <summary>Perintah lokal yang dikirim CLI/MCP ke Dynamic Island lewat folder antrean.</summary>
public enum AgentCommandKind
{
    SetActivity,
    ClearActivity,
    Toast,
    SendNote
}

public sealed record AgentCommand(
    AgentCommandKind Kind,
    string? Title = null,
    string? Detail = null,
    string? Body = null,
    int? Progress = null,
    string? Text = null,
    string? Message = null);

/// <summary>
/// Jembatan AI Agent ala Luna Land: CLI/MCP menulis file JSON ke
/// <c>%APPDATA%\\BMachine\\agent-queue\\*.json</c> secara atomik; aplikasi yang sedang
/// berjalan membaca antrean lalu menampilkan status, toast, atau catatan di Dynamic Island.
/// Format file dan protokol MCP stabil supaya CLI dan server MCP bisa hidup terpisah.
/// </summary>
public static class AgentBridge
{
    public const string QueueFolderName = "agent-queue";
    public const string McpProtocolVersion = "2024-11-05";
    public const string QueueFilePattern = "*.json";

    public static string QueueDirectory(string appDataDir) =>
        Path.Combine(appDataDir, QueueFolderName);

    /// <summary>Tulis perintah ke antrean secara atomik (.next → rename .json).</summary>
    private static long _sequence;

    public static string Enqueue(string appDataDir, AgentCommand command)
    {
        if (string.IsNullOrWhiteSpace(appDataDir))
            throw new ArgumentException("App data directory is required.", nameof(appDataDir));

        var dir = QueueDirectory(appDataDir);
        Directory.CreateDirectory(dir);
        var tick = DateTime.UtcNow.Ticks;
        var sequence = Interlocked.Increment(ref _sequence);
        var stem = $"{tick:D19}-{Environment.ProcessId:D6}-{sequence:D8}-{Guid.NewGuid():N}";
        var tmp = Path.Combine(dir, stem + ".next");
        var final = Path.Combine(dir, stem + ".json");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(ToJsonObject(command));
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, final, overwrite: false);
        return final;
    }

    public static JsonObject ToJsonObject(AgentCommand command)
    {
        var obj = new JsonObject
        {
            ["cmd"] = command.Kind switch
            {
                AgentCommandKind.SetActivity => "set_activity",
                AgentCommandKind.ClearActivity => "clear_activity",
                AgentCommandKind.Toast => "toast",
                AgentCommandKind.SendNote => "send_note",
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            }
        };
        if (!string.IsNullOrWhiteSpace(command.Title)) obj["title"] = command.Title;
        if (!string.IsNullOrWhiteSpace(command.Detail)) obj["detail"] = command.Detail;
        if (!string.IsNullOrWhiteSpace(command.Body)) obj["body"] = command.Body;
        if (command.Progress is { } progress) obj["progress"] = Math.Clamp(progress, 0, 100);
        if (!string.IsNullOrWhiteSpace(command.Text)) obj["text"] = command.Text;
        if (!string.IsNullOrWhiteSpace(command.Message)) obj["message"] = command.Message;
        return obj;
    }

    public static AgentCommand? TryParse(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        var cmd = (obj["cmd"]?.GetValue<string>() ?? obj["command"]?.GetValue<string>() ?? "").Trim().ToLowerInvariant();
        string? String(string key) => obj[key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        int? Integer(string key)
        {
            if (obj[key] is not JsonValue v) return null;
            if (v.TryGetValue<int>(out var i)) return Math.Clamp(i, 0, 100);
            if (v.TryGetValue<double>(out var d) && double.IsFinite(d)) return Math.Clamp((int)Math.Round(d), 0, 100);
            return null;
        }

        switch (cmd)
        {
            case "set_activity":
            case "status":
            case "activity":
                var title = String("title");
                if (title is null) return null;
                return new AgentCommand(AgentCommandKind.SetActivity, Title: title,
                    Detail: String("detail"), Progress: Integer("progress"));
            case "clear_activity":
            case "clear":
                return new AgentCommand(AgentCommandKind.ClearActivity, Message: String("message"));
            case "toast":
                var toastTitle = String("title") ?? "AI Agent";
                var body = String("body") ?? String("text") ?? String("message");
                if (body is null) return null;
                return new AgentCommand(AgentCommandKind.Toast, Title: toastTitle, Body: body);
            case "send_note":
            case "note":
                var text = String("text") ?? String("body") ?? String("message");
                if (text is null) return null;
                return new AgentCommand(AgentCommandKind.SendNote, Title: String("title"), Text: text);
            default:
                return null;
        }
    }

    public static AgentCommand? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return TryParse(JsonNode.Parse(json)); }
        catch (JsonException) { return null; }
    }

    /// <summary>Ambil semua perintah yang siap, urut nama file (kronologis), lalu hapus filenya.</summary>
    public static IReadOnlyList<AgentCommand> Drain(string appDataDir)
    {
        var dir = QueueDirectory(appDataDir);
        if (!Directory.Exists(dir)) return Array.Empty<AgentCommand>();
        var result = new List<AgentCommand>();
        string[] paths;
        try
        {
            paths = Directory.EnumerateFiles(dir, QueueFilePattern, SearchOption.TopDirectoryOnly)
                .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                .ToArray();
        }
        catch (IOException) { return result; }
        catch (UnauthorizedAccessException) { return result; }

        foreach (var path in paths)
        {
            try
            {
                var command = TryParse(File.ReadAllText(path, Encoding.UTF8));
                if (command is not null) result.Add(command);
            }
            catch (IOException) { /* Another process may be rotating the queue file. */ }
            catch (UnauthorizedAccessException) { }
            finally
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        return result;
    }

    public static string ServerVersion
    {
        get
        {
            try
            {
                var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
                var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? assembly.GetName().Version?.ToString(3);
                return string.IsNullOrWhiteSpace(version) ? "15.33.3" : version.Split('+')[0];
            }
            catch { return "15.33.3"; }
        }
    }

    /// <summary>Tangani satu baris JSON-RPC MCP. Mengembalikan null untuk notification tanpa id.</summary>
    public static string? HandleMcpRequestLine(string appDataDir, string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        JsonObject? request;
        try { request = JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return ErrorResponse(null, -32700, "Parse error"); }
        if (request is null) return ErrorResponse(null, -32600, "Invalid Request");

        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(method)) return id is null ? null : ErrorResponse(id, -32600, "Invalid Request");
        if (id is null) return null; // MCP notifications (initialized, cancelled) have no reply.

        if (method == "initialize")
        {
            return Serialize(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["result"] = new JsonObject
                {
                    ["protocolVersion"] = McpProtocolVersion,
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "bmachine", ["version"] = ServerVersion }
                }
            });
        }
        if (method == "ping")
            return Serialize(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = new JsonObject() });
        if (method == "tools/list")
        {
            return Serialize(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["result"] = new JsonObject { ["tools"] = ToolsSchema() }
            });
        }
        if (method == "tools/call")
        {
            var parameters = request["params"] as JsonObject;
            var name = parameters?["name"]?.GetValue<string>() ?? "";
            var arguments = parameters?["arguments"] as JsonObject ?? new JsonObject();
            var (ok, message) = CallTool(appDataDir, name, arguments);
            return Serialize(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["result"] = new JsonObject
                {
                    ["isError"] = ok ? null : true,
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = message })
                }
            }.TrimNulls());
        }
        return ErrorResponse(id, -32601, $"Method not found: {method}");
    }

    public static int RunMcpServer(string appDataDir)
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        while (input.ReadLine() is { } line)
        {
            var response = HandleMcpRequestLine(appDataDir, line);
            if (response is not null) output.WriteLine(response);
        }
        return 0;
    }

    private static (bool Ok, string Message) CallTool(string appDataDir, string name, JsonObject args)
    {
        string? String(string key) => args[key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        int? Progress()
        {
            if (args["progress"] is not JsonValue v) return null;
            if (v.TryGetValue<int>(out var i)) return Math.Clamp(i, 0, 100);
            if (v.TryGetValue<double>(out var d) && double.IsFinite(d)) return Math.Clamp((int)Math.Round(d), 0, 100);
            return null;
        }

        switch (name)
        {
            case "bmachine_set_activity":
            {
                var title = String("title");
                if (title is null) return (false, "title must not be empty");
                Enqueue(appDataDir, new AgentCommand(AgentCommandKind.SetActivity, Title: title,
                    Detail: String("detail"), Progress: Progress()));
                return (true, $"Updated Dynamic Island live activity: {title}");
            }
            case "bmachine_clear_activity":
                Enqueue(appDataDir, new AgentCommand(AgentCommandKind.ClearActivity, Message: String("message")));
                return (true, "Cleared Dynamic Island live activity.");
            case "bmachine_toast":
            {
                var body = String("body") ?? String("text");
                if (body is null) return (false, "body must not be empty");
                Enqueue(appDataDir, new AgentCommand(AgentCommandKind.Toast, Title: String("title") ?? "AI Agent", Body: body));
                return (true, "Sent toast to BMachine Dynamic Island.");
            }
            case "bmachine_send_note":
            {
                var text = String("text");
                if (text is null) return (false, "text must not be empty");
                Enqueue(appDataDir, new AgentCommand(AgentCommandKind.SendNote, Title: String("title"), Text: text));
                return (true, "Sent note to BMachine Dynamic Island notes.");
            }
            case "bmachine_drop_file":
            {
                var path = String("path");
                if (path is null || !File.Exists(path)) return (false, $"File not found: {path}");
                var fileName = PhoneTransferService.Current.AddToShelf(path, appDataDir);
                return fileName is null
                    ? (false, "Failed to add file to phone transfer shelf.")
                    : (true, $"Dropped '{fileName}' into BMachine Phone Transfer shelf.");
            }
            default:
                return (false, $"Unknown tool: {name}");
        }
    }

    private static JsonArray ToolsSchema() => new(
        new JsonObject
        {
            ["name"] = "bmachine_set_activity",
            ["description"] = "Display a live AI Agent task and optional percentage progress (0-100) on BMachine Dynamic Island.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["title"] = new JsonObject { ["type"] = "string", ["description"] = "Short task title (e.g. 'Building APK')." },
                    ["detail"] = new JsonObject { ["type"] = "string", ["description"] = "Optional sub-status detail." },
                    ["progress"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = 100, ["description"] = "Optional completion percentage 0..100." }
                },
                ["required"] = new JsonArray("title")
            }
        },
        new JsonObject
        {
            ["name"] = "bmachine_clear_activity",
            ["description"] = "Clear the active AI Agent progress pill on BMachine Dynamic Island and optionally show a completion toast.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["message"] = new JsonObject { ["type"] = "string", ["description"] = "Optional completion notification shown on Dynamic Island." }
                }
            }
        },
        new JsonObject
        {
            ["name"] = "bmachine_toast",
            ["description"] = "Show a short toast on BMachine Dynamic Island.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["title"] = new JsonObject { ["type"] = "string", ["description"] = "Toast title (default 'AI Agent')." },
                    ["body"] = new JsonObject { ["type"] = "string", ["description"] = "Toast body." }
                },
                ["required"] = new JsonArray("body")
            }
        },
        new JsonObject
        {
            ["name"] = "bmachine_send_note",
            ["description"] = "Send a short text note, URL, or snippet to BMachine Dynamic Island notes.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["text"] = new JsonObject { ["type"] = "string", ["description"] = "Text content or link to save in notes." },
                    ["title"] = new JsonObject { ["type"] = "string", ["description"] = "Optional sender/title shown in toast." }
                },
                ["required"] = new JsonArray("text")
            }
        },
        new JsonObject
        {
            ["name"] = "bmachine_drop_file",
            ["description"] = "Copy a local file (finished build, APK, ZIP, report) into BMachine Phone Transfer shelf so the user can download it to their phone immediately.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["path"] = new JsonObject { ["type"] = "string", ["description"] = "Absolute local path to the file to share." }
                },
                ["required"] = new JsonArray("path")
            }
        });

    private static string ErrorResponse(JsonNode? id, int code, string message) => Serialize(new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
    });

    private static string Serialize(JsonObject obj) => obj.ToJsonString();
}

internal static class JsonNodeExtensions
{
    /// <summary>MCP result tidak perlu mengirim isError:null saat sukses.</summary>
    public static JsonObject TrimNulls(this JsonObject obj)
    {
        if (obj["result"] is JsonObject result && result.TryGetPropertyValue("isError", out var value) && value is null)
            result.Remove("isError");
        return obj;
    }
}
