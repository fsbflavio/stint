using System.Text;
using Stint.Core;

namespace Stint.Launchers;

/// <summary>
/// Opens sessions in a terminal by running a command line once per session, from
/// <c>terminals</c> in stint.json or a built-in one. The command runs <c>stint resume {id}</c>
/// in a new tab, so stint sets the folder and the profile's variables there itself and knows
/// nothing about any terminal.
/// </summary>
public static class TerminalCommands
{
    /// <summary>
    /// Long enough for a call that only hands a tab to a running terminal (<c>wt</c>,
    /// <c>tmux</c>, <c>wezterm cli</c>), so tabs open in order; a terminal that keeps
    /// running until its window closes is left running.
    /// </summary>
    private static readonly TimeSpan HandOffTimeout = TimeSpan.FromSeconds(5);

    public static IReadOnlyDictionary<string, string> BuiltIn { get; } = CreateBuiltIn();

    /// <summary>The tab stays at a shell prompt when the agent exits, like a tab opened by hand.</summary>
    private static Dictionary<string, string> CreateBuiltIn()
    {
        var resume = OperatingSystem.IsWindows()
            ? $"{(ProcessRunner.ResolveExecutable("pwsh") is null ? "powershell" : "pwsh")} -NoLogo -NoExit -Command stint resume {{id}}"
            : "sh -c 'stint resume {id}; exec \"${SHELL:-sh}\"'";
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["wt"] = $"wt -w 0 new-tab -d {{cwd}} {resume}",
            ["tmux"] = $"tmux new-window -c {{cwd}} {resume}",
            ["wezterm"] = $"wezterm cli spawn --cwd {{cwd}} -- {resume}",
        };
    }

    /// <param name="name">From <c>--with</c>; otherwise stint.json's <c>terminal</c>, otherwise a
    /// guess from the environment.</param>
    public static (string Name, string Command) Resolve(StintConfig config, string? name) =>
        Resolve(config, name, Environment.GetEnvironmentVariable, OperatingSystem.IsWindows());

    internal static (string Name, string Command) Resolve(StintConfig config, string? name,
                                                          Func<string, string?> env, bool windows)
    {
        name ??= config.Terminal ?? Guess(env, windows)
            ?? throw new StintException("No terminal to open sessions in: pass --with <name> or set \"terminal\" in stint.json. " +
                                        $"{Known(config)} 'stint open <group> --ids' prints the ids for a script of your own.");
        if (!config.Terminals.TryGetValue(name, out var command) && !BuiltIn.TryGetValue(name, out command))
            throw new StintException($"Terminal '{name}' is not defined. {Known(config)}");
        // The tab has to run 'stint resume {id}': only stint knows the session's folder and profile.
        if (!command.Contains("{id}"))
            throw new StintException($"Terminal '{name}' in stint.json has no {{id}}; it should run 'stint resume {{id}}'.");
        return (name, command);
    }

    internal static string? Guess(Func<string, string?> env, bool windows) =>
        !string.IsNullOrEmpty(env("TMUX")) ? "tmux"
        : env("TERM_PROGRAM") == "WezTerm" ? "wezterm"
        : windows ? "wt"
        : null;

    private static string Known(StintConfig config) =>
        $"Known: {string.Join(", ", BuiltIn.Keys.Concat(config.Terminals.Keys).Distinct(StringComparer.OrdinalIgnoreCase))}.";

    public static void Open(string command, IEnumerable<NativeSession> sessions)
    {
        foreach (var session in sessions)
        {
            var args = Expand(command, session.Id, session.Cwd);
            var exitCode = ProcessRunner.RunBriefly(
                new LaunchSpec(args[0], [.. args.Skip(1)], Environment.CurrentDirectory), HandOffTimeout);
            if (exitCode is not (null or 0))
                throw new StintException($"'{args[0]}' failed with exit code {exitCode} for session {session.Id}.");
        }
    }

    /// <summary>
    /// Placeholders are replaced after splitting, so a folder with spaces or quotes stays one
    /// argument. Inside a quoted shell script only <c>{id}</c> is safe: ids are plain hex.
    /// </summary>
    internal static List<string> Expand(string command, string id, string cwd)
    {
        var args = Split(command).Select(a => a.Replace("{id}", id).Replace("{cwd}", cwd)).ToList();
        return args.Count > 0 ? args : throw new StintException("A terminal command in stint.json is empty.");
    }

    /// <summary>
    /// Words and '...' or "..." quotes, without escapes or variables: the arguments are started
    /// directly, never through a shell. PowerShell would wait for <c>wt</c> to close its window.
    /// </summary>
    internal static List<string> Split(string command)
    {
        var args = new List<string>();
        var word = new StringBuilder();
        var inWord = false;
        char? quote = null;
        foreach (var c in command)
        {
            if (quote is not null)
            {
                if (c == quote)
                    quote = null;
                else
                    word.Append(c);
            }
            else if (c is '\'' or '"')
            {
                quote = c;
                inWord = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (inWord)
                    args.Add(word.ToString());
                word.Clear();
                inWord = false;
            }
            else
            {
                word.Append(c);
                inWord = true;
            }
        }
        if (quote is not null)
            throw new StintException($"Unclosed {quote} in terminal command: {command}");
        if (inWord)
            args.Add(word.ToString());
        return args;
    }
}
