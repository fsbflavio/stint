using Stint.Core;

namespace Stint.Agents;

public class AgentRegistry(IEnumerable<IAgentAdapter> adapters, UnreadablePaths? unreadable = null)
{
    public IReadOnlyList<IAgentAdapter> All { get; } = adapters.ToList();

    /// <summary>What the adapters could not read so far.</summary>
    public UnreadablePaths Unreadable { get; } = unreadable ?? new();

    public static AgentRegistry CreateDefault()
    {
        var unreadable = new UnreadablePaths();
        return new([new ClaudeAdapter(unreadable: unreadable), new CodexAdapter(unreadable: unreadable),
                    new CopilotAdapter(unreadable: unreadable)], unreadable);
    }

    public IAgentAdapter Get(string name) =>
        All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new StintException($"Unknown agent '{name}'. Known: {string.Join(", ", All.Select(a => a.Name))}.");

    /// <summary>Reads every session under <paramref name="cwd"/> (all of them when null), newest first.</summary>
    public IReadOnlyList<NativeSession> ScanAll(IEnumerable<AgentProfile> profiles, string? cwd) =>
        ParallelRead.Map(DistinctHomes(profiles).ToList(), x => x.Adapter.ListSessions(cwd, x.Profile).ToList())
                    .SelectMany(sessions => sessions)
                    .OrderByDescending(s => s.LastActivity)
                    .ToList();

    public IReadOnlyList<SessionFile> ListFiles(IEnumerable<AgentProfile> profiles) =>
        DistinctHomes(profiles).SelectMany(x => x.Adapter.ListSessionFiles(x.Profile)).ToList();

    public NativeSession? Read(SessionFile file, IEnumerable<AgentProfile> profiles) =>
        Get(file.Agent).ReadSession(file, profiles.First(p => p.Name == file.Profile));

    /// <summary>
    /// Where each agent looks for each profile's sessions. Profiles that point at the same
    /// agent home (e.g. two profiles that leave CLAUDE_CONFIG_DIR unset) are scanned once, under
    /// the first profile name, so a session is never listed twice; the others name it in
    /// <see cref="ProfileHome.ScannedAs"/>.
    /// </summary>
    public IEnumerable<ProfileHome> Homes(IEnumerable<AgentProfile> profiles)
    {
        var profileList = profiles.ToList();
        foreach (var adapter in All)
        {
            var firstByHome = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profileList)
            {
                var home = adapter.GetHomeDirectory(profile);
                var normalized = PathUtil.Normalize(home);
                yield return new ProfileHome(adapter, profile, home,
                                             firstByHome.TryAdd(normalized, profile.Name) ? null : firstByHome[normalized]);
            }
        }
    }

    private IEnumerable<(IAgentAdapter Adapter, AgentProfile Profile)> DistinctHomes(IEnumerable<AgentProfile> profiles) =>
        Homes(profiles).Where(h => h.ScannedAs is null).Select(h => (h.Adapter, h.Profile));
}

/// <param name="ScannedAs">The earlier profile with the same home, whose name its sessions are
/// listed under; null when this profile's home is scanned under its own name.</param>
public record ProfileHome(IAgentAdapter Adapter, AgentProfile Profile, string Path, string? ScannedAs);
