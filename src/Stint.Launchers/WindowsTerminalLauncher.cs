using System.Diagnostics;
using Stint.Core;

namespace Stint.Launchers;

/// <summary>
/// Opens every tab with a single <c>wt.exe</c> call. Each tab runs PowerShell, so the user's
/// <c>$PROFILE</c> loads as in any new Terminal tab and the prompt stays after the agent exits.
/// wt has no per-tab environment switch, so that PowerShell sets the profile variables itself;
/// they then also apply to anything started again from the same tab.
/// </summary>
/// <param name="shell">PowerShell executable; see <see cref="FindPowerShell"/>.</param>
/// <param name="newWindow">false adds the tabs to the most recent Terminal window.</param>
public class WindowsTerminalLauncher(string shell, bool newWindow = true) : ITerminalLauncher
{
    /// <summary>PowerShell 7 when installed, otherwise the Windows PowerShell every Windows has.</summary>
    public static string FindPowerShell() => ProcessRunner.ResolveExecutable("pwsh") ?? "powershell.exe";

    public void Open(IEnumerable<TerminalTab> tabs)
    {
        var args = BuildArguments(tabs);
        if (args.Count == 0)
            return;

        var psi = new ProcessStartInfo("wt.exe") { UseShellExecute = false };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        using var _ = Process.Start(psi) ?? throw new StintException("Could not start wt.exe.");
    }

    public List<string> BuildArguments(IEnumerable<TerminalTab> tabs)
    {
        var perTab = tabs.Select(tab => TabArguments(tab).Select(Escape)).ToList();
        if (perTab.Count == 0)
            return [];

        var args = new List<string> { "-w", newWindow ? "new" : "0" };
        for (var i = 0; i < perTab.Count; i++)
        {
            if (i > 0)
                args.Add(";");
            args.AddRange(perTab[i]);
        }
        return args;
    }

    private IEnumerable<string> TabArguments(TerminalTab tab) =>
        ["new-tab", "--title", tab.Title, "--suppressApplicationTitle", "-d", tab.Spec.Cwd,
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
