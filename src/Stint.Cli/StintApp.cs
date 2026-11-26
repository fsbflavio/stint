using Stint.Agents;
using Stint.Core;
using Stint.Launchers;

namespace Stint.Cli;

public class StintApp(TextWriter output)
{
    private readonly StintStore _store = StintStore.CreateDefault();
    private readonly AgentRegistry _agents = AgentRegistry.CreateDefault();

    /// <summary>
    /// Projects with their attached sessions, most recently active first. Titles, folders and
    /// activity are read from the transcripts, like everywhere else.
    /// </summary>
    public int List(string? projectName)
    {
        var config = _store.Load();
        var projects = projectName is null
            ? config.Projects
            : [config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.")];
        if (projects.Count == 0)
        {
            output.WriteLine($"No projects yet. Run 'stint add' inside a project folder. Config: {_store.ConfigPath}");
            return 0;
        }

        var catalog = new SessionCatalog(_agents, config);
        var listed = projects
            .Select(p => (Project: p, Sessions: p.Sessions.Select(r => (Record: r, Native: catalog.Read(r.Key)))
                                                          .OrderByDescending(x => x.Native?.LastActivity)
                                                          .ToList()))
            .Select(x => (x.Project, x.Sessions, Last: x.Sessions.Max(s => s.Native?.LastActivity)))
            .OrderByDescending(x => x.Last)
            .ThenBy(x => x.Project.Name, StringComparer.OrdinalIgnoreCase);

        var first = true;
        foreach (var (project, sessions, last) in listed)
        {
            if (!first)
                output.WriteLine();
            first = false;

            var count = sessions.Count == 1 ? "1 session" : $"{sessions.Count} sessions";
            output.WriteLine($"{project.Name}  {project.Path}  ({count}{(last is { } l ? $", last {FormatTime(l)}" : "")})");
            if (sessions.Count == 0)
                continue;

            var showFrom = sessions.Any(s => s.Record.HandoffFrom is not null);
            string[] headers = ["id", "agent", "profile", "title", "last activity"];
            Table.Write(output, showFrom ? [.. headers, "from"] : headers, sessions.Select(s =>
            {
                string[] row = s.Native is { } n
                    ? [catalog.ShortId(n.Id), n.Agent, n.Profile, Text.Truncate(n.Title ?? "(untitled)", 60), FormatTime(n.LastActivity)]
                    : [catalog.ShortId(s.Record.Id), s.Record.Agent, "", "(the agent no longer has it)", ""];
                return showFrom ? [.. row, s.Record.HandoffFrom is { } from ? catalog.ShortId(from) : ""] : row;
            }), indent: 2);
        }
        return 0;
    }

    private static string FormatTime(DateTimeOffset time) => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public int Add(string? name, string? path, string? profile)
    {
        var config = _store.Load();
        if (profile is not null)
            config.GetProfile(profile);

        var cwd = Environment.CurrentDirectory;
        var folder = PathUtil.Normalize(path ?? GitWorktree.FindMainRepository(cwd) ?? cwd);
        name ??= Path.GetFileName(folder) is { Length: > 0 } folderName
            ? folderName
            : throw new StintException($"{folder} has no folder name to use; pass a project name.");
        if (config.FindProject(name) is not null)
            throw new StintException($"Project '{name}' already exists.");
        if (config.FindProjectAt(folder) is { } existing)
            throw new StintException($"Project '{existing.Name}' already uses {folder}.");

        config.Projects.Add(new Project { Name = name, Path = folder, DefaultProfile = profile });
        _store.Save(config);
        output.WriteLine($"Added project '{name}' at {folder}.");
        return 0;
    }

    /// <summary>
    /// The agents keep every session; only the project's membership list and its handoff links
    /// go, which nothing can rebuild, so a project with sessions needs <paramref name="force"/>.
    /// </summary>
    public int Remove(string projectName, bool force)
    {
        var config = _store.Load();
        var project = config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.");
        var count = project.Sessions.Count;
        if (count > 0 && !force)
            throw new StintException($"Project '{project.Name}' has {count} attached session(s). " +
                                     "Pass --force to remove it anyway; the agents keep the sessions.");

        config.Projects.Remove(project);
        _store.Save(config);
        output.WriteLine(count == 0
            ? $"Removed project '{project.Name}'."
            : $"Removed project '{project.Name}' and its {count} attached session(s); 'stint sessions' still finds them.");
        return 0;
    }

    public int Sessions(bool all) => ListSessions([], all);

    /// <summary>
    /// Narrows what <see cref="Sessions"/> would list: each word must appear in the title,
    /// project, folder, id or agent.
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
                var stored = catalog.Attached(s.Key);
                string?[] fields = [s.Title, stored?.Project.Name, s.Cwd, s.Id, s.Agent];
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
        string[] headers = ["id", "agent", "profile", "title", "project", "last activity"];
        Table.Write(output,
            showCwd ? [.. headers, "folder"] : headers,
            found.Select(s =>
            {
                var stored = catalog.Attached(s.Key);
                string[] row = [catalog.ShortId(s.Id), s.Agent, s.Profile, Text.Truncate(s.Title ?? "(untitled)", 60),
                                stored?.Project.Name ?? "", FormatTime(s.LastActivity)];
                return showCwd ? [.. row, s.Cwd] : row;
            }));
        return 0;
    }

