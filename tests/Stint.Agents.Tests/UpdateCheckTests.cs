using Stint.Core;

namespace Stint.Agents.Tests;

public sealed class UpdateCheckTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("stint-tests").FullName;
    private readonly DateTimeOffset _now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private int _fetches;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private UpdateCheck Check(string current, string? remote) =>
        new(_temp, Version.Parse(current), () => _now, () =>
        {
            _fetches++;
            return Task.FromResult(remote is null ? null : Version.Parse(remote));
        });

    private void Cache(DateTimeOffset at, string latest) =>
        File.WriteAllLines(Path.Combine(_temp, "update-check"), [at.ToString("O"), latest]);

    [Fact]
    public void Fresh_cache_with_newer_release_gives_notice_without_fetching()
    {
        Cache(_now.AddHours(-1), "0.5.0");
        var check = Check("0.4.0.0", "9.9.9");
        check.Start();

        var notice = check.Notice(TimeSpan.FromSeconds(1));
        Assert.Equal(0, _fetches);
        Assert.NotNull(notice);
        Assert.StartsWith("stint 0.5.0 is available (you have 0.4.0).", notice);
        Assert.Contains(UpdateCheck.InstallCommand(OperatingSystem.IsWindows()), notice);
    }

    [Fact]
    public void Same_version_gives_no_notice()
    {
        Cache(_now.AddHours(-1), "0.4.0");
        var check = Check("0.4.0.0", null);
        check.Start();
        Assert.Null(check.Notice(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Stale_cache_fetches_and_records_the_result()
    {
        Cache(_now.AddDays(-2), "0.4.0");
        var check = Check("0.4.0", "0.6.1");
        check.Start();

        Assert.StartsWith("stint 0.6.1 is available", check.Notice(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, _fetches);

        var again = Check("0.4.0", "0.7.0");
        again.Start();
        Assert.StartsWith("stint 0.6.1 is available", again.Notice(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, _fetches);
    }

    [Fact]
    public void Failed_fetch_keeps_previous_answer_and_waits_a_day()
    {
        Cache(_now.AddDays(-2), "0.5.0");
        var check = new UpdateCheck(_temp, Version.Parse("0.4.0"), () => _now, () =>
        {
            _fetches++;
            throw new HttpRequestException("offline");
        });
        check.Start();
        Assert.StartsWith("stint 0.5.0 is available", check.Notice(TimeSpan.FromSeconds(5)));

        var again = Check("0.4.0", "0.9.0");
        again.Start();
        again.Notice(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _fetches);
    }

    [Fact]
    public void Corrupt_cache_counts_as_stale()
    {
        File.WriteAllText(Path.Combine(_temp, "update-check"), "garbage");
        var check = Check("0.4.0", "0.4.1");
        check.Start();
        Assert.StartsWith("stint 0.4.1 is available", check.Notice(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Install_command_matches_the_platform()
    {
        Assert.Equal("irm https://raw.githubusercontent.com/fsbflavio/stint/main/install.ps1 | iex",
                     UpdateCheck.InstallCommand(windows: true));
        Assert.Equal("curl -fsSL https://raw.githubusercontent.com/fsbflavio/stint/main/install.sh | sh",
                     UpdateCheck.InstallCommand(windows: false));
        Assert.Contains("in PowerShell", UpdateCheck.Message(new(0, 5, 0), new(0, 4, 0), windows: true));
        Assert.DoesNotContain("PowerShell", UpdateCheck.Message(new(0, 5, 0), new(0, 4, 0), windows: false));
    }
}
