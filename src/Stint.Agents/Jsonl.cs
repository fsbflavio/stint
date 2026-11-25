using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Stint.Agents;

internal static partial class Jsonl
{
    /// <summary>
    /// Reads lines from a session file that the agent may still be appending to,
    /// skipping a trailing partial line or any line that is not valid JSON.
    /// </summary>
    public static IEnumerable<string> ReadLines(string path)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                                    FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
        }
        catch (IOException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }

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
        return line.Length <= maxLength ? line : line[..(maxLength - 1)].TrimEnd() + "…";
    }

    [GeneratedRegex(@"<[^<>\n]{1,200}>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
