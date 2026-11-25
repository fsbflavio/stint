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

        Table.Write(output, ["project", "open", "total", "path"],
            config.Projects.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                  .Select(p => new[] { p.Name, p.Sessions.Count(s => s.Open).ToString(), p.Sessions.Count.ToString(), p.Path }));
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
        if (config.Projects.FirstOrDefault(p => PathUtil.AreSame(p.Path, folder)) is { } existing)
            throw new StintException($"Project '{existing.Name}' already uses {folder}.");

        config.Projects.Add(new Project { Name = name, Path = folder, DefaultProfile = profile });
        _store.Save(config);
        output.WriteLine($"Added project '{name}' at {folder}.");
        return 0;
    }

    public int Sessions(bool all)
    {
        var config = _store.Load();
        var cwd = all ? null : Environment.CurrentDirectory;
        var found = _agents.ScanAll(config.GetProfiles(), cwd);
        _store.SaveLastListing(found);

        if (found.Count == 0)
        {
            output.WriteLine(all ? "No sessions found." : $"No sessions found under {cwd}. Try --all.");
            return 0;
        }

        var attached = config.AllSessions().Select(x => x.Session.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var showCwd = all || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd!));
        Table.Write(output,
            showCwd ? ["#", "agent", "profile", "title", "last activity", "folder"] : ["#", "agent", "profile", "title", "last activity"],
            found.Select((s, i) =>
            {
                string[] row = [$"{i + 1}{(attached.Contains(s.Id) ? "*" : "")}", s.Agent, s.Profile,
                                Table.Clip(s.Title ?? "(untitled)", 60), s.LastActivity.ToLocalTime().ToString("yyyy-MM-dd HH:mm")];
                return showCwd ? [.. row, s.Cwd] : row;
            }));
        if (attached.Overlaps(found.Select(s => s.Id)))
            output.WriteLine("* already attached");
        return 0;
    }

    public int Attach(string reference, string? title, string? projectName)
    {
        var config = _store.Load();
        var session = ResolveNative(reference, config);

        var project = projectName is not null
            ? config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.")
            : config.FindProjectContaining(session.Cwd)
              ?? throw new StintException($"No project contains {session.Cwd}. Register it with 'stint add <name>' or pass --project.");

        var record = project.Sessions.FirstOrDefault(s => SameSession(s, session.Agent, session.Id));
        if (record is null)
        {
            record = new SessionRecord { Agent = session.Agent, Id = session.Id, Profile = session.Profile, Cwd = session.Cwd };
            project.Sessions.Add(record);
        }
        record.Title = title ?? session.Title ?? record.Title;
        record.Profile = session.Profile;
        record.Cwd = session.Cwd;
        record.Open = true;

        _store.Save(config);
        output.WriteLine($"Attached {session.Agent} session {Short(session.Id)} '{record.Title}' to '{project.Name}' (profile {record.Profile}).");
        return 0;
    }

    public int Open(string projectName)
    {
        var config = _store.Load();
        var project = config.FindProject(projectName) ?? throw new StintException($"Project '{projectName}' not found.");
        var tabs = project.Sessions.Where(s => s.Open).Select(s => ToTab(config, s)).ToList();
        if (tabs.Count == 0)
        {
            output.WriteLine($"Project '{project.Name}' has no open sessions. Use 'stint sessions' and 'stint attach'.");
            return 0;
        }

        CreateLauncher(newWindow: true).Open(tabs);
        output.WriteLine($"Opened {tabs.Count} tab(s) for '{project.Name}'.");
        return 0;
    }

    public int Resume(string reference, bool newTab)
    {
        var config = _store.Load();
        var stored = FindStored(config, reference);
        SessionRecord record;
        if (stored is not null)
        {
            record = stored.Value.Session;
        }
        else
        {
            var native = ResolveNative(reference, config);
            record = new SessionRecord { Agent = native.Agent, Id = native.Id, Profile = native.Profile, Title = native.Title, Cwd = native.Cwd };
        }

        var tab = ToTab(config, record);
        if (newTab)
        {
            CreateLauncher(newWindow: false).Open([tab]);
            return 0;
        }
        return ProcessRunner.Run(tab.Spec, tab.Env);
    }

    public int Close(string reference)
    {
        var config = _store.Load();
        var (project, session) = FindStored(config, reference)
            ?? throw new StintException($"No stored session matches '{reference}'.");
        session.Open = false;
        _store.Save(config);
        output.WriteLine($"'{session.Title}' in '{project.Name}' will no longer be reopened.");
        return 0;
    }

    public int Find(string text)
    {
        var config = _store.Load();
        bool Match(string? value) => value?.Contains(text, StringComparison.OrdinalIgnoreCase) == true;

        var rows = config.AllSessions()
            .Where(x => Match(x.Project.Name) || Match(x.Session.Title) || Match(x.Session.Id) || Match(x.Session.Cwd) || Match(x.Session.Agent))
            .Select(x => new[] { x.Project.Name, x.Session.Agent, x.Session.Profile, Short(x.Session.Id),
                                 Table.Clip(x.Session.Title ?? "", 60), x.Session.Open ? "open" : "", x.Session.Cwd })
            .ToList();
        var emptyProjects = config.Projects.Where(p => p.Sessions.Count == 0 && (Match(p.Name) || Match(p.Path)))
            .Select(p => new[] { p.Name, "", "", "", "", "", p.Path });
        rows.AddRange(emptyProjects);

        if (rows.Count == 0)
        {
            output.WriteLine($"Nothing matches '{text}'.");
            return 0;
        }
        Table.Write(output, ["project", "agent", "profile", "id", "title", "state", "folder"], rows);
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

    private NativeSession ResolveNative(string reference, StintConfig config)
    {
        var last = _store.LoadLastListing();
        if (int.TryParse(reference, out var number))
        {
            if (number < 1 || number > last.Count)
                throw new StintException($"No session #{number} in the last listing. Run 'stint sessions' first.");
            return last[number - 1];
        }

        var matches = MatchPrefix(last, reference);
        if (matches.Count == 0)
            matches = MatchPrefix(_agents.ScanAll(config.GetProfiles(), null), reference);

        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new StintException($"No session id starts with '{reference}'."),
            _ => throw new StintException($"'{reference}' matches {matches.Count} sessions; use a longer prefix."),
        };
    }

    private static List<NativeSession> MatchPrefix(IEnumerable<NativeSession> sessions, string prefix) =>
        sessions.Where(s => s.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(s => (s.Agent, s.Id))
                .ToList();

    private static (Project Project, SessionRecord Session)? FindStored(StintConfig config, string reference)
    {
        var matches = config.AllSessions()
            .Where(x => x.Session.Id.StartsWith(reference, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new StintException($"'{reference}' matches {matches.Count} stored sessions; use a longer prefix."),
        };
    }

    private TerminalTab ToTab(StintConfig config, SessionRecord session)
    {
        var spec = _agents.Get(session.Agent).Resume(session.Id, session.Cwd);
        var profile = config.GetProfile(session.Profile);
        return new TerminalTab(spec, profile.Env, session.Title ?? $"{session.Agent} {Short(session.Id)}");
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
            ? [process, typeof(StintApp).Assembly.Location]
            : [process];
    }

    private static bool SameSession(SessionRecord record, string agent, string id) =>
        record.Agent.Equals(agent, StringComparison.OrdinalIgnoreCase) && record.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    private static string Short(string id) => id.Length <= 8 ? id : id[..8];
}
