using System.Diagnostics;
using Stint.Core;
using Stint.Launchers;

namespace Stint.Agents.Tests;

/// <summary>Runs what the other tests only compare as text. Each test passes at once on Windows.</summary>
public sealed class UnixLaunchTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("stint-tests-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Fact]
    public void Executables_are_found_on_path_by_their_exact_name()
    {
        if (OperatingSystem.IsWindows())
            return;

        Assert.EndsWith("/sh", ProcessRunner.ResolveExecutable("sh"));
        Assert.Null(ProcessRunner.ResolveExecutable("stint-no-such-command"));
    }

    [Fact]
    public void Terminal_command_runs_for_each_session_and_its_failure_is_reported()
    {
        if (OperatingSystem.IsWindows())
            return;
        var log = Path.Combine(_temp, "log");
        NativeSession[] sessions = [Session("aaaa", "/src/it's here"), Session("bbbb", "/src/b")];

        TerminalCommands.Open($$"""sh -c 'echo "$1 $2" >> "$0"' {{log}} {id} {cwd}""", sessions);

        Assert.Equal(["aaaa /src/it's here", "bbbb /src/b"], File.ReadAllLines(log));
        var error = Assert.Throws<StintException>(() => TerminalCommands.Open("sh -c 'exit 3' {id}", sessions));
        Assert.Contains("exit code 3 for session aaaa", error.Message);
    }

    [Theory]
    [InlineData("tmux")]
    [InlineData("wezterm")]
    public void Built_in_resumes_and_then_leaves_a_shell(string terminal)
    {
        if (OperatingSystem.IsWindows())
            return;
        var stint = Script("stint", "echo \"stint $*\"");
        var shell = Script("my shell", "echo shell");
        var args = TerminalCommands.Expand(TerminalCommands.BuiltIn[terminal], "6f1c", "/src/app");

        // What the terminal runs in the new tab, without needing the terminal itself.
        var inTab = args[args.IndexOf("sh")..];
        var start = new ProcessStartInfo(inTab[0], inTab[1..]) { RedirectStandardOutput = true };
        start.Environment["PATH"] = $"{Path.GetDirectoryName(stint)}:{Environment.GetEnvironmentVariable("PATH")}";
        start.Environment["SHELL"] = shell;
        using var process = Process.Start(start)!;

        Assert.Equal("stint resume 6f1c\nshell\n", process.StandardOutput.ReadToEnd());
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static NativeSession Session(string id, string cwd) => new("claude", id, "default", null, cwd, DateTimeOffset.Now);

    private string Script(string name, string body)
    {
        var path = Path.Combine(_temp, name);
        File.WriteAllText(path, $"#!/bin/sh\n{body}\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }
}
