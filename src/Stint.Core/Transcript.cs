using System.Text;

namespace Stint.Core;

public enum TranscriptRole { User, Assistant, ToolCall, ToolResult }

/// <summary>One step of a conversation, in a shape every agent's transcript maps to.</summary>
/// <param name="Text">For a tool call, the tool name and its main argument on one line.</param>
public record TranscriptEntry(TranscriptRole Role, string Text, DateTimeOffset? Time = null);

/// <summary>
/// Writes a transcript as Markdown for another agent to read: every message in full, each
/// tool call on one line, and tool results cut short, since they are mostly file contents and
/// command output the reader can reproduce. The header points at the original for the rest.
/// </summary>
public static class TranscriptMarkdown
{
    public const int ResultLines = 10;
    private const int ResultLineLength = 300;

    public static string Write(NativeSession source, string originalPath, IEnumerable<TranscriptEntry> entries)
    {
        var md = new StringBuilder();
        md.AppendLine($"# {source.Title ?? "Untitled session"}")
          .AppendLine()
          .AppendLine($"- Agent: {source.Agent}, session {source.Id}")
          .AppendLine($"- Folder: {source.Cwd}")
          .AppendLine($"- Last activity: {source.LastActivity.ToLocalTime():yyyy-MM-dd HH:mm}")
          .AppendLine($"- Original transcript: {originalPath}")
          .AppendLine($"- Exported by stint. Messages are complete; tool results are cut to {ResultLines} lines.");

        TranscriptRole? speaker = null;
        foreach (var entry in entries)
        {
            var role = entry.Role is TranscriptRole.User ? TranscriptRole.User : TranscriptRole.Assistant;
            if (role != speaker)
            {
                md.AppendLine().AppendLine($"## {(role is TranscriptRole.User ? "User" : "Assistant")}{Time(entry.Time)}").AppendLine();
                speaker = role;
            }

            switch (entry.Role)
            {
                case TranscriptRole.User or TranscriptRole.Assistant:
                    md.AppendLine(entry.Text.Trim()).AppendLine();
                    break;
                case TranscriptRole.ToolCall:
                    md.AppendLine($"▸ {entry.Text}").AppendLine();
                    break;
                case TranscriptRole.ToolResult:
                    AppendResult(md, entry.Text);
                    break;
            }
        }
        return md.ToString();
    }

    private static string Time(DateTimeOffset? time) => time is { } t ? $" ({t.ToLocalTime():yyyy-MM-dd HH:mm})" : "";

    /// <summary>Four-backtick fences, so results that contain Markdown code blocks stay inside.</summary>
    private static void AppendResult(StringBuilder md, string text)
    {
        var lines = text.Replace("\r\n", "\n").TrimEnd().Split('\n');
        md.AppendLine("````");
        foreach (var line in lines.Take(ResultLines))
            md.AppendLine(Text.Truncate(line, ResultLineLength));
        md.AppendLine("````");
        if (lines.Length > ResultLines)
            md.AppendLine($"… ({lines.Length - ResultLines} more lines)");
        md.AppendLine();
    }
}
