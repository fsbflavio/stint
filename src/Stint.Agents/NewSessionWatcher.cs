using Stint.Core;

namespace Stint.Agents;

/// <summary>
/// Finds the session an agent created after being started, for agents that cannot be given an
/// id up front (Codex). Matching on a marker in the first message, rather than on timing or
/// folder, keeps two sessions started in the same folder at the same time apart.
/// </summary>
public static class NewSessionWatcher
{
    /// <summary>Paths of the agent's session files right now, to tell new ones apart later.</summary>
    public static HashSet<string> Snapshot(IAgentAdapter adapter, AgentProfile profile) =>
        adapter.ListSessionFiles(profile).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static NativeSession? WaitFor(IAgentAdapter adapter, AgentProfile profile, IReadOnlySet<string> existing,
                                         string marker, TimeSpan timeout, TimeSpan? pollInterval = null)
    {
        var deadline = DateTime.UtcNow + timeout;
        do
        {
            var found = adapter.ListSessionFiles(profile)
                .Where(f => !existing.Contains(f.Path) && Jsonl.ReadLines(f.Path).Any(line => line.Contains(marker)))
                .Select(f => adapter.ReadSession(f, profile))
                .FirstOrDefault(s => s is not null);
            if (found is not null)
                return found;
            Thread.Sleep(pollInterval ?? TimeSpan.FromSeconds(1));
        }
        while (DateTime.UtcNow < deadline);
        return null;
    }
}
