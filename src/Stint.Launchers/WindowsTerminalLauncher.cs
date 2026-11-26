using System.Diagnostics;
using Stint.Core;

namespace Stint.Launchers;

/// <summary>
/// Opens every tab with a single <c>wt.exe</c> call. wt has no per-tab environment switch and
/// tabs may inherit the environment of an already running Terminal, so each tab starts
/// <c>stint exec</c>, which applies the profile variables and runs the agent in the same console.
/// </summary>
/// <param name="shimCommand">Command line that runs stint, e.g. its apphost path.</param>
/// <param name="newWindow">false adds the tabs to the most recent Terminal window.</param>
public class WindowsTerminalLauncher(IReadOnlyList<string> shimCommand, bool newWindow = true) : ITerminalLauncher
{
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

    private IEnumerable<string> TabArguments(TerminalTab tab)
    {
        string[] head = ["new-tab", "--title", tab.Title, "--suppressApplicationTitle", "-d", tab.Spec.Cwd, .. shimCommand, "exec"];
        var env = tab.Env.SelectMany(e => new[] { "--env", $"{e.Key}={e.Value}" });
        return [.. head, .. env, "--cwd", tab.Spec.Cwd, "--", tab.Spec.FileName, .. tab.Spec.Args];
    }

    /// <summary>wt treats a bare ';' anywhere in its command line as a subcommand separator.</summary>
    private static string Escape(string value) => value.Replace(";", "\\;");
}
