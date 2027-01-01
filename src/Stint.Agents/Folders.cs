namespace Stint.Agents;

/// <summary>Enumerates agent folders, leaving out those the user has no permission to read.</summary>
internal static class Folders
{
    public static IEnumerable<string> Directories(string root) =>
        Directory.EnumerateDirectories(root, "*", Options(recursive: false));

    public static IEnumerable<string> Files(string root, string pattern, bool recursive = false) =>
        Directory.EnumerateFiles(root, pattern, Options(recursive));

    private static EnumerationOptions Options(bool recursive) => new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = recursive,
        // The default leaves out hidden and system entries, which would drop sessions silently.
        AttributesToSkip = 0,
    };
}
