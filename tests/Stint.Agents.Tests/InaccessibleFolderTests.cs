using System.Security.AccessControl;
using System.Security.Principal;
using Stint.Core;

namespace Stint.Agents.Tests;

public sealed class InaccessibleFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stint-tests-").FullName;
    private readonly AgentProfile _profile;
    private readonly List<Action> _restore = [];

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
        Deny("claude", "projects", "E--src-outro");
        var adapter = new ClaudeAdapter();

        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002"],
                     adapter.ListSessions(null, _profile).Select(s => s.Id).Order());
        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002",
                      "6f1c2a10-0000-4000-8000-000000000003"],
                     adapter.ListSessionFiles(_profile).Select(f => f.Id).Order());
    }

    [Fact]
    public void Codex_skips_a_denied_folder_deep_under_sessions()
    {
        Deny("codex", "sessions", "2026", "11", "24");
        var adapter = new CodexAdapter();

        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", adapter.ListSessions(null, _profile).Single().Id);
        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", adapter.ListSessionFiles(_profile).Single().Id);
    }

    [Theory]
    [InlineData("claude", "projects")]
    [InlineData("codex", "sessions")]
    [InlineData("copilot", "session-state")]
    public void A_denied_root_only_hides_that_agents_sessions(string agent, string folder)
    {
        Deny(agent, folder);
        var registry = AgentRegistry.CreateDefault();

        Assert.Empty(registry.Get(agent).ListSessions(null, _profile));
        var listed = registry.ListFiles([_profile]).Select(f => f.Agent).Distinct().Order();
        Assert.Equal(new[] { "claude", "codex", "copilot" }.Where(a => a != agent), listed);
    }

    [Fact]
    public void Hidden_folders_and_files_are_still_listed()
    {
        // Only Windows has a hidden attribute that can be set.
        if (!OperatingSystem.IsWindows())
            return;
        Hide("claude", "projects", "E--src-outro");
        Hide("claude", "projects", "E--src-exemplo", "6f1c2a10-0000-4000-8000-000000000001.jsonl");
        Hide("codex", "sessions", "2026", "11", "24");
        Hide("copilot", "session-state", "c0a1e001-0000-4000-8000-000000000001");

        Assert.Equal(4, new ClaudeAdapter().ListSessionFiles(_profile).Count());
        Assert.Equal(3, new CodexAdapter().ListSessionFiles(_profile).Count());
        Assert.Equal(3, new CopilotAdapter().ListSessionFiles(_profile).Count());
    }

    private void Hide(params string[] path)
    {
        var target = Path.Combine([_root, .. path]);
        File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.Hidden);
    }

    private void Deny(params string[] path)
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
