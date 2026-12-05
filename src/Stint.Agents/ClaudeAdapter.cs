using System.Text.Json;
using Stint.Core;

namespace Stint.Agents;

/// <summary>
/// Claude Code keeps one <c>&lt;id&gt;.jsonl</c> per session under
/// <c>$CLAUDE_CONFIG_DIR/projects/&lt;encoded cwd&gt;/</c>. Subfolders of a project folder hold
/// subagent transcripts and are not sessions.
/// </summary>
public class ClaudeAdapter(string? defaultHome = null) : IAgentAdapter
{
    public string Name => "claude";
    public string HomeVariable => "CLAUDE_CONFIG_DIR";

    public string GetHomeDirectory(AgentProfile profile) =>
        profile.GetEnv(HomeVariable) ?? defaultHome ?? PathUtil.FromEnvironment(HomeVariable) ?? Path.Combine(PathUtil.UserHome, ".claude");

    public IEnumerable<NativeSession> ListSessions(string? cwd, AgentProfile profile)
    {
        var projects = Path.Combine(GetHomeDirectory(profile), "projects");
        if (!Directory.Exists(projects))
            yield break;

        var prefix = cwd is null ? null : EncodePrefix(cwd);
        foreach (var dir in Directory.EnumerateDirectories(projects))
        {
            if (prefix is not null && !Path.GetFileName(dir).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var file in Directory.EnumerateFiles(dir, "*.jsonl"))
            {
                var session = ReadSession(file, profile.Name);
                if (session is not null && (cwd is null || PathUtil.IsSameOrUnder(session.Cwd, cwd)))
                    yield return session;
            }
        }
    }

    public IEnumerable<SessionFile> ListSessionFiles(AgentProfile profile)
    {
        var projects = Path.Combine(GetHomeDirectory(profile), "projects");
        if (!Directory.Exists(projects))
            return [];
        return Directory.EnumerateDirectories(projects)
                        .SelectMany(dir => Directory.EnumerateFiles(dir, "*.jsonl"))
                        .Select(file => new SessionFile(Name, Path.GetFileNameWithoutExtension(file), profile.Name, file));
    }

    public NativeSession? ReadSession(SessionFile file, AgentProfile profile) => ReadSession(file.Path, profile.Name);

    public LaunchSpec Resume(string sessionId, string cwd) =>
        new("claude", ["--resume", sessionId], cwd);

    /// <remarks>The prompt goes first: <c>--add-dir</c> takes any number of folders and would
    /// swallow a prompt that followed it.</remarks>
    public LaunchSpec StartNew(string cwd, string? firstMessage, string? readableDir = null)
    {
        var id = Guid.NewGuid().ToString();
        List<string> args = [];
        if (!string.IsNullOrEmpty(firstMessage))
            args.Add(firstMessage);
        args.AddRange(["--session-id", id]);
        if (readableDir is not null)
            args.AddRange(["--add-dir", readableDir]);
        return new LaunchSpec("claude", [.. args], cwd, id);
    }

    /// <summary>
    /// Claude names the project folder by replacing every non-alphanumeric character of the
    /// cwd with '-'. That mapping is lossy and long names get a hash suffix, so it only serves
    /// as a prefix filter; the cwd recorded inside the file is authoritative.
    /// </summary>
    internal static string EncodePrefix(string cwd)
    {
        var chars = PathUtil.Normalize(cwd).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        return new string(chars, 0, Math.Min(chars.Length, 150));
    }

