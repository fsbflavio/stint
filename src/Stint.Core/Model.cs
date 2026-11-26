using System.Text.Json.Serialization;

namespace Stint.Core;

public class StintConfig
{
    private Dictionary<string, ProfileConfig> _profiles = new(StringComparer.OrdinalIgnoreCase)
    {
        [AgentProfile.DefaultName] = new(),
    };

    /// <summary>The JSON reader hands over its own case-sensitive dictionary; the setter keeps the comparer.</summary>
    public Dictionary<string, ProfileConfig> Profiles
    {
        get => _profiles;
        set => _profiles = new(value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Windows Terminal channel tabs open in: "stable" or "preview".</summary>
    public string Terminal { get; set; } = "stable";

    public List<Project> Projects { get; set; } = [];

    /// <summary>
    /// Sessions may reference "default", so the profile is always written to the file,
    /// placed first when it has to be added; profiles that are already there keep their order.
    /// </summary>
    public void EnsureDefaultProfile()
    {
        if (!Profiles.ContainsKey(AgentProfile.DefaultName))
            Profiles = new[] { KeyValuePair.Create(AgentProfile.DefaultName, new ProfileConfig()) }
                       .Concat(Profiles)
                       .ToDictionary();
    }

    public IReadOnlyList<AgentProfile> GetProfiles() =>
        Profiles.Select(p => new AgentProfile(p.Key, p.Value.Env)).ToList();

    public AgentProfile GetProfile(string? name)
    {
        name = string.IsNullOrEmpty(name) ? AgentProfile.DefaultName : name;
        if (!Profiles.TryGetValue(name, out var profile))
            throw new StintException($"Profile '{name}' is not defined in stint.json.");
        // Report the name as written in stint.json, whatever casing was asked for.
        return new AgentProfile(Profiles.Keys.First(k => Profiles.Comparer.Equals(k, name)), profile.Env);
    }

    public Project? FindProject(string name) =>
        Projects.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public Project GetProject(string name) =>
        FindProject(name) ?? throw new StintException($"Project '{name}' not found.");

    public Project? FindProjectAt(string path) =>
        Projects.FirstOrDefault(p => PathUtil.AreSame(p.Path, path));

    /// <summary>
    /// The project owning <paramref name="dir"/>: the deepest project path containing it, or,
    /// for a linked git worktree outside the project folder, the project of its main repository.
    /// </summary>
    public Project? FindProjectContaining(string dir)
    {
        var direct = Projects.Where(p => PathUtil.IsSameOrUnder(dir, p.Path))
                             .MaxBy(p => PathUtil.Normalize(p.Path).Length);
        if (direct is not null)
            return direct;

        var main = GitWorktree.FindMainRepository(dir);
        return main is null ? null : FindProjectAt(main);
    }

    public IEnumerable<(Project Project, SessionRecord Session)> AllSessions() =>
        Projects.SelectMany(p => p.Sessions.Select(s => (p, s)));
}

public class ProfileConfig
{
    private Dictionary<string, string> _env = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Env
    {
        get => _env;
        set => _env = new(value, StringComparer.OrdinalIgnoreCase);
    }
}

public class Project
{
    public required string Name { get; set; }
    public required string Path { get; set; }
    public string? DefaultProfile { get; set; }
    public List<SessionRecord> Sessions { get; set; } = [];

    /// <returns>false when the session was already attached.</returns>
    public bool Attach(SessionRecord session)
    {
        if (Sessions.Any(s => s.Key == session.Key))
            return false;
        Sessions.Add(session);
        return true;
    }
}

/// <summary>
/// Membership only: profile, folder and title are read from the agent's transcript when
/// needed, so they can never go stale. The profile is the one whose agent folder holds it.
/// </summary>
public class SessionRecord
{
    public required string Agent { get; set; }
    public required string Id { get; set; }
    public string? HandoffFrom { get; set; }

    [JsonIgnore]
    public SessionKey Key => new(Agent, Id);
}

public class StintException(string message) : Exception(message);
