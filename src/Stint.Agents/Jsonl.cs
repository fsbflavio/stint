using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Stint.Core;

namespace Stint.Agents;

internal static partial class Jsonl
{
    /// <summary>
    /// Reads lines from a session file that the agent may still be appending to,
    /// skipping a trailing partial line or any line that is not valid JSON. A file that cannot
    /// be opened has no lines and is recorded in <paramref name="unreadable"/>.
    /// </summary>
    public static IEnumerable<string> ReadLines(string path, UnreadablePaths? unreadable)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                                    FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unreadable?.AddFile(path, ex);
            yield break;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
                yield return line;
        }
    }

    public static JsonDocument? TryParse(string line)
    {
        try { return JsonDocument.Parse(line); }
        catch (JsonException) { return null; }
    }

    public static string? GetString(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Turns a raw first prompt into a one-line title: drops markup the CLIs wrap around
    /// pasted or injected content and keeps the first meaningful line.
    /// </summary>
    public static string? ToTitle(string? text, int maxLength = 80)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var stripped = Tag().Replace(text, " ");
        var line = stripped.Split('\n')
                           .Select(l => Whitespace().Replace(l, " ").Trim())
                           .FirstOrDefault(l => l.Length > 0);
        if (line is null)
            return null;
        return Text.Truncate(line, maxLength);
    }

    /// <summary>Argument names that say what a tool call did, most telling first.</summary>
    private static readonly string[] SummaryKeys =
        ["command", "cmd", "file_path", "path", "pattern", "url", "query", "description", "prompt"];

    /// <summary><c>Name: main argument</c> on one line, or the raw arguments cut short.</summary>
    public static string ToolCall(string name, JsonElement input)
    {
        if (input.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in SummaryKeys)
            {
                if (!input.TryGetProperty(key, out var value))
                    continue;
                var text = value.ValueKind == JsonValueKind.Array
                    ? string.Join(' ', value.EnumerateArray().Select(v => v.ToString()))
                    : value.ToString();
                return $"{name}: {OneLine(text)}";
            }
        }
        return input.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? name : $"{name}: {OneLine(input.GetRawText())}";
    }

    public static string OneLine(string text) =>
        Text.Truncate(Whitespace().Replace(text, " ").Trim(), 200);

    /// <summary>Tool output is a string, or an array of parts carrying <c>text</c>.</summary>
    public static string ContentText(JsonElement content) => content.ValueKind switch
    {
        JsonValueKind.String => content.GetString() ?? "",
        JsonValueKind.Array => string.Join("\n", content.EnumerateArray()
                                                       .Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : p.GetString("text"))
                                                       .Where(t => !string.IsNullOrEmpty(t))),
        JsonValueKind.Undefined or JsonValueKind.Null => "",
        _ => content.GetRawText(),
    };

    public static DateTimeOffset? Timestamp(JsonElement root) =>
        DateTimeOffset.TryParse(root.GetString("timestamp"), out var time) ? time : null;

    [GeneratedRegex(@"<[^<>\n]{1,200}>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