    internal static NativeSession? ReadSession(string file, string profile)
    {
        string? id = null, cwd = null, customTitle = null, agentName = null, aiTitle = null, firstPrompt = null;

        foreach (var line in Jsonl.ReadLines(file))
        {
            var isUser = (cwd is null || firstPrompt is null) && line.Contains("\"type\":\"user\"");
            var isTitle = line.Contains("\"type\":\"custom-title\"") || line.Contains("\"type\":\"ai-title\"")
                          || line.Contains("\"type\":\"agent-name\"");
            if (!isUser && !isTitle)
                continue;

            using var doc = Jsonl.TryParse(line);
            if (doc is null)
                continue;
            var root = doc.RootElement;

            switch (root.GetString("type"))
            {
                case "user":
                    id ??= root.GetString("sessionId");
                    cwd ??= root.GetString("cwd");
                    firstPrompt ??= Entries(root).FirstOrDefault(e => e.Role == TranscriptRole.User)?.Text;
                    break;
                case "custom-title":
                    customTitle = root.GetString("customTitle") ?? customTitle;
                    break;
                case "agent-name":
                    agentName = root.GetString("agentName") ?? agentName;
                    break;
                case "ai-title":
                    aiTitle = root.GetString("aiTitle") ?? aiTitle;
                    break;
            }
        }

        if (cwd is null)
            return null;

        id ??= Path.GetFileNameWithoutExtension(file);
        var title = customTitle ?? agentName ?? aiTitle ?? Jsonl.ToTitle(firstPrompt);
        return new NativeSession("claude", id, profile, title, cwd, File.GetLastWriteTimeUtc(file),
                                 Handoff.SourceIdOf(firstPrompt));
    }

    public IEnumerable<TranscriptEntry> ReadTranscript(SessionFile file)
    {
        foreach (var line in Jsonl.ReadLines(file.Path))
        {
            if (!line.Contains("\"type\":\"user\"") && !line.Contains("\"type\":\"assistant\""))
                continue;
            using var doc = Jsonl.TryParse(line);
            if (doc is null || doc.RootElement.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True)
                continue;
            foreach (var entry in Entries(doc.RootElement))
                yield return entry;
        }
    }

    /// <summary>
    /// What one user or assistant record says. Message content is either a plain string or an
    /// array of parts; a string is read as a single text part. Tool results come back as user
    /// records, so only text parts count as something the user typed.
    /// </summary>
    private static IEnumerable<TranscriptEntry> Entries(JsonElement root)
    {
        if (IsMeta(root) || !root.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content))
            yield break;

        var assistant = root.GetString("type") == "assistant";
        var time = Jsonl.Timestamp(root);
        IEnumerable<JsonElement> parts = content.ValueKind switch
        {
            JsonValueKind.Array => content.EnumerateArray(),
            JsonValueKind.String => [content],
            _ => [],
        };

        foreach (var part in parts)
        {
            switch (part.ValueKind == JsonValueKind.String ? "text" : part.GetString("type"))
            {
                case "text":
                    var text = part.ValueKind == JsonValueKind.String ? part.GetString() : part.GetString("text");
                    if (string.IsNullOrWhiteSpace(text))
                        break;
                    if (assistant)
                        yield return new TranscriptEntry(TranscriptRole.Assistant, text, time);
                    else if (!IsCommandEcho(text))
                        yield return new TranscriptEntry(TranscriptRole.User, text, time);
                    break;
                case "tool_use":
                    part.TryGetProperty("input", out var input);
                    yield return new TranscriptEntry(TranscriptRole.ToolCall, Jsonl.ToolCall(part.GetString("name") ?? "tool", input), time);
                    break;
                case "tool_result":
                    part.TryGetProperty("content", out var result);
                    yield return new TranscriptEntry(TranscriptRole.ToolResult, Jsonl.ContentText(result), time);
                    break;
            }
        }
    }

    /// <summary>Slash commands and their local output are recorded as user text wrapped in tags.</summary>
    private static bool IsCommandEcho(string text) =>
        text.StartsWith("<command-", StringComparison.Ordinal) || text.StartsWith("<local-command-", StringComparison.Ordinal);

    private static bool IsMeta(JsonElement root) =>
        root.TryGetProperty("isMeta", out var meta) && meta.ValueKind == JsonValueKind.True;
}
