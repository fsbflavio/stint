namespace Stint.Core;

public enum SearchScope
{
    /// <summary>Messages of both sides and tool calls, but not what the tools returned: mostly
    /// file contents, which would match almost anything.</summary>
    Conversation,
    /// <summary>Only what the user typed.</summary>
    User,
    /// <summary><see cref="Conversation"/> plus tool results.</summary>
    WithToolResults,
}

/// <param name="Best">The entry with the most of the words, the earliest on a tie. Null when
/// every word was already in the session's fields, so the row itself shows why it matched.</param>
public record TextMatch(TranscriptEntry? Best, string? Snippet);

/// <summary>Finds sessions by what was said in them.</summary>
public static class TextSearch
{
    private const int SnippetLength = 120;
    private const int SnippetLead = 40;

    /// <summary>
    /// Matches when each word is in one of <paramref name="fields"/> or anywhere in the
    /// conversation. Case and accents are ignored on both sides: people leave them out when typing.
    /// </summary>
    /// <param name="entries">Only read when the fields do not have every word.</param>
    public static TextMatch? Find(IReadOnlyList<string> words, IEnumerable<string?> fields,
                                  IEnumerable<TranscriptEntry> entries, SearchScope scope)
    {
        words = words.Select(Comparable).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var comparableFields = fields.OfType<string>().Select(Comparable).ToList();
        var missing = words.Where(w => !comparableFields.Any(f => Has(f, w))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (missing.Count == 0)
            return new TextMatch(null, null);

        TranscriptEntry? best = null;
        List<string> bestWords = [];
        foreach (var entry in entries)
        {
            if (!InScope(entry.Role, scope))
                continue;
            var text = Comparable(entry.Text);
            var found = words.Where(w => Has(text, w)).ToList();
            missing.ExceptWith(found);
            if (found.Count > bestWords.Count)
                (best, bestWords) = (entry, found);
            if (bestWords.Count == words.Count)
                break;
        }
        return missing.Count == 0 ? new TextMatch(best, Snippet(best!.Text, bestWords)) : null;
    }

    private static string Comparable(string text) => Text.WithoutAccents(Text.Compose(text));

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static bool InScope(TranscriptRole role, SearchScope scope) => scope switch
    {
        SearchScope.User => role is TranscriptRole.User,
        SearchScope.Conversation => role is not TranscriptRole.ToolResult,
        _ => true,
    };

    /// <summary>One line around the first of the words. Control characters go, as tool output can
    /// hold escape codes that would change the user's terminal. Accents stay as written.</summary>
    /// <param name="words">Without accents.</param>
    private static string Snippet(string text, IReadOnlyList<string> words)
    {
        text = Text.Compose(text);
        var first = FirstOf(words, text);
        // Only the part around the word is cleaned: an entry can be megabytes long.
        var from = Math.Max(0, first - SnippetLength);
        var around = text.Substring(from, Math.Min(text.Length - from, SnippetLength * 4));
        var line = string.Join(' ', new string(around.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
                                        .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        var start = Math.Max(0, FirstOf(words, line) - SnippetLead);
        if (start > 0 && char.IsLowSurrogate(line[start]))
            start++;
        var end = Math.Min(line.Length, start + SnippetLength);
        if (end < line.Length && char.IsLowSurrogate(line[end]))
            end--;
        return (start > 0 || from > 0 ? "…" : "") + line[start..end].Trim()
             + (end < line.Length || from + around.Length < text.Length ? "…" : "");
    }

    private static int FirstOf(IReadOnlyList<string> words, string composed)
    {
        var text = Text.WithoutAccents(composed);
        return words.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
    }
}
