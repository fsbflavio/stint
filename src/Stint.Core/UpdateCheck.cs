using System.Globalization;

namespace Stint.Core;

/// <summary>
/// Asks GitHub for the latest release at most once a day and says how to update when it is
/// newer than the running version. The result is cached in its own file rather than in
/// <c>stint.json</c>, so the user's config is not rewritten every day.
/// </summary>
public class UpdateCheck
{
    public const string Repository = "fsbflavio/stint";
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly string _cachePath;
    private readonly Version _current;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<Task<Version?>> _fetchLatest;
    private Version? _latest;
    private Task _pending = Task.CompletedTask;

    public UpdateCheck(string directory, Version current, Func<DateTimeOffset>? now = null,
                       Func<Task<Version?>>? fetchLatest = null)
    {
        _cachePath = Path.Combine(directory, "update-check");
        _current = Normalize(current);
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _fetchLatest = fetchLatest ?? (() => FetchLatestAsync(_current));
    }

    /// <summary>Starts the fetch in the background when the cached answer is a day old.</summary>
    public void Start()
    {
        var (checkedAt, latest) = ReadCache();
        _latest = latest;
        if (checkedAt is { } at && _now() - at < Interval)
            return;

        _pending = Task.Run(async () =>
        {
            Version? fetched = null;
            try { fetched = await _fetchLatest(); }
            catch { }
            // A failed check is recorded too, so an offline machine does not retry every run.
            _latest = fetched ?? _latest;
            WriteCache(_now(), _latest);
        });
    }

    /// <summary>The update message, waiting at most <paramref name="wait"/> for a fetch in flight.</summary>
    public string? Notice(TimeSpan wait)
    {
        try { _pending.Wait(wait); }
        catch { }
        return _latest is { } latest && latest > _current
            ? Message(latest, _current, OperatingSystem.IsWindows())
            : null;
    }

    public static string Message(Version latest, Version current, bool windows) =>
        $"stint {Normalize(latest)} is available (you have {Normalize(current)}). To update, run{(windows ? " in PowerShell" : "")}:"
        + Environment.NewLine + "  " + InstallCommand(windows);

    public static string InstallCommand(bool windows) => windows
        ? $"irm https://raw.githubusercontent.com/{Repository}/main/install.ps1 | iex"
        : $"curl -fsSL https://raw.githubusercontent.com/{Repository}/main/install.sh | sh";

    /// <summary>Assembly versions carry a fourth part that release tags do not; 0.4.0.0 must equal v0.4.0.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>
    /// Reads the tag from where the latest-release page redirects (…/releases/tag/v0.4.0). The
    /// REST API would say the same, but allows only 60 anonymous calls an hour per IP, which a
    /// shared office or VPN address runs out of.
    /// </summary>
    private static async Task<Version?> FetchLatestAsync(Version current)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"stint/{current}");
        using var response = await http.GetAsync($"https://github.com/{Repository}/releases/latest",
                                                 HttpCompletionOption.ResponseHeadersRead);
        var tag = response.Headers.Location?.OriginalString.Split('/').LastOrDefault();
        return Version.TryParse(tag?.TrimStart('v'), out var version) ? Normalize(version) : null;
    }

    private (DateTimeOffset? CheckedAt, Version? Latest) ReadCache()
    {
        try
        {
            var lines = File.ReadAllLines(_cachePath);
            var checkedAt = DateTimeOffset.TryParse(lines.ElementAtOrDefault(0), CultureInfo.InvariantCulture,
                                                    DateTimeStyles.RoundtripKind, out var at) ? at : (DateTimeOffset?)null;
            var latest = Version.TryParse(lines.ElementAtOrDefault(1), out var v) ? Normalize(v) : null;
            return (checkedAt, latest);
        }
        catch
        {
            return (null, null);
        }
    }

    private void WriteCache(DateTimeOffset checkedAt, Version? latest)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            var temp = _cachePath + ".tmp";
            File.WriteAllLines(temp, [checkedAt.ToString("O", CultureInfo.InvariantCulture), latest?.ToString() ?? ""]);
            File.Move(temp, _cachePath, overwrite: true);
        }
        catch { }
    }
}
