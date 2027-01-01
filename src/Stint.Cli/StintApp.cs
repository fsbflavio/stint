using Stint.Agents;
using Stint.Core;
using Stint.Launchers;

namespace Stint.Cli;

public class StintApp(TextWriter output, TextWriter error, StintStore? store = null, AgentRegistry? agents = null)
{
    private readonly StintStore _store = store ?? StintStore.CreateDefault();
    private readonly AgentRegistry _agents = agents ?? AgentRegistry.CreateDefault();

    /// <summary>
    /// Tells on stderr, out of any pipe, what could not be read since the last call. Runs after
    /// every command, and before launching an agent, which would take over the console.
    /// </summary>
    public void WarnUnreadable()
    {
        if (_agents.Unreadable.TakeWarning() is { } warning)
            error.WriteLine(warning);
    }

    /// <summary>
    /// Groups with their sessions, most recently active first. Titles, folders and activity are
    /// read from the transcripts, like everywhere else.
    /// </summary>
    public int List(string? groupName)
    {
        var config = _store.Load();
        var groups = groupName is null ? config.Groups : [config.GetGroup(groupName)];
        if (groups.Count == 0)
        {
            output.WriteLine($"No groups yet. 'stint attach <id>' adds a session to one. Config: {_store.ConfigPath}");
            return 0;
        }

        var catalog = new SessionCatalog(_agents, config);
        var natives = catalog.ReadAll(groups.SelectMany(g => g.Sessions).Select(r => r.Key));
        var listed = groups
            .Select(g => (Group: g, Sessions: g.Sessions.Select(r => (Record: r, Native: natives[r.Key]))
                                                        .OrderByDescending(x => x.Native?.LastActivity)
                                                        .ToList()))
            .OrderByDescending(x => x.Sessions.FirstOrDefault().Native?.LastActivity)
            .ThenBy(x => x.Group.Name, StringComparer.OrdinalIgnoreCase);

        var first = true;
        foreach (var (group, sessions) in listed)
        {
            if (!first)
                output.WriteLine();
            first = false;

            var count = sessions.Count == 1 ? "1 session" : $"{sessions.Count} sessions";
            var last = sessions.FirstOrDefault().Native?.LastActivity is { } l ? $", last {Text.Time(l)}" : "";
            output.WriteLine($"{group.Name}  ({count}{last})");
            if (sessions.Count == 0)
                continue;

            var showFrom = sessions.Any(s => s.Native?.HandoffFrom is not null);
            string[] headers = ["id", "agent", "profile", "title", "last activity", "folder"];
            Table.Write(output, showFrom ? [.. headers, "from"] : headers, sessions.Select(s =>
            {
                string[] row = s.Native is { } n
                    ? [catalog.ShortId(n.Id), n.Agent, n.Profile, Text.Truncate(n.Title ?? "(untitled)", 60), Text.Time(n.LastActivity), n.Cwd]
                    : [catalog.ShortId(s.Record.Id), s.Record.Agent, "", $"({catalog.WhyMissing(s.Record.Key)})", "", ""];
                return showFrom ? [.. row, From(catalog, s.Native)] : row;
            }), indent: 2);
        }
        return 0;
    }

    /// <summary>
    /// The agents keep every session; only the group's list and its handoff links go, which
    /// nothing can rebuild, so a group with sessions needs <paramref name="force"/>.
    /// </summary>
    public int Remove(string groupName, bool force)
    {
        var config = _store.Load();
        var group = config.GetGroup(groupName);
        var count = group.Sessions.Count;
        if (count > 0 && !force)
            throw new StintException($"Group '{group.Name}' has {count} session(s). " +
                                     "Pass --force to remove it anyway; the agents keep the sessions.");

        config.Groups.Remove(group);
        _store.Save(config);
        output.WriteLine(count == 0
            ? $"Removed group '{group.Name}'."
            : $"Removed group '{group.Name}' and its {count} session(s); 'stint sessions' still finds them.");
        return 0;
    }

    /// <param name="folder">Instead of the current folder; relative to it.</param>
    public int Sessions(string? folder, bool all)
    {
        if (folder is not null && all)
            throw new StintException("Pass a folder or --all, not both.");
        return ListSessions([], folder, all, null);
    }