    /// <summary>Attaches each session on its own: one bad id does not stop the others.</summary>
    public int Attach(IReadOnlyList<string> references, string? projectName)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var target = projectName is null
            ? null
            : config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.");

        var failed = 0;
        foreach (var reference in references)
        {
            try
            {
                var session = catalog.Resolve(reference).Native
                    ?? throw new StintException($"Session '{reference}' is attached but its agent no longer has it.");
                var project = target ?? config.FindProjectContaining(session.Cwd)
                    ?? throw new StintException($"No project contains {session.Cwd}. Register it with 'stint add' or pass --project.");

                if (!project.Sessions.Any(s => s.Key == session.Key))
                    project.Sessions.Add(new SessionRecord { Agent = session.Agent, Id = session.Id });
                output.WriteLine($"Attached {session.Agent} session {catalog.ShortId(session.Id)} '{session.Title}' to '{project.Name}' (profile {session.Profile}).");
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

    public int Open(string projectName)
    {
        var config = _store.Load();
        var project = config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.");
        var catalog = new SessionCatalog(_agents, config);
        var tabs = new List<TerminalTab>();
        foreach (var record in project.Sessions)
        {
            if (catalog.Read(record.Key) is { } session)
                tabs.Add(ToTab(config, session));
            else
                output.WriteLine($"Skipped {record.Agent} session {record.Id}: the agent no longer has it.");
        }
        if (tabs.Count == 0)
        {
            output.WriteLine($"Project '{project.Name}' has no sessions to open. Use 'stint sessions' and 'stint attach'.");
            return 0;
        }

        CreateLauncher(config, WindowsTerminalLauncher.NewWindow).Open(tabs);
        output.WriteLine($"Opened {tabs.Count} tab(s) for '{project.Name}'.");
        return 0;
    }

    public int Resume(string reference, bool newTab)
    {
        var config = _store.Load();
        var resolved = new SessionCatalog(_agents, config).Resolve(reference);
        var tab = ToTab(config, resolved.Native
            ?? throw new StintException($"Session '{reference}' is attached but its agent no longer has it."));
        if (newTab)
        {
            CreateLauncher(config, WindowsTerminalLauncher.MostRecentWindow).Open([tab]);
            return 0;
        }
        return ProcessRunner.Run(tab.Spec, tab.Env);
    }

    private static readonly TimeSpan NewSessionTimeout = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Starts <paramref name="agentName"/> in the source session's folder with a first message
    /// pointing at the source transcript, and attaches the new session with <c>handoffFrom</c>.
    /// </summary>
    public int Handoff(string reference, string agentName, string? profileName, bool newTab)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var resolved = catalog.Resolve(reference);
        if (resolved is not { Native: { } source, File: { } transcript })
            throw new StintException($"Session '{reference}' is attached but its agent no longer has it.");

        var project = resolved.Project ?? config.FindProjectContaining(source.Cwd)
            ?? throw new StintException($"No project contains {source.Cwd}. Register it with 'stint add <name>' so the handoff can be recorded.");
        var target = _agents.Get(agentName);
        var profile = config.GetProfile(profileName ?? source.Profile);
        var export = ExportForHandoff(source, transcript);
        var spec = target.StartNew(source.Cwd, Core.Handoff.FirstMessage(source, export), Path.GetDirectoryName(export));
        ProcessRunner.RequireExecutable(spec.FileName);
        var sourceName = source.Title is { } title ? $"'{title}'" : catalog.ShortId(source.Id);
        var tab = new TerminalTab(spec, profile.Env, $"{target.Name} ← {source.Title ?? source.Agent}");
        output.WriteLine($"Handing {source.Agent} session {sourceName} over to {target.Name} (profile {profile.Name}).");

        if (spec.SessionId is { } presetId)
        {
            Record(project.Name, target.Name, presetId, source.Id);
            output.WriteLine($"Attached {target.Name} session {presetId} to '{project.Name}'.");
            if (newTab)
            {
                CreateLauncher(config, WindowsTerminalLauncher.MostRecentWindow).Open([tab]);
                return 0;
            }
            return ProcessRunner.Run(tab.Spec, tab.Env);
        }

        var existing = NewSessionWatcher.Snapshot(target, profile);
        NativeSession? WatchAndRecord()
        {
            var started = NewSessionWatcher.WaitFor(target, profile, existing, source.Id, NewSessionTimeout);
            if (started is not null)
                Record(project.Name, started.Agent, started.Id, source.Id);
            return started;
        }

        int exitCode = 0;
        NativeSession? created;
        if (newTab)
        {
            CreateLauncher(config, WindowsTerminalLauncher.MostRecentWindow).Open([tab]);
            output.WriteLine($"Waiting for {target.Name} to create its session...");
            created = WatchAndRecord();
        }
        else
        {
            // Output would garble the agent's screen, so the result is reported after it exits.
            var watch = Task.Run(WatchAndRecord);
            exitCode = ProcessRunner.Run(tab.Spec, tab.Env);
            created = watch.GetAwaiter().GetResult();
        }

        output.WriteLine(created is not null
            ? $"Attached {created.Agent} session {created.Id} to '{project.Name}'."
            : $"Could not find the new {target.Name} session within {NewSessionTimeout.TotalSeconds:0}s. " +
              $"Attach it with 'stint attach <id>' once 'stint sessions' shows it.");
        return created is null && exitCode == 0 ? 1 : exitCode;
    }

    /// <summary>
    /// Writes <c>STINT_HOME/handoffs/&lt;source id&gt;.md</c>. One file per source: a later
    /// handoff from the same session rewrites it with the newer, longer conversation.
    /// </summary>
    private string ExportForHandoff(NativeSession source, SessionFile transcript)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_store.Directory, "handoffs")).FullName;
        var path = Path.Combine(folder, source.Id + ".md");
        var entries = _agents.Get(source.Agent).ReadTranscript(transcript);
        File.WriteAllText(path, TranscriptMarkdown.Write(source, transcript.Path, entries));
        return path;
    }

    /// <summary>
    /// Reloads the config before saving: a handoff that runs in this console may finish hours
    /// after it started, and other stint commands may have changed the file meanwhile.
    /// </summary>
    private void Record(string projectName, string agent, string id, string handoffFrom)
    {
        var config = _store.Load();
        var project = config.FindProject(projectName)
            ?? throw new StintException($"Project '{projectName}' was removed while the handoff was running.");
        var record = new SessionRecord { Agent = agent, Id = id, HandoffFrom = handoffFrom };
        if (project.Sessions.Any(s => s.Key == record.Key))
            return;
        project.Sessions.Add(record);
        _store.Save(config);
    }

    public int Detach(string reference)
    {
        var config = _store.Load();
        var resolved = new SessionCatalog(_agents, config).Resolve(reference);
        if (resolved is not { Project: { } project, Stored: { } session })
            throw new StintException($"Session '{reference}' is not attached to a project.");

        project.Sessions.Remove(session);
        _store.Save(config);
        output.WriteLine($"Detached {session.Agent} session '{resolved.Native?.Title ?? session.Id}' from '{project.Name}'.");
        return 0;
    }

    private TerminalTab ToTab(StintConfig config, NativeSession session)
    {
        var spec = _agents.Get(session.Agent).Resume(session.Id, session.Cwd);
        var profile = config.GetProfile(session.Profile);
        return new TerminalTab(spec, profile.Env, session.Title ?? $"{session.Agent} {session.Id}");
    }

    private static WindowsTerminalLauncher CreateLauncher(StintConfig config, string window)
    {
        if (!OperatingSystem.IsWindows())
            throw new StintException("Only the Windows Terminal launcher exists so far.");
        return new WindowsTerminalLauncher(WindowsTerminalLauncher.FindTerminal(config.Terminal),
                                           WindowsTerminalLauncher.FindPowerShell(), window);
    }
}
