using Stint.Core;
using Stint.Launchers;

namespace Stint.Agents.Tests;

public class WindowsTerminalLauncherTests
{
    private const string Wt = "wt.exe";
    private const string Pwsh = @"C:\Program Files\PowerShell\7\pwsh.exe";

    [Fact]
    public void Builds_one_wt_call_with_a_powershell_tab_per_session()
    {
        var launcher = new WindowsTerminalLauncher(Wt, Pwsh, "exemplo");
        var env = new Dictionary<string, string> { ["CLAUDE_CONFIG_DIR"] = @"C:\Users\x\.claude-work" };

        var args = launcher.BuildArguments(
        [
            new TerminalTab(new LaunchSpec("claude", ["--resume", "abc"], @"C:\src\exemplo"), env, "Frete; PO"),
            new TerminalTab(new LaunchSpec("codex", ["resume", "def"], @"C:\src\exemplo-wt1"), new Dictionary<string, string>(), "codex def"),
        ]);

        Assert.Equal(
        [
            "-w", "exemplo",
            "new-tab", "--title", @"Frete\; PO", "-d", @"C:\src\exemplo",
            Pwsh, "-NoLogo", "-NoExit", "-Command",
            @"$env:CLAUDE_CONFIG_DIR = 'C:\Users\x\.claude-work'\; & 'claude' '--resume' 'abc'",
            ";",
            "new-tab", "--title", "codex def", "-d", @"C:\src\exemplo-wt1",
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
        var args = new WindowsTerminalLauncher(Wt, @"C:\a;b\pwsh.exe", "p;q").BuildArguments(
            [new TerminalTab(new LaunchSpec("claude", ["--resume", "abc"], @"C:\src\x;y"), new Dictionary<string, string>(), "t")]);

        Assert.DoesNotContain(";", args);
        Assert.Contains(@"C:\src\x\;y", args);
        Assert.Contains(@"C:\a\;b\pwsh.exe", args);
        Assert.Equal(["-w", @"p\;q"], args[..2]);
    }

    [Fact]
    public void No_tabs_means_no_call()
    {
        Assert.Empty(new WindowsTerminalLauncher(Wt, Pwsh, "p").BuildArguments([]));
    }

    [Theory]
    [InlineData("exemplo", "exemplo")]
    [InlineData("2026", "stint-2026")]
    [InlineData("New", "stint-New")]
    [InlineData("last", "stint-last")]
    [InlineData("_quake", "stint-_quake")]
    [InlineData("new-site", "new-site")]
    public void Project_names_never_hit_reserved_window_names(string project, string window)
    {
        Assert.Equal(window, WindowsTerminalLauncher.WindowName(project));
    }

    [Fact]
    public void Unknown_terminal_channel_is_rejected()
    {
        var error = Assert.Throws<StintException>(() => WindowsTerminalLauncher.FindTerminal("canary"));
        Assert.Contains("use 'stable' or 'preview'", error.Message);
    }

    [Theory]
    [InlineData("stable", "Microsoft.WindowsTerminal_8wekyb3d8bbwe")]
    [InlineData("Preview", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe")]
    public void Terminal_channel_maps_to_its_own_alias(string channel, string family)
    {
        try
        {
            Assert.EndsWith(Path.Combine(family, "wt.exe"), WindowsTerminalLauncher.FindTerminal(channel));
        }
        catch (StintException ex)
        {
            Assert.Contains(Path.Combine(family, "wt.exe"), ex.Message);
        }
    }
}
