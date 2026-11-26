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

    public string GetHomeDirectory(AgentProfile profile) =>
        profile.GetEnv("CODEX_HOME") ?? defaultHome ?? Path.Combine(PathUtil.UserHome, ".codex");

    public IEnumerable<NativeSession> ListSessions(string? cwd, AgentProfile profile)
    {
        var home = GetHomeDirectory(profile);
        var names = ReadThreadNames(home);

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
        ReadSession(file.Path, profile.Name, null, ReadThreadNames(GetHomeDirectory(profile)));

    /// <summary>Rollout names end with the session's 36-character UUID.</summary>
    private static string IdFromFileName(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length > 36 ? name[^36..] : name;
    }

    public string? GetTranscriptPath(string sessionId, AgentProfile profile) =>
        EnumerateRollouts(GetHomeDirectory(profile))
            .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).EndsWith(sessionId, StringComparison.OrdinalIgnoreCase));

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
                if (names.ContainsKey(id))
                    break;
                continue;
            }

            if (UserPrompt(root) is { } prompt)
            {
                firstPrompt = Jsonl.ToTitle(prompt);
                break;
            }
        }

        if (id is null || cwd is null)
            return null;

        var title = names.TryGetValue(id, out var name) ? name : firstPrompt;
        return new NativeSession("codex", id, profile, title, cwd, File.GetLastWriteTimeUtc(file));
    }

    /// <summary>
    /// The first user-role message whose text is typed by a person; Codex also injects
    /// AGENTS.md and environment context as user-role messages, always wrapped in markup.
    /// </summary>
    private static string? UserPrompt(JsonElement root)
    {
        if (root.GetString("type") != "response_item" || !root.TryGetProperty("payload", out var payload))
            return null;
        if (payload.GetString("type") != "message" || payload.GetString("role") != "user")
            return null;
        if (!payload.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var part in content.EnumerateArray())
        {
            var text = part.GetString("text")?.TrimStart();
            if (string.IsNullOrEmpty(text) || text.StartsWith('<') || text.StartsWith("# AGENTS.md", StringComparison.Ordinal))
                continue;
            return text;
        }
        return null;
    }
}
