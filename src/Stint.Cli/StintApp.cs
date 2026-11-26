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

        WriteSessions(found, AttachedById(config), showCwd: all || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd!)));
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

        var found = _agents.ScanAll(config.GetProfiles(), cwd)
            .Where(s =>
            {
                attached.TryGetValue(s.Id, out var stored);
                string?[] fields = [s.Title, stored.Session?.Title, stored.Project?.Name, s.Cwd, s.Id, s.Agent];
                return words.All(w => fields.Any(f => f?.Contains(w, StringComparison.OrdinalIgnoreCase) == true));
            })
            .ToList();
        _store.SaveLastListing(found);

        if (found.Count == 0)
        {
            output.WriteLine(all ? $"No sessions match '{text}'." : $"No sessions under {cwd} match '{text}'. Try --all.");
            return 0;
        }
        WriteSessions(found, attached, showCwd: all || found.Any(s => !PathUtil.AreSame(s.Cwd, cwd!)));
        return 0;
    }

    private void WriteSessions(IReadOnlyList<NativeSession> sessions,
                               Dictionary<string, (Project Project, SessionRecord Session)> attached, bool showCwd)
    {
        string[] headers = ["#", "agent", "profile", "title", "project", "last activity"];
        Table.Write(output,
            showCwd ? [.. headers, "folder"] : headers,
            sessions.Select((s, i) =>
            {
                var isAttached = attached.TryGetValue(s.Id, out var stored);
                var title = (isAttached ? stored.Session.Title : null) ?? s.Title ?? "(untitled)";
                string[] row = [(i + 1).ToString(), s.Agent, s.Profile, Table.Clip(title, 60),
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
        var record = FindStored(config, reference)?.Session;
        if (record is null)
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
            ?? throw new StintException(IsListingNumber(reference, out _)
                ? $"Session #{reference} is not attached to a project."
                : $"No stored session matches '{reference}'.");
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

    private NativeSession ResolveNative(string reference, StintConfig config)
    {
        if (IsListingNumber(reference, out var number))
            return FromLastListing(number);

        var matches = MatchPrefix(_store.LoadLastListing(), reference);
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

    /// <summary>
    /// A short bare number means a row of the last listing, never an id prefix, so the same
    /// reference picks the same session in attach, resume and close. Longer digit runs stay
    /// usable as id prefixes.
    /// </summary>
    private static bool IsListingNumber(string reference, out int number) =>
        int.TryParse(reference, out number) && reference.Length <= 4;

    private NativeSession FromLastListing(int number)
    {
        var last = _store.LoadLastListing();
        if (number < 1 || number > last.Count)
            throw new StintException($"No session #{number} in the last listing. Run 'stint sessions' first.");
        return last[number - 1];
    }

    private (Project Project, SessionRecord Session)? FindStored(StintConfig config, string reference)
    {
        if (IsListingNumber(reference, out var number))
        {
            var listed = FromLastListing(number);
            return config.AllSessions().FirstOrDefault(x => SameSession(x.Session, listed.Agent, listed.Id)) is { Project: not null } hit
                ? hit
                : null;
        }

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
            ? [process, Path.Combine(AppContext.BaseDirectory, "stint.dll")]
            : [process];
    }

    private static bool SameSession(SessionRecord record, string agent, string id) =>
        record.Agent.Equals(agent, StringComparison.OrdinalIgnoreCase) && record.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    private static string Short(string id) => id.Length <= 8 ? id : id[..8];
}
