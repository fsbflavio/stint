using Stint.Core;

namespace Stint.Agents;

public class AgentRegistry(IEnumerable<IAgentAdapter> adapters)
{
    public IReadOnlyList<IAgentAdapter> All { get; } = adapters.ToList();

    public static AgentRegistry CreateDefault() => new([new ClaudeAdapter(), new CodexAdapter()]);

    public IAgentAdapter Get(string name) =>
        All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new StintException($"Unknown agent '{name}'. Known: {string.Join(", ", All.Select(a => a.Name))}.");

    /// <summary>
    /// Scans every profile of every agent. Profiles that point at the same agent home
    /// (e.g. two profiles that leave CLAUDE_CONFIG_DIR unset) are scanned once, under the
    /// first profile name, so a session is never listed twice.
    /// </summary>
    public IReadOnlyList<NativeSession> ScanAll(IEnumerable<AgentProfile> profiles, string? cwd)
    {
        var profileList = profiles.ToList();
        var sessions = new List<NativeSession>();
        foreach (var adapter in All)
        {
            var seenHomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profileList)
            {
                if (seenHomes.Add(PathUtil.Normalize(adapter.GetHomeDirectory(profile))))
                    sessions.AddRange(adapter.ListSessions(cwd, profile));
            }
        }
        return sessions.OrderByDescending(s => s.LastActivity).ToList();
    }
}
