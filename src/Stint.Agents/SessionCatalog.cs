using Stint.Core;

namespace Stint.Agents;

/// <summary>A session the agent still has, with the transcript it was read from.</summary>
public record LiveSession(NativeSession Session, SessionFile File)
{
    /// <summary>
    /// When the conversation last moved, for telling copies apart. Not the file's date, which
    /// <see cref="NativeSession.LastActivity"/> uses: copying a folder can renew that, making
    /// the stale copy look like the newest.
    /// </summary>
    public DateTimeOffset LastMessage { get; init; } = Session.LastActivity;
}

/// <summary>A session's entry in one group.</summary>
public record Attachment(Group Group, SessionRecord Session);

/// <param name="Copies">Every readable transcript of the session: more than one when an agent's
/// home was copied for another profile, none when only stint.json still knows the session. Copies
/// in different profiles come newest first by <see cref="LiveSession.LastMessage"/>.</param>
/// <param name="Attachments">Every group the session is in; empty when it is in none.</param>
public record ResolvedSession(IReadOnlyList<LiveSession> Copies, IReadOnlyList<Attachment> Attachments)
{
    public LiveSession? Live => Copies.Count > 0 ? Copies[0] : null;
    public NativeSession? Native => Live?.Session;

    public LiveSession RequireLive(string reference) =>
        Live ?? throw new StintException($"Session '{reference}' is attached but its agent no longer has it.");

    /// <summary>
    /// Like <see cref="RequireLive"/>, for when the profile matters: refuses to pick a copy when
    /// several profiles have one, as the wrong one means the wrong account or conversation.
    /// </summary>
    /// <param name="advice">What the user can do about several copies; ends the first line.</param>
    public LiveSession RequireSingleProfile(string reference, string advice)
    {
        var live = RequireLive(reference);
        var copies = PerProfile();
        return copies.Count == 1
            ? live
            : throw new StintException($"Session '{reference}' exists in {copies.Count} profiles; {advice}:{Describe(copies)}");
    }

    /// <summary>The copy <paramref name="profile"/> has.</summary>
    public LiveSession RequireInProfile(string reference, string profile)
    {
        RequireLive(reference);
        var copies = PerProfile();
        return copies.FirstOrDefault(c => c.Session.Profile.Equals(profile, StringComparison.OrdinalIgnoreCase))
               ?? throw new StintException($"Session '{reference}' is not in profile '{profile}'; it is in:{Describe(copies)}");
    }

    private List<LiveSession> PerProfile() =>
        Copies.DistinctBy(c => c.Session.Profile, StringComparer.OrdinalIgnoreCase).ToList();

    private static string Describe(List<LiveSession> copies)
    {
        var hasNewest = copies.Count > 1 && copies[0].LastMessage > copies[1].LastMessage;
        return string.Concat(copies.Select((c, i) =>
            $"{Environment.NewLine}  {c.Session.Profile}: last message {Text.Time(c.LastMessage)}{(i == 0 && hasNewest ? " (newest)" : "")}, {c.File.Path}"));
    }
}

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
    private readonly Dictionary<SessionKey, List<Attachment>> _attached;
    private readonly Dictionary<string, string> _shortIds;

    public SessionCatalog(AgentRegistry agents, StintConfig config)
    {
        _agents = agents;
        _profiles = config.GetProfiles();
        _files = agents.ListFiles(_profiles);
        _attached = config.AllSessions()
                          .GroupBy(x => x.Session.Key)
                          .ToDictionary(g => g.Key, g => g.Select(x => new Attachment(x.Group, x.Session)).ToList());
        _shortIds = IdPrefix.Shortest(_files.Select(f => f.Id).Concat(_attached.Keys.Select(k => k.Id)));
    }

    public IReadOnlyList<AgentProfile> Profiles => _profiles;

    public string ShortId(string id) => _shortIds.GetValueOrDefault(id, id);

    /// <summary>Reads the session's transcript, or null when the agent no longer has it.</summary>
    public NativeSession? Read(SessionKey key) =>
        _files.Where(f => f.Key == key).Select(f => _agents.Read(f, _profiles)).FirstOrDefault(s => s is not null);

    public IReadOnlyList<Attachment> Attached(SessionKey key) =>
        _attached.TryGetValue(key, out var hits) ? hits : [];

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

        var copies = files.Select(f => _agents.Read(f, _profiles) is { } session ? new LiveSession(session, f) : null)
                          .OfType<LiveSession>()
                          .ToList();
        if (copies.DistinctBy(c => c.Session.Profile).Count() > 1)
            copies = copies.Select(c => c with { LastMessage = LastMessage(c) })
                           .OrderByDescending(c => c.LastMessage)
                           .ToList();
        var attachments = keys.Count == 1 ? Attached(keys[0]) : [];
        if (copies.Count == 0 && attachments.Count == 0)
            throw new StintException($"No session id starts with '{prefix}'.");

        return new ResolvedSession(copies, attachments);
    }

    private DateTimeOffset LastMessage(LiveSession copy) =>
        _agents.Get(copy.File.Agent).ReadTranscript(copy.File).Max(e => e.Time) ?? copy.Session.LastActivity;
}
