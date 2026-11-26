using Stint.Core;

namespace Stint.Agents;

public class AgentRegistry(IEnumerable<IAgentAdapter> adapters)
{
    public IReadOnlyList<IAgentAdapter> All { get; } = adapters.ToList();

    public static AgentRegistry CreateDefault() => new([new ClaudeAdapter(), new CodexAdapter()]);

    public IAgentAdapter Get(string name) =>
        All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new StintException($"Unknown agent '{name}'. Known: {string.Join(", ", All.Select(a => a.Name))}.");

    /// <summary>Reads every session under <paramref name="cwd"/> (all of them when null), newest first.</summary>
    public IReadOnlyList<NativeSession> ScanAll(IEnumerable<AgentProfile> profiles, string? cwd) =>
        DistinctHomes(profiles).SelectMany(x => x.Adapter.ListSessions(cwd, x.Profile))
                               .OrderByDescending(s => s.LastActivity)
                               .ToList();

    public IReadOnlyList<SessionFile> ListFiles(IEnumerable<AgentProfile> profiles) =>
        DistinctHomes(profiles).SelectMany(x => x.Adapter.ListSessionFiles(x.Profile)).ToList();

    public NativeSession? Read(SessionFile file, IEnumerable<AgentProfile> profiles) =>
        Get(file.Agent).ReadSession(file, profiles.First(p => p.Name == file.Profile));

    /// <summary>
    /// Profiles that point at the same agent home (e.g. two profiles that leave
    /// CLAUDE_CONFIG_DIR unset) are visited once, under the first profile name, so a session
    /// is never listed twice.
    /// </summary>
    private IEnumerable<(IAgentAdapter Adapter, AgentProfile Profile)> DistinctHomes(IEnumerable<AgentProfile> profiles)
    {
        var profileList = profiles.ToList();
        foreach (var adapter in All)
        {
            var seenHomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profileList)
            {
                if (seenHomes.Add(PathUtil.Normalize(adapter.GetHomeDirectory(profile))))
                    yield return (adapter, profile);
            }
        }
    }
}
