using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Services;

/// <summary>
/// Parsing CLI <c>BMachine.App.exe agent ...</c> dan <c>--mcp</c>. Dipanggil dari
/// <c>Program.Main</c> sebelum Avalonia dinyalakan supaya perintah agent tidak membuka GUI.
/// </summary>
public static class AgentBridgeCli
{
    public const string QueueKey = "agent";

    public static bool TryRun(string[] args, string appDataDir, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 0) return false;

        if (args[0] == "--mcp")
        {
            exitCode = AgentBridge.RunMcpServer(appDataDir);
            return true;
        }

        if (!string.Equals(args[0], "agent", StringComparison.OrdinalIgnoreCase)) return false;

        if (args.Length == 1 || IsHelp(args[1]))
        {
            PrintUsage();
            exitCode = 0;
            return true;
        }

        var command = args[1].Trim().ToLowerInvariant();
        var options = new ParsedOptions();
        string? error = null;
        for (var i = 2; i < args.Length && error is null; i++)
        {
            var token = args[i];
            if (token == "--") { continue; }
            if (token.StartsWith("--", StringComparison.Ordinal) || (token.StartsWith("-", StringComparison.Ordinal) && token.Length == 2))
            {
                var eq = token.IndexOf('=');
                var key = eq >= 0 ? token[..eq] : token;
                if (eq >= 0)
                {
                    if (!SetOption(options, key, token[(eq + 1)..])) error = $"unknown option: {key}";
                    continue;
                }
                switch (key.ToLowerInvariant())
                {
                    case "--clear":
                        options.Clear = true;
                        break;
                    case "--help":
                    case "-h":
                        PrintUsage();
                        return true;
                    case "-t":
                    case "--title":
                        if (!TakeValue(args, ref i, out var title)) { error = $"{key} requires a value"; break; }
                        options.Title = title;
                        break;
                    case "-d":
                    case "--detail":
                        if (!TakeValue(args, ref i, out var detail)) { error = $"{key} requires a value"; break; }
                        options.Detail = detail;
                        break;
                    case "-p":
                    case "--progress":
                        if (!TakeValue(args, ref i, out var progressRaw)) { error = $"{key} requires a value"; break; }
                        if (!int.TryParse(progressRaw, System.Globalization.NumberStyles.Integer,
                                System.Globalization.CultureInfo.InvariantCulture, out var progress))
                        {
                            error = $"{key} must be an integer 0..100";
                            break;
                        }
                        options.Progress = Math.Clamp(progress, 0, 100);
                        break;
                    case "-b":
                    case "--body":
                        if (!TakeValue(args, ref i, out var body)) { error = $"{key} requires a value"; break; }
                        options.Body = body;
                        break;
                    case "-x":
                    case "--text":
                        if (!TakeValue(args, ref i, out var text)) { error = $"{key} requires a value"; break; }
                        options.Text = text;
                        break;
                    case "-m":
                    case "--message":
                        if (!TakeValue(args, ref i, out var message)) { error = $"{key} requires a value"; break; }
                        options.Message = message;
                        break;
                    default:
                        error = $"unknown option: {key}";
                        break;
                }
            }
            else
            {
                options.Positional.Add(token);
            }
        }

        if (error is not null)
        {
            WriteError(error);
            PrintUsage(Console.Error);
            exitCode = 2;
            return true;
        }

