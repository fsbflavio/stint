using Stint.Core;

namespace Stint.Agents;

/// <param name="File">The transcript, when the agent still has it.</param>
public record ResolvedSession(NativeSession? Native, SessionFile? File, Project? Project, SessionRecord? Stored);

/// <summary>
/// Every session id stint knows: those on disk (from file names, without reading transcripts)
/// and those attached in stint.json. Displayed ids and id lookups use this one set, so any id
/// a listing shows resolves to exactly that session.
/// </summary>
public class SessionCatalog
{
    private readonly AgentRegistry _agents;
    private readonly IReadOnlyList<AgentProfile> _profiles;
    private readonly IReadOnlyList<SessionFile> _files;
    private readonly Dictionary<SessionKey, (Project Project, SessionRecord Session)> _attached;
    private readonly Dictionary<string, string> _shortIds;

    public SessionCatalog(AgentRegistry agents, StintConfig config)
    {
        _agents = agents;
        _profiles = config.GetProfiles();
        _files = agents.ListFiles(_profiles);
        _attached = config.AllSessions()
                          .DistinctBy(x => x.Session.Key)
                          .ToDictionary(x => x.Session.Key);
        _shortIds = IdPrefix.Shortest(_files.Select(f => f.Id).Concat(_attached.Keys.Select(k => k.Id)));
    }

    public IReadOnlyList<AgentProfile> Profiles => _profiles;

    public string ShortId(string id) => _shortIds.GetValueOrDefault(id, id);

    /// <summary>Reads the session's transcript, or null when the agent no longer has it.</summary>
    public NativeSession? Read(SessionKey key) =>
        _files.Where(f => f.Key == key).Select(f => _agents.Read(f, _profiles)).FirstOrDefault(s => s is not null);

    public (Project Project, SessionRecord Session)? Attached(SessionKey key) =>
        _attached.TryGetValue(key, out var hit) ? hit : null;

    /// <summary>
    /// The one session whose id starts with <paramref name="prefix"/>. A prefix that is unique
    /// among attached sessions alone is not enough: resuming the wrong session is worse than
    /// asking for a longer prefix. Only the matching transcript is read.
    /// </summary>
    public ResolvedSession Resolve(string prefix)
    {
        bool Matches(string id) => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        var files = _files.Where(f => Matches(f.Id)).ToList();
        var keys = files.Select(f => f.Key)
                        .Concat(_attached.Keys.Where(k => Matches(k.Id)))
                        .Distinct()
                        .ToList();
        if (keys.Count > 1)
            throw new StintException($"'{prefix}' matches {keys.Count} sessions; use a longer prefix.");

        var (native, file) = files.Select(f => (Session: _agents.Read(f, _profiles), File: f))
                                  .FirstOrDefault(x => x.Session is not null);
        var stored = keys.Count == 1 ? Attached(keys[0]) : null;
        if (native is null && stored is null)
            throw new StintException($"No session id starts with '{prefix}'.");

        return new ResolvedSession(native, native is null ? null : file, stored?.Project, stored?.Session);
    }
}
