using System.Globalization;
using System.Text;

namespace Stint.Core;

public static class Text
{
    public static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..(maxLength - 1)].TrimEnd() + "…";

    /// <summary>How every time is shown to the user, in listings and exports alike.</summary>
    public static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    /// <summary>Accents stored as separate characters, as some systems do, joined to their letters.</summary>
    public static string Compose(string text)
    {
        if (!text.AsSpan().ContainsAnyInRange('\u0300', '\u036f'))
            return text;
        try { return text.Normalize(NormalizationForm.FormC); }
        // Half of a surrogate pair, such as an emoji cut by Truncate, cannot be normalized.
        catch (ArgumentException) { return text; }
    }

    /// <summary>
    /// Latin letters without their accents, for comparing. One character for each of
    /// <paramref name="composed"/>, so a position found here is the same one there. Other scripts
    /// are left alone: in Russian, for example, й is a different letter from и.
    /// </summary>
    /// <param name="composed">From <see cref="Compose"/>.</param>
    public static string WithoutAccents(string composed) =>
        composed.AsSpan().ContainsAnyInRange(LatinStart, LatinExtendedEnd)
            ? string.Create(composed.Length, composed, (result, text) =>
            {
                for (var i = 0; i < text.Length; i++)
                    result[i] = text[i] is >= LatinStart and <= LatinExtendedEnd ? BaseLetters[text[i] - LatinStart] : text[i];
            })
            : composed;

    private const char LatinStart = '\u00c0';
    private const char LatinEnd = '\u024f';
    private const char LatinExtendedStart = '\u1e00';
    private const char LatinExtendedEnd = '\u1eff';

    private static readonly char[] BaseLetters =
        Enumerable.Range(LatinStart, LatinExtendedEnd - LatinStart + 1).Select(c => BaseLetter((char)c)).ToArray();

    private static char BaseLetter(char c)
    {
        if (c is > LatinEnd and < LatinExtendedStart)
            return c;
        var parts = c.ToString().Normalize(NormalizationForm.FormD);
        return parts.Skip(1).All(p => char.GetUnicodeCategory(p) == UnicodeCategory.NonSpacingMark) ? parts[0] : c;
    }
}
