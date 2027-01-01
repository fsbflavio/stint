using System.Security.AccessControl;
using System.Security.Principal;
using Stint.Core;

namespace Stint.Agents.Tests;

public sealed class InaccessibleFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stint-tests-").FullName;
    private readonly AgentProfile _profile;
    private readonly List<Action> _restore = [];
    private readonly UnreadablePaths _unreadable = new();

    public InaccessibleFolderTests()
    {
        _profile = new("denied", new Dictionary<string, string>
        {
            ["CLAUDE_CONFIG_DIR"] = Path.Combine(_root, "claude"),
            ["CODEX_HOME"] = Path.Combine(_root, "codex"),
            ["COPILOT_HOME"] = Path.Combine(_root, "copilot"),
        });
        CopyFixture("claude-personal", "claude");
        CopyFixture("codex-personal", "codex");
        CopyFixture("copilot-personal", "copilot");
    }

    [Fact]
    public void Claude_skips_a_denied_project_folder()
    {
        var denied = Deny("claude", "projects", Fixture.ClaudeProject("outro"));
        var adapter = new ClaudeAdapter(unreadable: _unreadable);

        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002"],
                     adapter.ListSessions(null, _profile).Select(s => s.Id).Order());
        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002",
                      "6f1c2a10-0000-4000-8000-000000000003"],
                     adapter.ListSessionFiles(_profile).Select(f => f.Id).Order());
        AssertWarnsOnceAbout(denied, _unreadable);
    }

    [Fact]
    public void Codex_skips_a_denied_folder_deep_under_sessions()
    {
        var denied = Deny("codex", "sessions", "2026", "11", "24");
        var adapter = new CodexAdapter(unreadable: _unreadable);

        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", adapter.ListSessions(null, _profile).Single().Id);
        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", adapter.ListSessionFiles(_profile).Single().Id);
        AssertWarnsOnceAbout(denied, _unreadable);
    }

    [Fact]
    public void Copilot_skips_a_denied_session_folder()
    {
        var denied = Deny("copilot", "session-state", "c0a1e001-0000-4000-8000-000000000001");
        var adapter = new CopilotAdapter(unreadable: _unreadable);

        Assert.Equal(["c0a1e001-0000-4000-8000-000000000002", "c0a1e001-0000-4000-8000-000000000003"],
                     adapter.ListSessionFiles(_profile).Select(f => f.Id).Order());
        AssertWarnsOnceAbout(denied, _unreadable);
    }

    [Fact]
    public void Warns_about_a_session_file_that_cannot_be_opened()
    {
        var file = Path.Combine(_root, "claude", "projects", Fixture.ClaudeProject("outro"), "6f1c2a10-0000-4000-8000-000000000004.jsonl");
        using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.Equal(2, new ClaudeAdapter(unreadable: _unreadable).ListSessions(null, _profile).Count());
        AssertWarnsOnceAbout(file, _unreadable);
    }

    [Fact]
    public void Attached_session_is_only_called_gone_when_it_could_have_been_read()
    {
        const string locked = "6f1c2a10-0000-4000-8000-000000000004";
        const string denied = "01a20e9c-2588-70c3-9d42-1e0635209ae9";
        const string gone = "6f1c2a10-0000-4000-8000-00000000dead";
        var config = new StintConfig();
        config.Profiles.Clear();
        config.Profiles["denied"] = new ProfileConfig { Env = new(_profile.Env) };
        config.Groups.Add(new Group
        {
            Name = "g",
            Sessions = [new() { Agent = "claude", Id = locked }, new() { Agent = "codex", Id = denied }, new() { Agent = "claude", Id = gone }],
        });
        using var file = new FileStream(Path.Combine(_root, "claude", "projects", Fixture.ClaudeProject("outro"), $"{locked}.jsonl"),
                                        FileMode.Open, FileAccess.Read, FileShare.None);
        Deny("codex", "sessions", "2026", "11", "24");
        var catalog = new SessionCatalog(AgentRegistry.CreateDefault(), config);

        string Error(string id) => Assert.Throws<StintException>(() => catalog.Resolve(id).RequireLive(id)).Message;

        Assert.EndsWith("is attached but it could not be read.", Error(locked));
        Assert.EndsWith("is attached but it could not be read.", Error(denied));
        Assert.EndsWith("is attached but the agent no longer has it.", Error(gone));
    }

    [Fact]
    public void Missing_homes_and_files_are_not_warned_about()
    {
        Directory.Delete(Path.Combine(_root, "claude"), recursive: true);
        Directory.Delete(Path.Combine(_root, "copilot", "session-state"), recursive: true);
        File.Delete(Path.Combine(_root, "codex", "session_index.jsonl"));
        var registry = AgentRegistry.CreateDefault();

        Assert.NotEmpty(registry.ScanAll([_profile], null));
        Assert.Null(registry.Unreadable.TakeWarning());
    }

    [Fact]
    public void Long_warnings_are_cut_short()
    {
        for (var i = 1; i <= 7; i++)
            _unreadable.AddFile($"p{i}", new IOException($"p{i} is locked"));

        var lines = _unreadable.TakeWarning()!.Split(Environment.NewLine);

        Assert.Equal(["  p5 is locked", "  and 2 more."], lines[^2..]);
        Assert.Equal(7, lines.Length);
    }

    [Theory]
    [InlineData("claude", "projects")]
    [InlineData("codex", "sessions")]
    [InlineData("copilot", "session-state")]
    public void A_denied_root_only_hides_that_agents_sessions(string agent, string folder)
    {
        var denied = Deny(agent, folder);
        var registry = AgentRegistry.CreateDefault();

        Assert.Empty(registry.Get(agent).ListSessions(null, _profile));
        var listed = registry.ListFiles([_profile]).Select(f => f.Agent).Distinct().Order();
        Assert.Equal(new[] { "claude", "codex", "copilot" }.Where(a => a != agent), listed);
        AssertWarnsOnceAbout(denied, registry.Unreadable);
    }

    [Fact]
    public void Hidden_folders_and_files_are_still_listed()
    {
        // Only Windows has a hidden attribute that can be set.
        if (!OperatingSystem.IsWindows())
            return;
        Hide("claude", "projects", Fixture.ClaudeProject("outro"));
        Hide("claude", "projects", Fixture.ClaudeProject("exemplo"), "6f1c2a10-0000-4000-8000-000000000001.jsonl");
        Hide("codex", "sessions", "2026", "11", "24");
        Hide("copilot", "session-state", "c0a1e001-0000-4000-8000-000000000001");

        Assert.Equal(4, new ClaudeAdapter().ListSessionFiles(_profile).Count());
        Assert.Equal(3, new CodexAdapter().ListSessionFiles(_profile).Count());
        Assert.Equal(3, new CopilotAdapter().ListSessionFiles(_profile).Count());
    }

    private static void AssertWarnsOnceAbout(string path, UnreadablePaths unreadable)
    {
        var lines = unreadable.TakeWarning()!.Split(Environment.NewLine);
        Assert.Equal(2, lines.Length);
        Assert.Contains(path, lines[1]);
        Assert.Null(unreadable.TakeWarning());
    }

    private void Hide(params string[] path)
    {
        var target = Path.Combine([_root, .. path]);
        File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.Hidden);
    }

    private string Deny(params string[] path)
    {
        var folder = new DirectoryInfo(Path.Combine([_root, .. path]));
        if (OperatingSystem.IsWindows())
        {
            var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
            var security = folder.GetAccessControl();
            security.AddAccessRule(rule);
            folder.SetAccessControl(security);
            _restore.Add(() =>
            {
                if (!OperatingSystem.IsWindows())
                    return;
                security.RemoveAccessRule(rule);
                folder.SetAccessControl(security);
            });
        }
        else
        {
            var mode = folder.UnixFileMode;
            folder.UnixFileMode = UnixFileMode.None;
            _restore.Add(() =>
            {
                if (!OperatingSystem.IsWindows())
                    folder.UnixFileMode = mode;
            });
        }

        // Guards the tests themselves: an account the denial does not bind would pass them all.
        Assert.Throws<UnauthorizedAccessException>(() => folder.GetFileSystemInfos());
        return folder.FullName;
    }

    private void CopyFixture(string fixture, string home)
    {
        var source = Path.Combine(Fixture.Root, fixture);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_root, home, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public void Dispose()
    {
        foreach (var restore in _restore)
            restore();
        Directory.Delete(_root, recursive: true);
    }
}
