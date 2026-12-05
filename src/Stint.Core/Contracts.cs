namespace Stint.Core;

public interface IAgentAdapter
{
    string Name { get; }
    IEnumerable<NativeSession> ListSessions(string? cwd, AgentProfile profile);

    /// <summary>
    /// Session files and their ids, taken from file names only. Cheap enough to run over every
    /// session on each command; may include files <see cref="ReadSession"/> later rejects.
    /// </summary>
    IEnumerable<SessionFile> ListSessionFiles(AgentProfile profile);

    NativeSession? ReadSession(SessionFile file, AgentProfile profile);

    /// <summary>The conversation in the file, for exporting it to another agent.</summary>
    IEnumerable<TranscriptEntry> ReadTranscript(SessionFile file);

    LaunchSpec Resume(string sessionId, string cwd);
    /// <param name="readableDir">A folder outside <paramref name="cwd"/> the agent will be asked
    /// to read, such as another agent's transcripts; agents that prompt before reading outside
    /// the project get it allowed up front.</param>
    LaunchSpec StartNew(string cwd, string? firstMessage, string? readableDir = null);

    /// <summary>The environment variable that moves the agent's home, e.g. CLAUDE_CONFIG_DIR.</summary>
    string HomeVariable { get; }

    /// <summary>
    /// Where this agent keeps its state for a profile, so profiles that resolve
    /// to the same place are scanned once. A profile that does not set <see cref="HomeVariable"/>
    /// launches the agent with this shell's value of it, so that value is where its sessions are.
    /// </summary>
    string GetHomeDirectory(AgentProfile profile);
}

/// <summary>Agent plus id, compared without case: what makes two sessions the same one.</summary>
public readonly record struct SessionKey
{
    public SessionKey(string agent, string id)
    {
        Agent = agent.ToLowerInvariant();
        Id = id.ToLowerInvariant();
    }

    public string Agent { get; }
    public string Id { get; }
}

/// <param name="HandoffFrom">The session this one was started from by <c>stint handoff</c>,
/// read from its first message; see <see cref="Handoff.SourceIdOf"/>.</param>
public record NativeSession(string Agent, string Id, string Profile, string? Title,
                            string Cwd, DateTimeOffset LastActivity, string? HandoffFrom = null)
{
    public SessionKey Key => new(Agent, Id);
}

public record SessionFile(string Agent, string Id, string Profile, string Path)
{
    public SessionKey Key => new(Agent, Id);
}

/// <param name="SessionId">Set when the agent lets the caller choose the id up front.</param>
public record LaunchSpec(string FileName, string[] Args, string Cwd, string? SessionId = null);

public record AgentProfile(string Name, IReadOnlyDictionary<string, string> Env)
{
    public const string DefaultName = "default";

    public string? GetEnv(string key) =>
        Env.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}
