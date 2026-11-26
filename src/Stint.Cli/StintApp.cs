using Stint.Agents;
using Stint.Core;
using Stint.Launchers;

namespace Stint.Cli;

public class StintApp(TextWriter output)
{
    private readonly StintStore _store = StintStore.CreateDefault();
    private readonly AgentRegistry _agents = AgentRegistry.CreateDefault();

    public int List()
    {
        var config = _store.Load();
        if (config.Projects.Count == 0)
        {
            output.WriteLine($"No projects yet. Use 'stint add <name>' inside a project folder. Config: {_store.ConfigPath}");
            return 0;
        }

        Table.Write(output, ["project", "sessions", "path"],
            config.Projects.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                  .Select(p => new[] { p.Name, p.Sessions.Count.ToString(), p.Path }));
        return 0;
    }

    public int Add(string name, string? path, string? profile)
    {
        var config = _store.Load();
        if (config.FindProject(name) is not null)
            throw new StintException($"Project '{name}' already exists.");
        if (profile is not null)
            config.GetProfile(profile);

        var cwd = Environment.CurrentDirectory;
        var folder = PathUtil.Normalize(path ?? GitWorktree.FindMainRepository(cwd) ?? cwd);
        if (config.FindProjectAt(folder) is { } existing)
            throw new StintException($"Project '{existing.Name}' already uses {folder}.");

        config.Projects.Add(new Project { Name = name, Path = folder, DefaultProfile = profile });
        _store.Save(config);
        output.WriteLine($"Added project '{name}' at {folder}.");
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
                                stored?.Project.Name ?? "", s.LastActivity.ToLocalTime().ToString("yyyy-MM-dd HH:mm")];
                return showCwd ? [.. row, s.Cwd] : row;
            }));
        return 0;
    }

    public int Attach(string reference, string? projectName)
    {
        var config = _store.Load();
        var catalog = new SessionCatalog(_agents, config);
        var session = catalog.Resolve(reference).Native
            ?? throw new StintException($"Session '{reference}' is attached but its agent no longer has it.");

        var project = projectName is not null
            ? config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.")
            : config.FindProjectContaining(session.Cwd)
              ?? throw new StintException($"No project contains {session.Cwd}. Register it with 'stint add <name>' or pass --project.");

        if (!project.Sessions.Any(s => s.Key == session.Key))
        {
            project.Sessions.Add(new SessionRecord { Agent = session.Agent, Id = session.Id });
            _store.Save(config);
        }
        output.WriteLine($"Attached {session.Agent} session {catalog.ShortId(session.Id)} '{session.Title}' to '{project.Name}' (profile {session.Profile}).");
        return 0;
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

        CreateLauncher(newWindow: true).Open(tabs);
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
            CreateLauncher(newWindow: false).Open([tab]);
            return 0;
        }
        return ProcessRunner.Run(tab.Spec, tab.Env);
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

    public static int Exec(string[] env, string? cwd, string[] command)
    {
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in env)
        {
            var eq = pair.IndexOf('=');
            if (eq <= 0)
                throw new StintException($"Invalid --env '{pair}', expected KEY=VALUE.");
            vars[pair[..eq]] = pair[(eq + 1)..];
        }
        var spec = new LaunchSpec(command[0], command[1..], cwd ?? Environment.CurrentDirectory);
        return ProcessRunner.Run(spec, vars);
    }

    private TerminalTab ToTab(StintConfig config, NativeSession session)
    {
        var spec = _agents.Get(session.Agent).Resume(session.Id, session.Cwd);
        var profile = config.GetProfile(session.Profile);
        return new TerminalTab(spec, profile.Env, session.Title ?? $"{session.Agent} {session.Id}");
    }

    private static WindowsTerminalLauncher CreateLauncher(bool newWindow)
    {
        if (!OperatingSystem.IsWindows())
            throw new StintException("Only the Windows Terminal launcher exists so far.");
        return new WindowsTerminalLauncher(ShimCommand(), newWindow);
    }

    /// <summary>When run as <c>dotnet stint.dll</c>, the process path is dotnet itself.</summary>
    private static string[] ShimCommand()
    {
        var process = Environment.ProcessPath ?? throw new StintException("Cannot locate the stint executable.");
        return Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [process, Environment.GetCommandLineArgs()[0]]
            : [process];
    }
}
