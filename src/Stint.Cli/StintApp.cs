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
        var everywhere = _agents.ScanAll(config.GetProfiles(), null);
        var found = Under(everywhere, cwd);

        if (found.Count == 0)
        {
            output.WriteLine(all ? "No sessions found." : $"No sessions found under {cwd}. Try --all.");
            return 0;
        }

        WriteSessions(found, everywhere, AttachedById(config), showCwd: all || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd!)));
        return 0;
    }

    /// <summary>
    /// Narrows what <see cref="Sessions"/> would list: each word must appear in the title (the
    /// agent's or the one given on attach), project, folder, id or agent.
    /// </summary>
    public int Search(string text, bool all)
    {
        var config = _store.Load();
        var cwd = all ? null : Environment.CurrentDirectory;
        var attached = AttachedById(config);
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var everywhere = _agents.ScanAll(config.GetProfiles(), null);
        var found = Under(everywhere, cwd)
            .Where(s =>
            {
                attached.TryGetValue(s.Id, out var stored);
                string?[] fields = [s.Title, stored.Session?.Title, stored.Project?.Name, s.Cwd, s.Id, s.Agent];
                return words.All(w => fields.Any(f => f?.Contains(w, StringComparison.OrdinalIgnoreCase) == true));
            })
            .ToList();

        if (found.Count == 0)
        {
            output.WriteLine(all ? $"No sessions match '{text}'." : $"No sessions under {cwd} match '{text}'. Try --all.");
            return 0;
        }
        WriteSessions(found, everywhere, attached, showCwd: all || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd!)));
        return 0;
    }

    private static List<NativeSession> Under(IEnumerable<NativeSession> sessions, string? cwd) =>
        cwd is null ? sessions.ToList() : sessions.Where(s => PathUtil.IsSameOrUnder(s.Cwd, cwd)).ToList();

    /// <param name="everywhere">Every known session; ids are shortened only as far as they stay
    /// unique among all of them, not just among the rows shown.</param>
    private void WriteSessions(IReadOnlyList<NativeSession> sessions, IEnumerable<NativeSession> everywhere,
                               Dictionary<string, (Project Project, SessionRecord Session)> attached, bool showCwd)
    {
        var prefixes = IdPrefix.Shortest(everywhere.Select(s => s.Id));
        string[] headers = ["id", "agent", "profile", "title", "project", "last activity"];
        Table.Write(output,
            showCwd ? [.. headers, "folder"] : headers,
            sessions.Select(s =>
            {
                var isAttached = attached.TryGetValue(s.Id, out var stored);
                var title = (isAttached ? stored.Session.Title : null) ?? s.Title ?? "(untitled)";
                string[] row = [prefixes[s.Id], s.Agent, s.Profile, Table.Clip(title, 60),
                                isAttached ? stored.Project.Name : "", s.LastActivity.ToLocalTime().ToString("yyyy-MM-dd HH:mm")];
                return showCwd ? [.. row, s.Cwd] : row;
            }));
    }

    private static Dictionary<string, (Project Project, SessionRecord Session)> AttachedById(StintConfig config) =>
        config.AllSessions()
              .DistinctBy(x => x.Session.Id, StringComparer.OrdinalIgnoreCase)
              .ToDictionary(x => x.Session.Id, StringComparer.OrdinalIgnoreCase);

    public int Attach(string reference, string? title, string? projectName)
    {
        var config = _store.Load();
        var session = Resolve(config, reference).Native
            ?? throw new StintException($"Session '{reference}' is attached but its agent no longer has it.");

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
        var (native, stored) = Resolve(config, reference);
        var record = stored?.Session
            ?? new SessionRecord { Agent = native!.Agent, Id = native.Id, Profile = native.Profile, Title = native.Title, Cwd = native.Cwd };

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
        var (project, session) = Resolve(config, reference).Stored
            ?? throw new StintException($"Session '{reference}' is not attached to a project.");
        session.Open = false;
        _store.Save(config);
        output.WriteLine($"'{session.Title}' in '{project.Name}' will no longer be reopened.");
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

    /// <summary>
    /// Finds the one session whose id starts with <paramref name="reference"/>, counting every
    /// native session in every folder and every attached one. A prefix that is unique among
    /// attached sessions alone is not enough: resuming the wrong session is worse than asking
    /// for a longer prefix.
    /// </summary>
    private (NativeSession? Native, (Project Project, SessionRecord Session)? Stored) Resolve(StintConfig config, string reference)
    {
        bool Matches(string id) => id.StartsWith(reference, StringComparison.OrdinalIgnoreCase);

        var natives = _agents.ScanAll(config.GetProfiles(), null).Where(s => Matches(s.Id)).ToList();
        var stored = config.AllSessions().Where(x => Matches(x.Session.Id)).ToList();

        var keys = natives.Select(s => Key(s.Agent, s.Id))
                          .Concat(stored.Select(x => Key(x.Session.Agent, x.Session.Id)))
                          .Distinct()
                          .ToList();
        if (keys.Count == 0)
            throw new StintException($"No session id starts with '{reference}'.");
        if (keys.Count > 1)
            throw new StintException($"'{reference}' matches {keys.Count} sessions; use a longer prefix.");

        var native = natives.FirstOrDefault();
        var record = stored.Count > 0 ? stored[0] : ((Project, SessionRecord)?)null;
        return (native, record);
    }

    private static string Key(string agent, string id) => $"{agent.ToLowerInvariant()}:{id.ToLowerInvariant()}";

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
            ? [process, Path.Combine(AppContext.BaseDirectory, "stint.dll")]
            : [process];
    }

    private static bool SameSession(SessionRecord record, string agent, string id) =>
        record.Agent.Equals(agent, StringComparison.OrdinalIgnoreCase) && record.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    private static string Short(string id) => id.Length <= 8 ? id : id[..8];
}
