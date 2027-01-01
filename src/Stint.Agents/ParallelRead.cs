using System.Collections.Concurrent;

namespace Stint.Agents;

internal static class ParallelRead
{
    /// <summary>
    /// Reads every item on all cores, keeping the order. Workers take one item at a time, because
    /// transcripts run from a few KB to many MB and a fixed split would leave most cores idle.
    /// </summary>
    public static TResult[] Map<T, TResult>(IReadOnlyList<T> items, Func<T, TResult> read)
    {
        var results = new TResult[items.Count];
        if (items.Count > 0)
            Parallel.ForEach(Partitioner.Create(0, items.Count, rangeSize: 1),
                             range => results[range.Item1] = read(items[range.Item1]));
        return results;
    }
}
