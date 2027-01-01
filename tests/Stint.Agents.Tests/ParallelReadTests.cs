namespace Stint.Agents.Tests;

public class ParallelReadTests
{
    [Fact]
    public void Results_keep_the_order_of_the_items()
    {
        var items = Enumerable.Range(0, 1000).ToList();

        // The first items finish last.
        var results = ParallelRead.Map(items, i =>
        {
            if (i < 5)
                Thread.Sleep(20);
            return i * 2;
        });

        Assert.Equal(items.Select(i => i * 2), results);
        Assert.Empty(ParallelRead.Map(new List<int>(), i => i));
    }

    [Fact]
    public void Unreadable_paths_found_at_the_same_time_are_all_kept_once()
    {
        var unreadable = new UnreadablePaths();

        ParallelRead.Map(Enumerable.Range(0, 5000).ToList(), i =>
        {
            unreadable.AddFile($"p{i % 1000}", new IOException($"p{i % 1000:0000} is locked"));
            return i;
        });

        Assert.Equal(1000, unreadable.Files.Count);
        var lines = unreadable.TakeWarning()!.Split(Environment.NewLine);
        Assert.Equal(["  p0000 is locked", "  p0001 is locked"], lines[1..3]);
        Assert.Equal("  and 995 more.", lines[^1]);
    }
}
