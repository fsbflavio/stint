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
        var args = new List<string> { "-w", newWindow ? "new" : "0" };
        var first = true;
        foreach (var tab in tabs)
        {
            if (!first)
                args.Add(";");
            first = false;

            args.AddRange(["new-tab", "--title", Escape(tab.Title), "--suppressApplicationTitle",
                           "-d", tab.Spec.Cwd]);
            args.AddRange(shimCommand);
            args.Add("exec");
            foreach (var (key, value) in tab.Env)
                args.AddRange(["--env", Escape($"{key}={value}")]);
            args.AddRange(["--cwd", tab.Spec.Cwd, "--", tab.Spec.FileName]);
            args.AddRange(tab.Spec.Args.Select(Escape));
        }
        return first ? [] : args;
    }

    /// <summary>wt treats a bare ';' anywhere in its command line as a subcommand separator.</summary>
    private static string Escape(string value) => value.Replace(";", "\\;");
}
