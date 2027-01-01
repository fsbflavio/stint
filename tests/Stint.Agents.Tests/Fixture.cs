using System.Text.RegularExpressions;
using Stint.Core;

namespace Stint.Agents.Tests;

/// <summary>
/// Agent homes recorded on Windows, in folders under <c>E:\src</c>. Elsewhere that is not an
/// absolute path, so the tests get a copy where it is <c>/src</c>, as the agents would write it.
/// </summary>
internal static partial class Fixture
{
    public static string Root { get; } = OperatingSystem.IsWindows() ? Recorded : CopyWithUnixPaths();

    private static string Recorded => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    /// <summary>A folder the recorded sessions ran in: <c>Folder("exemplo")</c> is <c>E:\src\exemplo</c>.</summary>
    public static string Folder(params string[] names) =>
        Path.Combine([OperatingSystem.IsWindows() ? @"E:\src" : "/src", .. names]);

    /// <summary>The name Claude gives the project folder of <see cref="Folder"/>.</summary>
    public static string ClaudeProject(string name) => (OperatingSystem.IsWindows() ? "E--src-" : "-src-") + name;

    private static string CopyWithUnixPaths()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "FixturesUnix");
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
        foreach (var file in Directory.EnumerateFiles(Recorded, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(root, Path.GetRelativePath(Recorded, file).Replace("E--src-", "-src-"));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var (path, separator) = Path.GetExtension(file) == ".jsonl" ? (JsonPath(), @"\\") : (PlainPath(), @"\");
            File.WriteAllText(target, path.Replace(File.ReadAllText(file), m => m.Value["E:".Length..].Replace(separator, "/")));
        }
        return root;
    }

    [GeneratedRegex(@"E:(\\\\[\w.-]+)+")]
    private static partial Regex JsonPath();

    [GeneratedRegex(@"E:(\\[\w.-]+)+")]
    private static partial Regex PlainPath();

    public static AgentProfile Personal { get; } = new("personal", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-personal"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-personal"),
        ["COPILOT_HOME"] = Path.Combine(Root, "copilot-personal"),
    });

    public static AgentProfile Work { get; } = new("work", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-work"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-work"),
        ["COPILOT_HOME"] = Path.Combine(Root, "copilot-work"),
    });
}
