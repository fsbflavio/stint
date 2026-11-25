namespace Stint.Core;

public interface IAgentAdapter
{
    string Name { get; }
    IEnumerable<NativeSession> ListSessions(string? cwd, AgentProfile profile);
    string? GetTranscriptPath(string sessionId, AgentProfile profile);
    LaunchSpec Resume(string sessionId, string cwd);
    LaunchSpec StartNew(string cwd, string? firstMessage);

    /// <summary>
    /// Where this agent keeps its state for a profile, so profiles that resolve
    /// to the same place are scanned once.
    /// </summary>
    string GetHomeDirectory(AgentProfile profile);
}

public record NativeSession(string Agent, string Id, string Profile, string? Title,
                            string Cwd, DateTimeOffset LastActivity);

/// <param name="SessionId">Set when the agent lets the caller choose the id up front.</param>
public record LaunchSpec(string FileName, string[] Args, string Cwd, string? SessionId = null);

public record TerminalTab(LaunchSpec Spec, IReadOnlyDictionary<string, string> Env, string Title);

public interface ITerminalLauncher
{
    void Open(IEnumerable<TerminalTab> tabs);
}

public record AgentProfile(string Name, IReadOnlyDictionary<string, string> Env)
{
    public const string DefaultName = "default";

    public static AgentProfile Default { get; } = new(DefaultName, new Dictionary<string, string>());

    public string? GetEnv(string key) =>
        Env.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}
