namespace Stint.Core;

public class StintConfig
{
    public Dictionary<string, ProfileConfig> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [AgentProfile.DefaultName] = new(),
    };

    public List<Project> Projects { get; set; } = [];

    /// <summary>
    /// Sessions may reference "default", so the profile is always written to the file,
    /// placed first when it has to be added; profiles that are already there keep their order.
    /// </summary>
    public void EnsureDefaultProfile()
    {
        var profiles = new Dictionary<string, ProfileConfig>(StringComparer.OrdinalIgnoreCase);
        if (!Profiles.Keys.Any(k => k.Equals(AgentProfile.DefaultName, StringComparison.OrdinalIgnoreCase)))
            profiles[AgentProfile.DefaultName] = new ProfileConfig();
        foreach (var (name, profile) in Profiles)
            profiles.TryAdd(name, profile);
        Profiles = profiles;
    }

    public IReadOnlyList<AgentProfile> GetProfiles() =>
        Profiles.Select(p => new AgentProfile(p.Key, p.Value.Env)).ToList();

    public AgentProfile GetProfile(string? name)
    {
        name = string.IsNullOrEmpty(name) ? AgentProfile.DefaultName : name;
        var key = Profiles.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new StintException($"Profile '{name}' is not defined in stint.json.");
        return new AgentProfile(key, Profiles[key].Env);
    }

    public Project? FindProject(string name) =>
        Projects.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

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
        return main is null ? null : Projects.FirstOrDefault(p => PathUtil.AreSame(p.Path, main));
    }

    public IEnumerable<(Project Project, SessionRecord Session)> AllSessions() =>
        Projects.SelectMany(p => p.Sessions.Select(s => (p, s)));
}

public class ProfileConfig
{
    public Dictionary<string, string> Env { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class Project
{
    public required string Name { get; set; }
    public required string Path { get; set; }
    public string? DefaultProfile { get; set; }
    public List<SessionRecord> Sessions { get; set; } = [];
}

public class SessionRecord
{
    public required string Agent { get; set; }
    public required string Id { get; set; }
    public required string Profile { get; set; }
    public string? Title { get; set; }
    public required string Cwd { get; set; }
    public bool Open { get; set; }
    public string? HandoffFrom { get; set; }
}

public class StintException(string message) : Exception(message);
