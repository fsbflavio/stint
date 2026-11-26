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

    public string GetHomeDirectory(AgentProfile profile) =>
        profile.GetEnv("CLAUDE_CONFIG_DIR") ?? defaultHome ?? Path.Combine(PathUtil.UserHome, ".claude");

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

    public string? GetTranscriptPath(string sessionId, AgentProfile profile)
    {
        var projects = Path.Combine(GetHomeDirectory(profile), "projects");
        if (!Directory.Exists(projects))
            return null;
        return Directory.EnumerateDirectories(projects)
                        .Select(d => Path.Combine(d, sessionId + ".jsonl"))
                        .FirstOrDefault(File.Exists);
    }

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
                    if (firstPrompt is null && !IsMeta(root))
                        firstPrompt = Jsonl.ToTitle(UserText(root));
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
        var title = customTitle ?? agentName ?? aiTitle ?? firstPrompt;
        return new NativeSession("claude", id, profile, title, cwd, File.GetLastWriteTimeUtc(file));
    }

    private static bool IsMeta(JsonElement root) =>
        root.TryGetProperty("isMeta", out var meta) && meta.ValueKind == JsonValueKind.True;

    private static string? UserText(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content))
            return null;

        if (content.ValueKind == JsonValueKind.String)
            return content.GetString();
        if (content.ValueKind != JsonValueKind.Array)
            return null;

        // Tool results come back as user records too; only typed text counts as a prompt.
        return content.EnumerateArray()
                      .Where(part => part.GetString("type") == "text")
                      .Select(part => part.GetString("text"))
                      .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));
    }
}
