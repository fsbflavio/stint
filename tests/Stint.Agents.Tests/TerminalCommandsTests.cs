using Stint.Core;
using Stint.Launchers;

namespace Stint.Agents.Tests;

public class TerminalCommandsTests
{
    private static Func<string, string?> Env(params (string Key, string Value)[] vars) =>
        key => vars.FirstOrDefault(v => v.Key == key).Value;

    [Fact]
    public void Splits_words_and_quotes_without_escapes()
    {
        Assert.Equal(["sh", "-c", "stint resume {id}; exec \"$SHELL\"", @"C:\a b\x", "ab"],
                     TerminalCommands.Split("""  sh -c 'stint resume {id}; exec "$SHELL"'  "C:\a b\x" a'b'  """));
    }

    [Fact]
    public void Unclosed_quote_is_rejected()
    {
        Assert.Throws<StintException>(() => TerminalCommands.Split("tmux new-window 'stint"));
    }

    [Fact]
    public void Placeholders_are_replaced_after_splitting()
    {
        Assert.Equal(["wt", "-d", "/src/it's here; x", "stint", "resume", "6f1c"],
                     TerminalCommands.Expand("wt -d {cwd} stint resume {id}", "6f1c", "/src/it's here; x"));
    }

    [Fact]
    public void Empty_command_is_rejected()
    {
        Assert.Throws<StintException>(() => TerminalCommands.Expand("  ", "6f1c", "/src"));
    }

    [Fact]
    public void Every_built_in_resumes_the_session_in_its_folder()
    {
        Assert.Equal(["wt", "tmux", "wezterm"], TerminalCommands.BuiltIn.Keys);
        Assert.All(TerminalCommands.BuiltIn.Values, command =>
        {
            var args = TerminalCommands.Expand(command, "6f1c", "/src/app");
            Assert.Contains("/src/app", args);
            Assert.Contains("stint resume 6f1c", string.Join(' ', args));
        });
    }

    [Fact]
    public void Config_entries_override_and_add_to_the_built_ins()
    {
        var config = new StintConfig { Terminals = { ["WT"] = "wt -w new nt stint resume {id}", ["kitty"] = "kitty @ launch stint resume {id}" } };

        Assert.Equal(("wt", "wt -w new nt stint resume {id}"), TerminalCommands.Resolve(config, "wt"));
        Assert.Equal("kitty @ launch stint resume {id}", TerminalCommands.Resolve(config, "Kitty").Command);
    }

    [Fact]
    public void Unknown_terminal_lists_the_known_ones()
    {
        var config = new StintConfig { Terminals = { ["kitty"] = "kitty @ launch stint resume {id}" } };

        var error = Assert.Throws<StintException>(() => TerminalCommands.Resolve(config, "preview"));
        Assert.Contains("Known: wt, tmux, wezterm, kitty.", error.Message);
    }

    [Fact]
    public void Command_without_id_is_rejected()
    {
        var config = new StintConfig { Terminals = { ["tmux"] = "tmux new-window" } };

        var error = Assert.Throws<StintException>(() => TerminalCommands.Resolve(config, "tmux"));
        Assert.Contains("stint resume {id}", error.Message);
    }

    [Fact]
    public void Configured_terminal_wins_over_the_guess()
    {
        var config = new StintConfig { Terminal = "wezterm" };

        Assert.Equal("wezterm", TerminalCommands.Resolve(config, null, Env(("TMUX", "/tmp/tmux-1000/default")), windows: true).Name);
    }

    [Theory]
    [InlineData("/tmp/tmux-1000/default", "WezTerm", true, "tmux")]
    [InlineData(null, "WezTerm", false, "wezterm")]
    [InlineData(null, "iTerm.app", true, "wt")]
    [InlineData(null, null, false, null)]
    public void Guesses_from_the_environment(string? tmux, string? termProgram, bool windows, string? expected)
    {
        var env = Env(("TMUX", tmux!), ("TERM_PROGRAM", termProgram!));
        Assert.Equal(expected, TerminalCommands.Guess(env, windows));
    }

    [Fact]
    public void No_terminal_found_points_at_with_and_ids()
    {
        var error = Assert.Throws<StintException>(() => TerminalCommands.Resolve(new StintConfig(), null, Env(), windows: false));
        Assert.Contains("--with", error.Message);
        Assert.Contains("--ids", error.Message);
    }
}
