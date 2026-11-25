namespace Stint.Core;

public static class PathUtil
{
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public static string UserHome => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return full == Path.GetPathRoot(full) ? full : Path.TrimEndingDirectorySeparator(full);
    }

    public static bool AreSame(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), Comparison);

    public static bool IsSameOrUnder(string path, string root)
    {
        var p = Normalize(path);
        var r = Normalize(root);
        if (p.Equals(r, Comparison))
            return true;
        if (!Path.EndsInDirectorySeparator(r))
            r += Path.DirectorySeparatorChar;
        return p.StartsWith(r, Comparison);
    }
}
