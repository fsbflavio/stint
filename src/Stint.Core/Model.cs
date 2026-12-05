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

    /// <summary>The <see cref="Terminals"/> entry, or built-in one, that 'open' uses without --with.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Terminal { get; set; }

    private Dictionary<string, string> _terminals = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Command lines that open one session in a terminal tab; they add to and override the built-in ones.</summary>
    public Dictionary<string, string> Terminals
    {
        get => _terminals;
        set => _terminals = new(value, StringComparer.OrdinalIgnoreCase);
    }

    public List<Group> Groups { get; set; } = [];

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

    public Group? FindGroup(string name) =>
        Groups.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));

    public Group GetGroup(string name) =>
        FindGroup(name) ?? throw new StintException($"Group '{name}' not found.");

    public Group GetOrAddGroup(string name)
    {
        if (FindGroup(name) is { } group)
            return group;
        group = new Group { Name = name };
        Groups.Add(group);
        return group;
    }

    public IEnumerable<(Group Group, SessionRecord Session)> AllSessions() =>
        Groups.SelectMany(g => g.Sessions.Select(s => (g, s)));

    /// <summary>
    /// The group a session goes to when none is named: its git repository's folder name, so a
    /// linked worktree (<c>myapp-wt1</c>) lands with its main repo (<c>myapp</c>).
    /// </summary>
    public static string DefaultGroupName(string folder) =>
        Path.GetFileName(PathUtil.Normalize(GitWorktree.FindMainRepository(folder) ?? folder)) is { Length: > 0 } name
            ? name
            : throw new StintException($"{folder} has no folder name to use as a group; pass --to <group>.");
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

/// <summary>
/// A named set of sessions to reopen together: a repo's work in progress, or a list such as
/// "dont-forget". Nothing ties a group to a folder; each session keeps its own.
/// </summary>
public class Group
{
    public required string Name { get; set; }
    public List<SessionRecord> Sessions { get; set; } = [];

    /// <returns>false when the session was already in the group.</returns>
    public bool Attach(SessionRecord session)
    {
        if (Sessions.Any(s => s.Key == session.Key))
            return false;
        Sessions.Add(session);
        return true;
    }
}

/// <summary>
/// Membership only: profile, folder, title and where the session was handed off from are read
/// from the agent's transcript when needed, so they can never go stale. The profile is the one
/// whose agent folder holds it.
/// </summary>
public class SessionRecord
{
    public required string Agent { get; set; }
    public required string Id { get; set; }

    [JsonIgnore]
    public SessionKey Key => new(Agent, Id);
}

public class StintException(string message) : Exception(message);
