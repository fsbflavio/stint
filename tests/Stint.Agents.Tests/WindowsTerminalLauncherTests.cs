using Stint.Core;
using Stint.Launchers;

namespace Stint.Agents.Tests;

public class WindowsTerminalLauncherTests
{
    [Fact]
    public void Builds_one_wt_call_with_a_tab_per_session()
    {
        var launcher = new WindowsTerminalLauncher([@"C:\tools\stint.exe"]);
        var env = new Dictionary<string, string> { ["CLAUDE_CONFIG_DIR"] = @"C:\Users\x\.claude-work" };

        var args = launcher.BuildArguments(
        [
            new TerminalTab(new LaunchSpec("claude", ["--resume", "abc"], @"C:\src\exemplo"), env, "Frete; PO"),
            new TerminalTab(new LaunchSpec("codex", ["resume", "def"], @"C:\src\exemplo-wt1"), new Dictionary<string, string>(), "codex def"),
        ]);

        Assert.Equal(
        [
            "-w", "new",
            "new-tab", "--title", @"Frete\; PO", "--suppressApplicationTitle", "-d", @"C:\src\exemplo",
            @"C:\tools\stint.exe", "exec", "--env", @"CLAUDE_CONFIG_DIR=C:\Users\x\.claude-work",
            "--cwd", @"C:\src\exemplo", "--", "claude", "--resume", "abc",
            ";",
            "new-tab", "--title", "codex def", "--suppressApplicationTitle", "-d", @"C:\src\exemplo-wt1",
            @"C:\tools\stint.exe", "exec", "--cwd", @"C:\src\exemplo-wt1", "--", "codex", "resume", "def",
        ], args);
    }

    [Fact]
    public void Every_argument_is_escaped_for_wt()
    {
        var args = new WindowsTerminalLauncher([@"C:\a;b\stint.exe"]).BuildArguments(
            [new TerminalTab(new LaunchSpec("claude", ["--resume", "abc"], @"C:\src\x;y"), new Dictionary<string, string>(), "t")]);

        Assert.DoesNotContain(";", args);
        Assert.Equal(2, args.Count(a => a == @"C:\src\x\;y"));
        Assert.Contains(@"C:\a\;b\stint.exe", args);
    }

    [Fact]
    public void No_tabs_means_no_call()
    {
        Assert.Empty(new WindowsTerminalLauncher(["stint"]).BuildArguments([]));
    }
}
