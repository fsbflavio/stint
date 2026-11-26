using Stint.Core;
using Stint.Launchers;

namespace Stint.Agents.Tests;

public class WindowsTerminalLauncherTests
{
    private const string Pwsh = @"C:\Program Files\PowerShell\7\pwsh.exe";

    [Fact]
    public void Builds_one_wt_call_with_a_powershell_tab_per_session()
    {
        var launcher = new WindowsTerminalLauncher(Pwsh);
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
            Pwsh, "-NoLogo", "-NoExit", "-Command",
            @"$env:CLAUDE_CONFIG_DIR = 'C:\Users\x\.claude-work'\; & 'claude' '--resume' 'abc'",
            ";",
            "new-tab", "--title", "codex def", "--suppressApplicationTitle", "-d", @"C:\src\exemplo-wt1",
            Pwsh, "-NoLogo", "-NoExit", "-Command", "& 'codex' 'resume' 'def'",
        ], args);
    }

    [Fact]
    public void Script_values_are_literal_powershell_strings()
    {
        var tab = new TerminalTab(
            new LaunchSpec("claude", ["read $HOME/it's ‘here’"], @"C:\src"),
            new Dictionary<string, string> { ["X"] = "a'b" }, "t");

        Assert.Equal("$env:X = 'a''b'; & 'claude' 'read $HOME/it''s ‘‘here’’'", WindowsTerminalLauncher.Script(tab));
    }

    [Fact]
    public void Every_argument_is_escaped_for_wt()
    {
        var args = new WindowsTerminalLauncher(@"C:\a;b\pwsh.exe").BuildArguments(
            [new TerminalTab(new LaunchSpec("claude", ["--resume", "abc"], @"C:\src\x;y"), new Dictionary<string, string>(), "t")]);

        Assert.DoesNotContain(";", args);
        Assert.Contains(@"C:\src\x\;y", args);
        Assert.Contains(@"C:\a\;b\pwsh.exe", args);
    }

    [Fact]
    public void No_tabs_means_no_call()
    {
        Assert.Empty(new WindowsTerminalLauncher(Pwsh).BuildArguments([]));
    }
}
