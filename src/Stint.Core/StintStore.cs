using System.Text.Encodings.Web;
using System.Text.Json;

namespace Stint.Core;

/// <summary>
/// Persists <see cref="StintConfig"/> and the last <c>stint sessions</c> listing under
/// <c>STINT_HOME</c> (default <c>~/.stint</c>). Writes go through a temp file and a
/// rename so a crash never leaves a truncated config.
/// </summary>
public class StintStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Directory { get; } = directory;
    public string ConfigPath => Path.Combine(Directory, "stint.json");
    private string LastListingPath => Path.Combine(Directory, "last-sessions.json");

    public static StintStore CreateDefault() =>
        new(Environment.GetEnvironmentVariable("STINT_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(PathUtil.UserHome, ".stint"));

    public StintConfig Load()
    {
        if (!File.Exists(ConfigPath))
        {
            var created = new StintConfig();
            Save(created);
            return created;
        }

        var config = Read<StintConfig>(ConfigPath) ?? new StintConfig();
        config.EnsureDefaultProfile();
        return config;
    }

    public void Save(StintConfig config) => Write(ConfigPath, config);

    public IReadOnlyList<NativeSession> LoadLastListing() => Read<List<NativeSession>>(LastListingPath) ?? [];

    public void SaveLastListing(IReadOnlyList<NativeSession> sessions) => Write(LastListingPath, sessions);

    private static T? Read<T>(string path)
    {
        if (!File.Exists(path))
            return default;
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, Json);
        }
        catch (JsonException ex)
        {
            throw new StintException($"Could not parse {path}: {ex.Message}");
        }
    }

    private void Write<T>(string path, T value)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
            JsonSerializer.Serialize(stream, value, Json);
        File.Move(temp, path, overwrite: true);
    }
}
