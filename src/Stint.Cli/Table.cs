namespace Stint.Cli;

internal static class Table
{
    /// <param name="notes">A line to show under each row, or null for none.</param>
    public static void Write(TextWriter output, string[] headers, IEnumerable<string[]> rows, int indent = 0,
                             IReadOnlyList<string?>? notes = null)
    {
        var pad = new string(' ', indent);
        var all = rows.ToList();
        var widths = headers.Select((h, i) => Math.Max(h.Length, all.Count == 0 ? 0 : all.Max(r => r[i].Length))).ToArray();

        output.WriteLine(pad + Format(headers, widths));
        output.WriteLine(pad + Format(widths.Select(w => new string('-', w)).ToArray(), widths));
        for (var i = 0; i < all.Count; i++)
        {
            output.WriteLine(pad + Format(all[i], widths));
            if (notes?[i] is { } note)
                output.WriteLine($"{pad}    {note}");
        }
    }

    private static string Format(string[] cells, int[] widths) =>
        string.Join("  ", cells.Select((c, i) => i == cells.Length - 1 ? c : c.PadRight(widths[i]))).TrimEnd();
}
