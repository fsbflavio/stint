using System.Diagnostics;
using Stint.Core;

namespace Stint.Launchers;

/// <summary>
/// Opens every tab with a single <c>wt.exe</c> call. Each tab runs PowerShell, so the user's
/// <c>$PROFILE</c> loads as in any new Terminal tab and the prompt stays after the agent exits.
/// wt has no per-tab environment switch, so that PowerShell sets the profile variables itself;
/// they then also apply to anything started again from the same tab.
/// </summary>
/// <param name="terminal">wt.exe to run; see <see cref="FindTerminal"/>.</param>
/// <param name="shell">PowerShell executable; see <see cref="FindPowerShell"/>.</param>
/// <param name="window">wt window to add the tabs to, created when no window has that name;
/// see <see cref="WindowName"/> and <see cref="MostRecentWindow"/>.</param>
public class WindowsTerminalLauncher(string terminal, string shell, string window) : ITerminalLauncher
{
    public const string MostRecentWindow = "0";

    /// <summary>PowerShell 7 when installed, otherwise the Windows PowerShell every Windows has.</summary>
    public static string FindPowerShell() => ProcessRunner.ResolveExecutable("pwsh") ?? "powershell.exe";

    /// <summary>
    /// Each Terminal package installs its own wt.exe alias; the bare <c>wt.exe</c> on PATH is
    /// whichever one is enabled under App execution aliases, so it is not used.
    /// </summary>
    public static string FindTerminal(string channel)
    {
        var family = channel.ToLowerInvariant() switch
        {
            "stable" => "Microsoft.WindowsTerminal_8wekyb3d8bbwe",
            "preview" => "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe",
            _ => throw new StintException($"Unknown terminal '{channel}' in stint.json; use 'stable' or 'preview'."),
        };
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                 "Microsoft", "WindowsApps", family, "wt.exe");
        return File.Exists(alias) ? alias : throw new StintException($"Windows Terminal {channel} is not installed ({alias} not found).");
    }

    /// <summary>
    /// The window, and with Terminal Preview the workspace, a project's tabs go to. wt reads a
    /// number as a window id and gives "new", "last" and names starting with '_' (like
    /// "_quake") special meanings, so such project names get a prefix.
    /// </summary>
    public static string WindowName(string project) =>
        int.TryParse(project, out _) || project.StartsWith('_')
        || project.Equals("new", StringComparison.OrdinalIgnoreCase) || project.Equals("last", StringComparison.OrdinalIgnoreCase)
            ? "stint-" + project
            : project;

    public void Open(IEnumerable<TerminalTab> tabs)
    {
        var args = BuildArguments(tabs);
        if (args.Count == 0)
            return;

        var psi = new ProcessStartInfo(terminal) { UseShellExecute = false };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        using var _ = Process.Start(psi) ?? throw new StintException("Could not start wt.exe.");
    }

    public List<string> BuildArguments(IEnumerable<TerminalTab> tabs)
    {
        var perTab = tabs.Select(tab => TabArguments(tab).Select(Escape)).ToList();
        if (perTab.Count == 0)
            return [];

        var args = new List<string> { "-w", Escape(window) };
        for (var i = 0; i < perTab.Count; i++)
        {
            if (i > 0)
                args.Add(";");
            args.AddRange(perTab[i]);
        }
        return args;
    }

    private IEnumerable<string> TabArguments(TerminalTab tab) =>
        ["new-tab", "--title", tab.Title, "-d", tab.Spec.Cwd,
         shell, "-NoLogo", "-NoExit", "-Command", Script(tab)];

    /// <summary>
    /// <c>$env:K = 'v'; &amp; 'agent' 'arg' ...</c>. Every value is a single-quoted literal, so
    /// paths and first messages need no escaping beyond doubling quotes.
    /// </summary>
    internal static string Script(TerminalTab tab)
    {
        var env = tab.Env.Select(e => $"$env:{e.Key} = {Quote(e.Value)}; ");
        var command = string.Join(' ', new[] { tab.Spec.FileName }.Concat(tab.Spec.Args).Select(Quote));
        return string.Concat(env) + "& " + command;
    }

    /// <summary>PowerShell also treats typographic single quotes as quote characters.</summary>
    private static string Quote(string value)
    {
        foreach (var quote in "'‘’‚‛")
            value = value.Replace(quote.ToString(), new string(quote, 2));
        return $"'{value}'";
    }

    /// <summary>wt treats a bare ';' anywhere in its command line as a subcommand separator.</summary>
    private static string Escape(string value) => value.Replace(";", "\\;");
}
