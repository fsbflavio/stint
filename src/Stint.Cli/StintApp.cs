using Stint.Agents;
using Stint.Core;
using Stint.Launchers;

namespace Stint.Cli;

public class StintApp(TextWriter output)
{
    private static readonly TimeSpan NewSessionTimeout = TimeSpan.FromSeconds(90);

    private readonly StintStore _store = StintStore.CreateDefault();
    private readonly AgentRegistry _agents = AgentRegistry.CreateDefault();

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
        var listed = groups
            .Select(g => (Group: g, Sessions: g.Sessions.Select(r => (Record: r, Native: catalog.Read(r.Key)))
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

            var showFrom = sessions.Any(s => s.Record.HandoffFrom is not null);
            string[] headers = ["id", "agent", "profile", "title", "last activity", "folder"];
            Table.Write(output, showFrom ? [.. headers, "from"] : headers, sessions.Select(s =>
            {
                string[] row = s.Native is { } n
                    ? [catalog.ShortId(n.Id), n.Agent, n.Profile, Text.Truncate(n.Title ?? "(untitled)", 60), Text.Time(n.LastActivity), n.Cwd]
                    : [catalog.ShortId(s.Record.Id), s.Record.Agent, "", "(the agent no longer has it)", "", ""];
                return showFrom ? [.. row, s.Record.HandoffFrom is { } from ? catalog.ShortId(from) : ""] : row;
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

    public int Sessions(bool all) => ListSessions([], all);

    /// <summary>
    /// Narrows what <see cref="Sessions"/> would list: each word must appear in the title,
    /// groups, folder, id or agent.
    /// </summary>
    public int Search(string text, bool all) =>
        ListSessions(text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), all);

    private int ListSessions(string[] words, bool all)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var cwd = all ? null : Environment.CurrentDirectory;

        var found = _agents.ScanAll(catalog.Profiles, cwd)
            .Where(s =>
            {
                string?[] fields = [s.Title, GroupNames(catalog, s.Key), s.Cwd, s.Id, s.Agent];
                return words.All(w => fields.Any(f => f?.Contains(w, StringComparison.OrdinalIgnoreCase) == true));
            })
            .ToList();

        if (found.Count == 0)
        {
            var what = words.Length == 0 ? "No sessions found" : $"No sessions match '{string.Join(' ', words)}'";
            output.WriteLine(cwd is null ? $"{what}." : $"{what} under {cwd}. Try --all.");
            return 0;
        }

        var showCwd = cwd is null || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd));
        string[] headers = ["id", "agent", "profile", "title", "groups", "last activity"];
        Table.Write(output,
            showCwd ? [.. headers, "folder"] : headers,
            found.Select(s =>
            {
                string[] row = [catalog.ShortId(s.Id), s.Agent, s.Profile, Text.Truncate(s.Title ?? "(untitled)", 60),
                                GroupNames(catalog, s.Key), Text.Time(s.LastActivity)];
                return showCwd ? [.. row, s.Cwd] : row;
            }));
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
        foreach (var reference in references)
        {
            try
            {
                var session = catalog.Resolve(reference).RequireLive(reference).Session;
                var group = config.GetOrAddGroup(groupName ?? StintConfig.DefaultGroupName(session.Cwd));
                var verb = group.Attach(new SessionRecord { Agent = session.Agent, Id = session.Id }) ? "Attached to" : "Already in";
                output.WriteLine($"{verb} '{group.Name}': {session.Agent} session {catalog.ShortId(session.Id)} '{session.Title}' (profile {session.Profile}).");
            }
            catch (StintException ex)
            {
                failed++;
                output.WriteLine($"stint: {ex.Message}");
            }
        }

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

    public int Open(string groupName)
    {
        var config = _store.Load();
        var group = config.GetGroup(groupName);
        var catalog = new SessionCatalog(_agents, config);
        var tabs = new List<TerminalTab>();
        foreach (var record in group.Sessions)
        {
            if (catalog.Read(record.Key) is { } session)
                tabs.Add(ResumeTab(config, session));
            else
                output.WriteLine($"Skipped {record.Agent} session {record.Id}: the agent no longer has it.");
        }
        if (tabs.Count == 0)
        {
            output.WriteLine($"Group '{group.Name}' has no sessions to open. Use 'stint sessions' and 'stint attach'.");
            return 0;
        }

        CreateLauncher(config, TerminalWindow.New).Open(tabs);
        output.WriteLine($"Opened {tabs.Count} tab(s) for '{group.Name}'.");
        return 0;
    }

    public int Resume(string reference, bool newTab)
    {
        var config = _store.Load();
        var session = new SessionCatalog(_agents, config).Resolve(reference).RequireLive(reference).Session;
        return Launch(config, ResumeTab(config, session), newTab);
    }

    /// <summary>
    /// Starts a new session in <paramref name="agentName"/> and/or under
    /// <paramref name="profileName"/>, in the source session's folder, with a first message
    /// pointing at an export of the source conversation. The new session joins the source's
    /// groups (or <paramref name="groupName"/>) with <c>handoffFrom</c> set.
    /// </summary>
    public int Continue(string reference, string? agentName, string? profileName, string? groupName,
                        bool newTab, bool dryRun)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var resolved = catalog.Resolve(reference);
        var (source, transcript) = resolved.RequireLive(reference);
        var target = _agents.Get(agentName ?? source.Agent);
        var profile = config.GetProfile(profileName ?? source.Profile);
        if (target.Name == source.Agent && profile.Name.Equals(source.Profile, StringComparison.OrdinalIgnoreCase))
            throw new StintException("Same agent and profile as the source: pass --in <agent> or --profile <name>, " +
                                     "or use 'stint resume' to go back into the session itself.");

        string[] groups = groupName is not null ? [groupName]
            : resolved.Attachments.Count > 0 ? [.. resolved.Attachments.Select(a => a.Group.Name)]
            : [StintConfig.DefaultGroupName(source.Cwd)];

        // Timestamped, so an earlier continue's export, which its session still points at, is never overwritten.
        var export = Path.Combine(_store.Directory, "handoffs", $"{source.Id}-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        var spec = target.StartNew(source.Cwd, Core.Handoff.FirstMessage(source, export), Path.GetDirectoryName(export));
        if (dryRun)
            return DescribeContinue(source, transcript, export, spec, profile, groups);

        // Checked before anything is written: a preset id is recorded before the agent starts.
        ProcessRunner.RequireExecutable(spec.FileName);
        WriteExport(export, source, transcript);

        var sourceName = source.Title is { } title ? $"'{title}'" : catalog.ShortId(source.Id);
        output.WriteLine($"Continuing {source.Agent} session {sourceName} in {target.Name} (profile {profile.Name}).");
        var tab = new TerminalTab(spec, profile.Env, $"{target.Name} ← {source.Title ?? source.Agent}");

        if (spec.SessionId is { } presetId)
        {
            Record(groups, target.Name, presetId, source.Id);
            output.WriteLine($"Attached {target.Name} session {presetId} to {Quoted(groups)}.");
            return Launch(config, tab, newTab);
        }

        var baseline = NewSessionWatcher.Snapshot(target, profile);
        var watch = Task.Run(() =>
        {
            var started = NewSessionWatcher.WaitFor(target, profile, baseline, source.Id, NewSessionTimeout);
            if (started is not null)
                Record(groups, started.Agent, started.Id, source.Id);
            return started;
        });
        // In this console the agent owns the screen, so the outcome is reported once it exits.
        var exitCode = Launch(config, tab, newTab);
        if (newTab)
            output.WriteLine($"Waiting for {target.Name} to create its session...");
        var created = watch.GetAwaiter().GetResult();

        output.WriteLine(created is not null
            ? $"Attached {created.Agent} session {created.Id} to {Quoted(groups)}."
            : $"Could not find the new {target.Name} session within {NewSessionTimeout.TotalSeconds:0}s. " +
              "Attach it with 'stint attach <id>' once 'stint sessions' shows it.");
        return created is null && exitCode == 0 ? 1 : exitCode;
    }

    /// <summary>Writes the export so it can be read, but launches and records nothing.</summary>
    private int DescribeContinue(NativeSession source, SessionFile transcript, string export, LaunchSpec spec,
                                 AgentProfile profile, IReadOnlyList<string> groups)
    {
        WriteExport(export, source, transcript);
        output.WriteLine("Dry run: nothing was launched or recorded.");
        output.WriteLine($"  export:   {export}");
        output.WriteLine($"  folder:   {spec.Cwd}");
        output.WriteLine($"  profile:  {profile.Name}{string.Concat(profile.Env.Select(e => $"  {e.Key}={e.Value}"))}");
        output.WriteLine($"  groups:   {string.Join(", ", groups)}");
        output.WriteLine($"  command:  {spec.FileName} {string.Join(' ', spec.Args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}");
        if (ProcessRunner.ResolveExecutable(spec.FileName) is null)
            output.WriteLine($"  warning:  '{spec.FileName}' was not found on PATH.");
        return 0;
    }

    private void WriteExport(string path, NativeSession source, SessionFile transcript)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var entries = _agents.Get(source.Agent).ReadTranscript(transcript);
        File.WriteAllText(path, TranscriptMarkdown.Write(source, transcript.Path, entries));
    }

    private void Record(IReadOnlyList<string> groups, string agent, string id, string handoffFrom) =>
        _store.Update(config =>
        {
            foreach (var name in groups)
                config.GetOrAddGroup(name).Attach(new SessionRecord { Agent = agent, Id = id, HandoffFrom = handoffFrom });
        });

    private static string GroupNames(SessionCatalog catalog, SessionKey key) =>
        string.Join(", ", catalog.Attached(key).Select(a => a.Group.Name));

    private static string Quoted(IEnumerable<string> names) => string.Join(", ", names.Select(n => $"'{n}'"));

    private TerminalTab ResumeTab(StintConfig config, NativeSession session) =>
        new(_agents.Get(session.Agent).Resume(session.Id, session.Cwd),
            config.GetProfile(session.Profile).Env,
            session.Title ?? $"{session.Agent} {session.Id}");

    /// <summary>A new tab in the most recent Terminal window, or this console until the agent exits.</summary>
    private static int Launch(StintConfig config, TerminalTab tab, bool newTab)
    {
        if (!newTab)
            return ProcessRunner.Run(tab.Spec, tab.Env);
        CreateLauncher(config, TerminalWindow.MostRecent).Open([tab]);
        return 0;
    }

    private static WindowsTerminalLauncher CreateLauncher(StintConfig config, TerminalWindow window)
    {
        if (!OperatingSystem.IsWindows())
            throw new StintException("Only the Windows Terminal launcher exists so far.");
        return new WindowsTerminalLauncher(WindowsTerminalLauncher.FindTerminal(config.Terminal),
                                           WindowsTerminalLauncher.FindPowerShell(), window);
    }
}
