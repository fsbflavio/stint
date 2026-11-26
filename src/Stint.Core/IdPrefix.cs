namespace Stint.Core;

/// <summary>
/// Abbreviates ids the way git abbreviates hashes. Codex ids are time-ordered UUIDv7, so
/// sessions started within about a minute share their first 8 characters and a fixed-length
/// prefix would be ambiguous.
/// </summary>
public static class IdPrefix
{
    public const int MinLength = 8;

    /// <returns>For each distinct id, its shortest prefix (at least <paramref name="minLength"/>)
    /// that no other id starts with.</returns>
    public static Dictionary<string, string> Shortest(IEnumerable<string> ids, int minLength = MinLength)
    {
        var sorted = ids.Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                        .ToList();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < sorted.Count; i++)
        {
            var shared = Math.Max(i > 0 ? CommonLength(sorted[i], sorted[i - 1]) : 0,
                                  i < sorted.Count - 1 ? CommonLength(sorted[i], sorted[i + 1]) : 0);
            var length = Math.Min(sorted[i].Length, Math.Max(minLength, shared + 1));
            result[sorted[i]] = sorted[i][..length];
        }
        return result;
    }

    private static int CommonLength(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n]))
            n++;
        return n;
    }
}