        try
        {
            if (command is "drop" or "drop-file" or "send")
            {
                var path = options.Positional.Count > 0 ? options.Positional[0] : options.Text;
                if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
                {
                    WriteError("drop membutuhkan path file yang ada");
                    exitCode = 2;
                    return true;
                }
                var added = PhoneTransferService.Current.AddToShelf(path, appDataDir);
                if (added is null)
                {
                    WriteError("gagal menambah file ke rak Phone Transfer");
                    exitCode = 2;
                    return true;
                }
                exitCode = 0;
                return true;
            }
            var queued = BuildCommand(command, options, out error);
            if (queued is null)
            {
                WriteError(error ?? "invalid command");
                exitCode = 2;
                return true;
            }
            AgentBridge.Enqueue(appDataDir, queued);
            exitCode = 0;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            WriteError(ex.Message);
            exitCode = 2;
        }
        return true;
    }

    private static AgentCommand? BuildCommand(string command, ParsedOptions options, out string? error)
    {
        error = null;
        var title = Clean(options.Title);
        var detail = Clean(options.Detail);
        var body = Clean(options.Body);
        var text = Clean(options.Text);
        var message = Clean(options.Message);

        switch (command)
        {
            case "status":
            case "activity":
            case "set-activity":
                if (options.Clear)
                    return new AgentCommand(AgentCommandKind.ClearActivity, Message: message);
                if (title is null)
                {
                    error = "status requires --title (or use status --clear)";
                    return null;
                }
                return new AgentCommand(AgentCommandKind.SetActivity, Title: title, Detail: detail, Progress: options.Progress);
            case "clear":
            case "clear-activity":
                return new AgentCommand(AgentCommandKind.ClearActivity, Message: message);
            case "toast":
                if (body is null)
                {
                    if (options.Positional.Count >= 2)
                    {
                        title ??= Clean(options.Positional[0]);
                        body = Clean(options.Positional[1]);
                    }
                    else if (options.Positional.Count == 1)
                        body = Clean(options.Positional[0]);
                }
                if (body is null)
                {
                    error = "toast requires --body or positional body";
                    return null;
                }
                return new AgentCommand(AgentCommandKind.Toast, Title: title ?? "AI Agent", Body: body);
            case "note":
            case "send-note":
                text ??= options.Positional.Count > 0 ? Clean(options.Positional[0]) : null;
                if (text is null)
                {
                    error = "note requires --text or positional text";
                    return null;
                }
                return new AgentCommand(AgentCommandKind.SendNote, Title: title, Text: text);
            default:
                error = $"unknown agent command: {command}";
                return null;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsHelp(string arg) => arg is "--help" or "-h" or "help";

    private static bool TakeValue(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
        {
            value = "";
            return false;
        }
        value = args[++index];
        return true;
    }

    private static bool SetOption(ParsedOptions options, string key, string value)
    {
        var cleaned = Clean(value);
        switch (key.ToLowerInvariant())
        {
            case "-t": case "--title": options.Title = cleaned; return true;
            case "-d": case "--detail": options.Detail = cleaned; return true;
            case "-b": case "--body": options.Body = cleaned; return true;
            case "-x": case "--text": options.Text = cleaned; return true;
            case "-m": case "--message": options.Message = cleaned; return true;
            case "-p": case "--progress":
                if (!int.TryParse(cleaned, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var progress)) return false;
                options.Progress = Math.Clamp(progress, 0, 100);
                return true;
            default: return false;
        }
    }

    private static void WriteError(string message) => Console.Error.WriteLine("agent: " + message);

    private static void PrintUsage() => PrintUsage(Console.Out);

    private static void PrintUsage(System.IO.TextWriter writer)
    {
        writer.WriteLine("Usage:");
        writer.WriteLine("  BMachine.App.exe agent status -t \"Building\" [-d \"Compiling\"] [-p 75]");
        writer.WriteLine("  BMachine.App.exe agent status --clear [-m \"Build complete\"]");
        writer.WriteLine("  BMachine.App.exe agent toast -t \"Agent\" -b \"Tests passed\"");
        writer.WriteLine("  BMachine.App.exe agent note \"https://example.com\" [-t \"Agent\"]");
        writer.WriteLine("  BMachine.App.exe agent drop \"C:\\path\\to\\file.zip\"");
        writer.WriteLine("  BMachine.App.exe --mcp");
    }

    private sealed class ParsedOptions
    {
        public bool Clear;
        public string? Title;
        public string? Detail;
        public string? Body;
        public string? Text;
        public string? Message;
        public int? Progress;
        public readonly List<string> Positional = new();
    }
}
