namespace Stint.Core;

public static class PathUtil
{
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public static string UserHome => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The variable's value in this process, or null when it is unset or blank.</summary>
    public static string? FromEnvironment(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { } value && !string.IsNullOrWhiteSpace(value) ? value : null;

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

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
