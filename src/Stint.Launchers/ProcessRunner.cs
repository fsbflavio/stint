using System.Diagnostics;
using Stint.Core;

namespace Stint.Launchers;

/// <summary>Runs an agent in the current console, with extra environment variables.</summary>
public static class ProcessRunner
{
    public static int Run(LaunchSpec spec, IReadOnlyDictionary<string, string> env)
    {
        var psi = CreateStartInfo(spec);
        foreach (var (key, value) in env)
            psi.Environment[key] = value;

        // The agent owns Ctrl+C; stint only waits for it to finish.
        ConsoleCancelEventHandler ignore = (_, e) => e.Cancel = true;
        Console.CancelKeyPress += ignore;
        try
        {
            using var process = Process.Start(psi)
                ?? throw new StintException($"Could not start {spec.FileName}.");
            process.WaitForExit();
            return process.ExitCode;
        }
        finally
        {
            Console.CancelKeyPress -= ignore;
        }
    }

    private static ProcessStartInfo CreateStartInfo(LaunchSpec spec)
    {
        var exe = ResolveExecutable(spec.FileName)
            ?? throw new StintException($"'{spec.FileName}' was not found on PATH.");

        var psi = new ProcessStartInfo { UseShellExecute = false, WorkingDirectory = spec.Cwd };
        var ext = Path.GetExtension(exe);
        if (ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(exe);
        }
        else if (ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = "pwsh";
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(exe);
        }
        else
        {
            psi.FileName = exe;
        }

        foreach (var arg in spec.Args)
            psi.ArgumentList.Add(arg);
        return psi;
    }

    /// <summary>
    /// npm-installed CLIs are often <c>.cmd</c> shims, which CreateProcess will not find
    /// from a bare name, so PATH is searched with PATHEXT explicitly.
    /// </summary>
    public static string? ResolveExecutable(string name)
    {
        if (Path.IsPathRooted(name))
            return File.Exists(name) ? name : null;

        string[] extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [""];
        if (OperatingSystem.IsWindows() && Path.HasExtension(name))
            extensions = ["", .. extensions];

        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in dirs)
        foreach (var ext in extensions)
        {
            var candidate = Path.Combine(dir.Trim('"'), name + ext);
            if (File.Exists(candidate))
                return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            var ps1 = dirs.Select(d => Path.Combine(d.Trim('"'), name + ".ps1")).FirstOrDefault(File.Exists);
            if (ps1 is not null)
                return ps1;
        }
        return null;
    }
}
