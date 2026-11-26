using Stint.Core;

namespace Stint.Agents;

/// <summary>
/// Finds the session an agent created after being started, for agents that cannot be given an
/// id up front (Codex). Matching on a marker in the first message, rather than on timing or
/// folder, keeps two sessions started in the same folder at the same time apart.
/// </summary>
public static class NewSessionWatcher
{
    /// <summary>The first message sits right after the session header and injected context.</summary>
    private const int HeadLines = 50;

    /// <summary>What existed before the agent started, to tell its new file apart later.</summary>
    public record Baseline(IReadOnlySet<string> Paths, DateTime TakenUtc);

    public static Baseline Snapshot(IAgentAdapter adapter, AgentProfile profile) =>
        new(adapter.ListSessionFiles(profile).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase),
            DateTime.UtcNow);

    public static NativeSession? WaitFor(IAgentAdapter adapter, AgentProfile profile, Baseline baseline,
                                         string marker, TimeSpan timeout, TimeSpan? pollInterval = null)
    {
        // Files whose head is complete without the marker belong to some other session.
        var ruledOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deadline = DateTime.UtcNow + timeout;
        do
        {
            foreach (var file in adapter.ListSessionFiles(profile))
            {
                if (baseline.Paths.Contains(file.Path) || ruledOut.Contains(file.Path)
                    || File.GetLastWriteTimeUtc(file.Path) < baseline.TakenUtc)
                    continue;

                var head = Jsonl.ReadLines(file.Path).Take(HeadLines).ToList();
                if (head.Any(line => line.Contains(marker)))
                {
                    if (adapter.ReadSession(file, profile) is { } session)
                        return session;
                }
                else if (head.Count == HeadLines)
                {
                    ruledOut.Add(file.Path);
                }
            }
            Thread.Sleep(pollInterval ?? TimeSpan.FromSeconds(1));
        }
        while (DateTime.UtcNow < deadline);
        return null;
    }
}
