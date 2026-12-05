using System.Text.Json;
using Stint.Core;

namespace Stint.Agents;

/// <summary>
/// Codex writes <c>$CODEX_HOME/sessions/YYYY/MM/DD/rollout-&lt;timestamp&gt;-&lt;id&gt;.jsonl</c>,
/// whose first line is a <c>session_meta</c> record carrying id and cwd. Thread names live in
/// <c>session_index.jsonl</c>, appended on every rename, so the last entry for an id wins.
/// </summary>
public class CodexAdapter(string? defaultHome = null) : IAgentAdapter
{
    public string Name => "codex";
    public string HomeVariable => "CODEX_HOME";

    public string GetHomeDirectory(AgentProfile profile) =>
        profile.GetEnv(HomeVariable) ?? defaultHome ?? PathUtil.FromEnvironment(HomeVariable) ?? Path.Combine(PathUtil.UserHome, ".codex");

    public IEnumerable<NativeSession> ListSessions(string? cwd, AgentProfile profile)
    {
        var home = GetHomeDirectory(profile);
        var names = ThreadNames(home);

        foreach (var file in EnumerateRollouts(home))
        {
            var session = ReadSession(file, profile.Name, cwd, names);
            if (session is not null)
                yield return session;
        }
    }

    public IEnumerable<SessionFile> ListSessionFiles(AgentProfile profile) =>
        EnumerateRollouts(GetHomeDirectory(profile))
            .Select(file => new SessionFile(Name, IdFromFileName(file), profile.Name, file));

    public NativeSession? ReadSession(SessionFile file, AgentProfile profile) =>
        ReadSession(file.Path, profile.Name, null, ThreadNames(GetHomeDirectory(profile)));

    private readonly Dictionary<string, (DateTime Written, Dictionary<string, string> Names)> _threadNames =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The index is re-read only when Codex has written to it since, so reading many sessions
    /// of one home (list, open, the handoff watcher) parses it once.
    /// </summary>
    private Dictionary<string, string> ThreadNames(string home)
    {
        var written = File.GetLastWriteTimeUtc(Path.Combine(home, "session_index.jsonl"));
        if (_threadNames.TryGetValue(home, out var cached) && cached.Written == written)
            return cached.Names;
        var names = ReadThreadNames(home);
        _threadNames[home] = (written, names);
        return names;
    }

    /// <summary>Rollout names end with the session's 36-character UUID.</summary>
    private static string IdFromFileName(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length > 36 ? name[^36..] : name;
    }

    public LaunchSpec Resume(string sessionId, string cwd) =>
        new("codex", ["resume", sessionId], cwd);

    /// <remarks>Codex's sandbox already lets it read outside the workspace, and its
    /// <c>--add-dir</c> would grant write access, so <paramref name="readableDir"/> is not passed.</remarks>
    public LaunchSpec StartNew(string cwd, string? firstMessage, string? readableDir = null) =>
        new("codex", string.IsNullOrEmpty(firstMessage) ? [] : [firstMessage], cwd);

    private static IEnumerable<string> EnumerateRollouts(string home)
    {
        foreach (var folder in new[] { "sessions", "archived_sessions" })
        {
            var root = Path.Combine(home, folder);
            if (!Directory.Exists(root))
                continue;
            foreach (var file in Directory.EnumerateFiles(root, "rollout-*.jsonl", SearchOption.AllDirectories))
                yield return file;
        }
    }

    internal static Dictionary<string, string> ReadThreadNames(string home)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var index = Path.Combine(home, "session_index.jsonl");
        if (!File.Exists(index))
            return names;

