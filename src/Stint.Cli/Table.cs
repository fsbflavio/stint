namespace Stint.Cli;

internal static class Table
{
    public static void Write(TextWriter output, string[] headers, IEnumerable<string[]> rows)
    {
        var all = rows.ToList();
        var widths = headers.Select((h, i) => Math.Max(h.Length, all.Count == 0 ? 0 : all.Max(r => r[i].Length))).ToArray();

        output.WriteLine(Format(headers, widths));
        output.WriteLine(Format(widths.Select(w => new string('-', w)).ToArray(), widths));
        foreach (var row in all)
            output.WriteLine(Format(row, widths));
    }

    public static string Clip(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "…";

    private static string Format(string[] cells, int[] widths) =>
        string.Join("  ", cells.Select((c, i) => i == cells.Length - 1 ? c : c.PadRight(widths[i]))).TrimEnd();
}
