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

    /// <summary>Why there are no <see cref="Copies"/>; see <see cref="SessionCatalog.WhyMissing"/>.</summary>
    public string? WhyMissing { get; init; }

    public LiveSession RequireLive(string reference) =>
        Live ?? throw new StintException($"Session '{reference}' is attached but {WhyMissing}.");

    /// <summary>
    /// Like <see cref="RequireLive"/>, for when the profile matters: refuses to pick a copy when
    /// several profiles have one, as the wrong one means the wrong account or conversation.
    /// </summary>
    public LiveSession RequireSingleProfile(string reference)
    {
        var live = RequireLive(reference);
        var copies = Copies.DistinctBy(c => c.Session.Profile, StringComparer.OrdinalIgnoreCase).ToList();
        if (copies.Count == 1)
            return live;

        var hasNewest = copies[0].LastMessage > copies[1].LastMessage;
        var lines = copies.Select((c, i) =>
            $"{Environment.NewLine}  {c.Session.Profile}: last message {Text.Time(c.LastMessage)}{(i == 0 && hasNewest ? " (newest)" : "")}, {c.File.Path}");
        throw new StintException($"Session '{reference}' exists in {copies.Count} profiles; " +
                                 $"keep only the copy you want, then try again:{string.Concat(lines)}");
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

    /// <summary><see cref="Read"/> for many sessions at once.</summary>
    public IReadOnlyDictionary<SessionKey, NativeSession?> ReadAll(IEnumerable<SessionKey> keys)
    {
        var distinct = keys.Distinct().ToList();
        return distinct.Zip(ParallelRead.Map(distinct, Read)).ToDictionary(x => x.First, x => x.Second);
    }

    /// <summary>
    /// The sessions that have every word in their fields or conversation, in the same order.
    /// </summary>
    /// <param name="fields">What else of a session the words may be in, such as its title.</param>
    public IReadOnlyList<(NativeSession Session, TextMatch Match)> Search(
        IReadOnlyList<NativeSession> sessions, IReadOnlyList<string> words,
        Func<NativeSession, IEnumerable<string?>> fields, SearchScope scope)
    {
        var files = _files.ToLookup(f => (f.Key, f.Profile));
        var matches = ParallelRead.Map(sessions, s => TextSearch.Find(
            words, fields(s), files[(s.Key, s.Profile)].SelectMany(f => _agents.Get(f.Agent).ReadTranscript(f)), scope));
        return sessions.Zip(matches).Where(x => x.Second is not null).Select(x => (x.First, x.Second!)).ToList();
    }

    /// <summary>
    /// Why <see cref="Read"/> found nothing. A session with no file may be in a folder that could
    /// not be listed, so its agent is only said to have dropped it when all of them were.
    /// </summary>
    public string WhyMissing(SessionKey key)
    {
        var files = _files.Where(f => f.Key == key).ToList();
        var unreadable = files.Count > 0
            ? files.Any(f => _agents.Unreadable.Files.Contains(f.Path))
            : _agents.Homes(_profiles)
                     .Where(h => new SessionKey(h.Adapter.Name, key.Id) == key)
                     .Any(h => _agents.Unreadable.Folders.Any(folder => PathUtil.IsSameOrUnder(folder, h.Path)));
        return unreadable ? "it could not be read" : "the agent no longer has it";
    }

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

        return new ResolvedSession(copies, attachments) { WhyMissing = copies.Count == 0 ? WhyMissing(keys[0]) : null };
    }

    private DateTimeOffset LastMessage(LiveSession copy) =>
        _agents.Get(copy.File.Agent).ReadTranscript(copy.File).Max(e => e.Time) ?? copy.Session.LastActivity;
}
