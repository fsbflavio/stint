using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Stint.Core;

/// <summary>
/// Persists <see cref="StintConfig"/> as <c>stint.json</c> under <c>STINT_HOME</c> (default
/// <c>~/.stint</c>). Writes go through a temp file and a rename so a crash never leaves a
/// truncated config. A missing file reads as the defaults and is only created by a command that
/// changes something, so listing sessions never writes.
/// </summary>
public class StintStore(string directory)
{
    private static readonly JsonTypeInfo<StintConfig> Json = new StintJsonContext(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    }).StintConfig;

    public string Directory { get; } = directory;
    public string ConfigPath => Path.Combine(Directory, "stint.json");

    public static StintStore CreateDefault() =>
        new(Environment.GetEnvironmentVariable("STINT_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(PathUtil.UserHome, ".stint"));

    public StintConfig Load()
    {
        StintConfig? config = null;
        if (File.Exists(ConfigPath))
        {
            try
            {
                using var stream = File.OpenRead(ConfigPath);
                config = JsonSerializer.Deserialize<StintConfig>(stream, Json);
            }
            catch (JsonException ex)
            {
                throw new StintException($"Could not parse {ConfigPath}: {ex.Message}");
            }
        }

        config ??= new StintConfig();
        config.EnsureDefaultProfile();
        return config;
    }

    public void Save(StintConfig config)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var temp = ConfigPath + ".tmp";
        using (var stream = File.Create(temp))
            JsonSerializer.Serialize(stream, config, Json);
        File.Move(temp, ConfigPath, overwrite: true);
    }
}

/// <summary>Generated serialization, so the Native AOT build needs no reflection.</summary>
[JsonSerializable(typeof(StintConfig))]
internal partial class StintJsonContext : JsonSerializerContext;