    /// <summary>
    /// Narrows what <see cref="Sessions"/> would list: each word must appear in the title,
    /// groups, folder, id or agent, or also in the conversation when <paramref name="scope"/> is
    /// given. Sessions found by their conversation show where.
    /// </summary>
    public int Search(string text, bool all, SearchScope? scope = null) =>
        ListSessions(text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), null, all, scope);

    private int ListSessions(string[] words, string? folder, bool all, SearchScope? scope)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var cwd = all ? null : Path.GetFullPath(folder ?? Environment.CurrentDirectory);

        string?[] Fields(NativeSession s) => [s.Title, GroupNames(catalog, s.Key), s.Cwd, s.Id, s.Agent];
        var sessions = _agents.ScanAll(catalog.Profiles, cwd);
        var found = new List<NativeSession>();
        var notes = new List<string?>();
        if (scope is { } searched)
        {
            foreach (var (session, match) in catalog.Search(sessions, words, Fields, searched))
            {
                found.Add(session);
                notes.Add(match.Best is { } best ? $"{Speaker(best.Role, session)}: {match.Snippet}" : null);
            }
        }
        else
        {
            found.AddRange(sessions.Where(s => TextSearch.Find(words, Fields(s), [], SearchScope.Conversation) is not null));
        }

        if (found.Count == 0)
        {
            var what = words.Length == 0 ? "No sessions found" : $"No sessions match '{string.Join(' ', words)}'";
            string[] wider = [.. cwd is null ? Array.Empty<string>() : ["--all"],
                              .. words.Length == 0 || scope is not null ? Array.Empty<string>() : ["--text"]];
            output.WriteLine($"{what}{(cwd is null ? "" : $" under {cwd}")}." +
                             (wider.Length == 0 ? "" : $" Try {string.Join(" or ", wider)}."));
            return 0;
        }

        var showCwd = cwd is null || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd));
        var showFrom = found.Any(s => s.HandoffFrom is not null);
        string[] headers = ["id", "agent", "profile", "title", "groups", "last activity"];
        Table.Write(output,
            [.. headers, .. showFrom ? ["from"] : Array.Empty<string>(), .. showCwd ? ["folder"] : Array.Empty<string>()],
            found.Select(string[] (s) =>
            {
                string[] row = [catalog.ShortId(s.Id), s.Agent, s.Profile, Text.Truncate(s.Title ?? "(untitled)", 60),
                                GroupNames(catalog, s.Key), Text.Time(s.LastActivity)];
                return [.. row, .. showFrom ? [From(catalog, s)] : Array.Empty<string>(), .. showCwd ? [s.Cwd] : Array.Empty<string>()];
            }), notes: scope is null ? null : notes);
        return 0;
    }

    /// <summary>
    /// Adds each session to <paramref name="groupName"/>, or to the group named after its git
    /// repository, creating the group the first time. One bad id does not stop the others.
    /// </summary>
    public int Attach(IReadOnlyList<string> references, string? groupName)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);

        var failed = 0;
        var changed = false;
        foreach (var reference in references)
        {
            try
            {
                var session = catalog.Resolve(reference).RequireLive(reference).Session;
                var group = config.GetOrAddGroup(groupName ?? StintConfig.DefaultGroupName(session.Cwd));
                var added = group.Attach(new SessionRecord { Agent = session.Agent, Id = session.Id });
                changed |= added;
                var verb = added ? "Attached to" : "Already in";
                output.WriteLine($"{verb} '{group.Name}': {session.Agent} session {catalog.ShortId(session.Id)} '{session.Title}' (profile {session.Profile}).");
            }
            catch (StintException ex)
            {
                failed++;
                output.WriteLine($"stint: {ex.Message}");
            }
        }

        if (changed)
            _store.Save(config);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Removes the session from <paramref name="groupName"/>, or from every group it is in.</summary>
    public int Detach(string reference, string? groupName)
    {
        var config = _store.Load();
        var resolved = new SessionCatalog(_agents, config).Resolve(reference);
        var attachments = resolved.Attachments
            .Where(a => groupName is null || a.Group.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (attachments.Count == 0)
            throw new StintException(groupName is null
                ? $"Session '{reference}' is not in any group."
                : $"Session '{reference}' is not in group '{groupName}'.");

        foreach (var (group, session) in attachments)
            group.Sessions.Remove(session);
        _store.Save(config);
        var title = resolved.Native?.Title ?? attachments[0].Session.Id;
        output.WriteLine($"Detached '{title}' from {Quoted(attachments.Select(a => a.Group.Name))}.");
        return 0;
    }

    /// <param name="idsOnly">Print the ids, one per line, for a script to open them with.
    /// Skipped sessions are reported on stderr so they stay out of the pipe.</param>
    public int Open(string groupName, string? terminal, bool idsOnly)
    {
        var config = _store.Load();
        var group = config.GetGroup(groupName);
        var catalog = new SessionCatalog(_agents, config);
        var natives = catalog.ReadAll(group.Sessions.Select(r => r.Key));
        var sessions = new List<NativeSession>();
        foreach (var record in group.Sessions)
        {
            if (natives[record.Key] is { } session)
                sessions.Add(session);
            else
                error.WriteLine($"Skipped {record.Agent} session {record.Id}: {catalog.WhyMissing(record.Key)}.");
        }

        if (idsOnly)
        {
            foreach (var session in sessions)
                output.WriteLine(session.Id);
            return 0;
        }
        if (sessions.Count == 0)
        {
            output.WriteLine($"Group '{group.Name}' has no sessions to open. Use 'stint sessions' and 'stint attach'.");
            return 0;
        }

        var (name, command) = TerminalCommands.Resolve(config, terminal);
        TerminalCommands.Open(command, sessions);
        output.WriteLine($"Opened {sessions.Count} session(s) of '{group.Name}' with {name}.");
        return 0;
    }

    /// <param name="reference">Null for the newest session under the current folder.</param>
    /// <param name="terminal">Open it in that terminal instead of this console.</param>
    public int Resume(string? reference, string? terminal)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var id = reference ?? NewestHere(catalog).Id;
        var session = catalog.Resolve(id).RequireSingleProfile(id).Session;
        if (reference is null)
            output.WriteLine($"Resuming {catalog.ShortId(session.Id)} ({session.Agent}, profile {session.Profile}): {session.Title ?? "(untitled)"}");
        WarnUnreadable();
        if (terminal is null)
            return ProcessRunner.Run(_agents.Get(session.Agent).Resume(session.Id, session.Cwd),
                                     config.GetProfile(session.Profile).Env);

        TerminalCommands.Open(TerminalCommands.Resolve(config, terminal).Command, [session]);
        return 0;
    }

    /// <summary>
    /// Starts a new session in <paramref name="agentName"/> and/or under
    /// <paramref name="profileName"/>, in the source session's folder, with a first message
    /// pointing at an export of the source conversation. Nothing is recorded: the new session's
    /// first message is what links it to the source (see <see cref="Core.Handoff.SourceIdOf"/>).
    /// </summary>
    /// <param name="reference">Null for the newest session under the current folder.</param>
    public int Handoff(string? reference, string? agentName, string? profileName, bool dryRun)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        reference ??= NewestHere(catalog).Id;
        var (source, transcript) = catalog.Resolve(reference).RequireSingleProfile(reference);
        var target = _agents.Get(agentName ?? source.Agent);
        var profile = config.GetProfile(profileName ?? source.Profile);
        if (target.Name == source.Agent && profile.Name.Equals(source.Profile, StringComparison.OrdinalIgnoreCase))
            throw new StintException("Same agent and profile as the source: pass --to <agent> or --profile <name>, " +
                                     "or use 'stint resume' to go back into the session itself.");

        var export = Path.Combine(_store.Directory, "handoffs", Core.Handoff.ExportFileName(source.Id, DateTime.Now));
        var spec = target.StartNew(source.Cwd, Core.Handoff.FirstMessage(source, export), Path.GetDirectoryName(export));
        if (dryRun)
            return DescribeHandoff(source, transcript, export, spec, profile);

        ProcessRunner.RequireExecutable(spec.FileName);
        WriteExport(export, source, transcript);

        var sourceName = source.Title is { } title ? $"'{title}'" : catalog.ShortId(source.Id);
        output.WriteLine($"Handing off {source.Agent} session {sourceName} to {target.Name} (profile {profile.Name}).");
        output.WriteLine(spec.SessionId is { } id
            ? $"New {target.Name} session {id}; 'stint attach {id[..IdPrefix.MinLength]} --to <group>' keeps it in a group."
            : $"'stint sessions' lists the new {target.Name} session with from {catalog.ShortId(source.Id)}; attach it to keep it in a group.");

        WarnUnreadable();
        return ProcessRunner.Run(spec, profile.Env);
    }

    /// <summary>Writes the export so it can be read, but launches nothing.</summary>
    private int DescribeHandoff(NativeSession source, SessionFile transcript, string export, LaunchSpec spec,
                                 AgentProfile profile)
    {
        WriteExport(export, source, transcript);
        output.WriteLine("Dry run: nothing was launched.");
        output.WriteLine($"  export:   {export}");
        output.WriteLine($"  folder:   {spec.Cwd}");
        output.WriteLine($"  profile:  {profile.Name}{string.Concat(profile.Env.Select(e => $"  {e.Key}={e.Value}"))}");
        output.WriteLine($"  command:  {spec.FileName} {string.Join(' ', spec.Args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}");
        if (ProcessRunner.ResolveExecutable(spec.FileName) is null)
            output.WriteLine($"  warning:  '{spec.FileName}' was not found on PATH.");
        return 0;
    }

    /// <summary>The first row 'stint sessions' would show.</summary>
    private NativeSession NewestHere(SessionCatalog catalog)
    {
        var cwd = Environment.CurrentDirectory;
        return _agents.ScanAll(catalog.Profiles, cwd).FirstOrDefault()
               ?? throw new StintException($"No sessions under {cwd}. Pass an id; 'stint sessions --all' lists every folder.");
    }

    /// <summary>
    /// Where each agent looks for each profile's sessions, read-only. The count is of session
    /// files, before any are read, so it can include a few that listings skip. A profile that
    /// leaves an agent's variable unset and so shares another profile's folder is left out for
    /// that agent; one that sets it to another profile's folder is shown, as that is likely a
    /// mistake.
    /// </summary>
    public int Profiles()
    {
        var profiles = _store.Load().GetProfiles().ToList();
        output.WriteLine(File.Exists(_store.ConfigPath)
            ? $"Config: {_store.ConfigPath}"
            : $"Config: {_store.ConfigPath} (not created yet; create it to add profiles)");
        Table.Write(output, ["profile", "agent", "home", "sessions"],
            _agents.Homes(profiles)
                   .Where(h => h.ScannedAs is null || h.Profile.GetEnv(h.Adapter.HomeVariable) is not null)
                   .OrderBy(h => profiles.IndexOf(h.Profile))
                   .Select(h => new[]
                   {
                       h.Profile.Name, h.Adapter.Name, h.Path,
                       h.ScannedAs is { } first ? $"same folder as {first}"
                       : !Directory.Exists(h.Path) ? "folder missing"
                       : h.Adapter.ListSessionFiles(h.Profile).Count().ToString(),
                   }));

        foreach (var adapter in _agents.All)
        {
            if (PathUtil.FromEnvironment(adapter.HomeVariable) is { } fromShell)
                output.WriteLine($"{adapter.HomeVariable} is set in this shell ({fromShell}); profiles that don't set it use it.");
        }
        return 0;
    }

    private void WriteExport(string path, NativeSession source, SessionFile transcript)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var entries = _agents.Get(source.Agent).ReadTranscript(transcript);
        File.WriteAllText(path, TranscriptMarkdown.Write(source, transcript.Path, entries));
    }

    private static string Speaker(TranscriptRole role, NativeSession session) => role switch
    {
        TranscriptRole.User => "you",
        TranscriptRole.Assistant => session.Agent,
        TranscriptRole.ToolCall => "tool",
        _ => "tool output",
    };

    private static string From(SessionCatalog catalog, NativeSession? session) =>
        session?.HandoffFrom is { } from ? catalog.ShortId(from) : "";

    private static string GroupNames(SessionCatalog catalog, SessionKey key) =>
        string.Join(", ", catalog.Attached(key).Select(a => a.Group.Name));

    private static string Quoted(IEnumerable<string> names) => string.Join(", ", names.Select(n => $"'{n}'"));
}