        foreach (var line in Jsonl.ReadLines(index))
        {
            using var doc = Jsonl.TryParse(line);
            if (doc?.RootElement.GetString("id") is { } id && doc.RootElement.GetString("thread_name") is { Length: > 0 } name)
                names[id] = name;
        }
        return names;
    }

    internal static NativeSession? ReadSession(string file, string profile, string? cwdFilter,
                                               IReadOnlyDictionary<string, string> names)
    {
        string? id = null, cwd = null, firstPrompt = null;

        foreach (var line in Jsonl.ReadLines(file))
        {
            if (id is not null && !line.Contains("\"role\":\"user\""))
                continue;

            using var doc = Jsonl.TryParse(line);
            if (doc is null)
                continue;
            var root = doc.RootElement;

            if (id is null)
            {
                if (root.GetString("type") != "session_meta" || !root.TryGetProperty("payload", out var meta))
                    return null;

                id = meta.GetString("id") ?? meta.GetString("session_id");
                cwd = meta.GetString("cwd");
                // Guardian reviews and other internal threads are spawned by Codex itself.
                var source = meta.GetString("thread_source");
                if (id is null || cwd is null || source is not null && source != "user")
                    return null;
                if (cwdFilter is not null && !PathUtil.IsSameOrUnder(cwd, cwdFilter))
                    return null;
                continue;
            }

            // Read even when the thread is named: it is also where a handed-off session says
            // which session it came from.
            if (UserPrompt(root) is { } prompt)
            {
                firstPrompt = prompt;
                break;
            }
        }

        if (id is null || cwd is null)
            return null;

        var title = names.TryGetValue(id, out var name) ? name : Jsonl.ToTitle(firstPrompt);
        return new NativeSession("codex", id, profile, title, cwd, File.GetLastWriteTimeUtc(file),
                                 Handoff.SourceIdOf(firstPrompt));
    }

    public IEnumerable<TranscriptEntry> ReadTranscript(SessionFile file)
    {
        foreach (var line in Jsonl.ReadLines(file.Path))
        {
            if (!line.Contains("\"type\":\"response_item\""))
                continue;
            using var doc = Jsonl.TryParse(line);
            if (doc is null || !doc.RootElement.TryGetProperty("payload", out var payload))
                continue;

            var time = Jsonl.Timestamp(doc.RootElement);
            switch (payload.GetString("type"))
            {
                case "message":
                    foreach (var entry in MessageEntries(payload, time))
                        yield return entry;
                    break;
                case "function_call":
                    using (var args = Jsonl.TryParse(payload.GetString("arguments") ?? "null"))
                        yield return new TranscriptEntry(TranscriptRole.ToolCall,
                            Jsonl.ToolCall(payload.GetString("name") ?? "tool", args?.RootElement ?? default), time);
                    break;
                case "custom_tool_call":
                    yield return new TranscriptEntry(TranscriptRole.ToolCall,
                        $"{payload.GetString("name") ?? "tool"}: {Jsonl.OneLine(payload.GetString("input") ?? "")}", time);
                    break;
                case "function_call_output" or "custom_tool_call_output":
                    payload.TryGetProperty("output", out var output);
                    yield return new TranscriptEntry(TranscriptRole.ToolResult, Jsonl.ContentText(output), time);
                    break;
            }
        }
    }

    /// <summary>
    /// The text of a user or assistant message. AGENTS.md and environment context arrive as
    /// user messages too, always wrapped in markup, and are left out: nobody typed them.
    /// </summary>
    private static IEnumerable<TranscriptEntry> MessageEntries(JsonElement payload, DateTimeOffset? time)
    {
        var role = payload.GetString("role") switch
        {
            "user" => TranscriptRole.User,
            "assistant" => TranscriptRole.Assistant,
            _ => (TranscriptRole?)null,
        };
        if (role is null || !payload.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var part in content.EnumerateArray())
        {
            var text = part.GetString("text");
            if (string.IsNullOrWhiteSpace(text) || role == TranscriptRole.User && IsInjected(text))
                continue;
            yield return new TranscriptEntry(role.Value, text, time);
        }
    }

    private static bool IsInjected(string text)
    {
        var trimmed = text.TrimStart();
        return trimmed.StartsWith('<') || trimmed.StartsWith("# AGENTS.md", StringComparison.Ordinal);
    }

    private static string? UserPrompt(JsonElement root) =>
        root.GetString("type") == "response_item" && root.TryGetProperty("payload", out var payload)
        && payload.GetString("type") == "message"
            ? MessageEntries(payload, null).FirstOrDefault(e => e.Role == TranscriptRole.User)?.Text
            : null;
}
