namespace Stint.Agents;

/// <summary>
/// Lists agent folders, recording those that cannot be read instead of failing. Recursion is
/// done here because <see cref="EnumerationOptions.IgnoreInaccessible"/> does not say what it skipped.
/// </summary>
internal static class Folders
{
    public static string[] Directories(string root, UnreadablePaths? unreadable) =>
        List(root, unreadable, Directory.GetDirectories);

    public static string[] Files(string root, string pattern, UnreadablePaths? unreadable) =>
        List(root, unreadable, folder => Directory.GetFiles(folder, pattern));

    public static IEnumerable<string> FilesRecursive(string root, string pattern, UnreadablePaths? unreadable) =>
        Files(root, pattern, unreadable)
            .Concat(Directories(root, unreadable).SelectMany(dir => FilesRecursive(dir, pattern, unreadable)));

    private static string[] List(string folder, UnreadablePaths? unreadable, Func<string, string[]> list)
    {
        try { return list(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unreadable?.AddFolder(folder, ex);
            return [];
        }
    }
}
