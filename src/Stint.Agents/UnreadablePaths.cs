namespace Stint.Agents;

/// <summary>
/// Files and folders the adapters had to skip, so the user can be told that sessions may be
/// missing. Sessions are read in parallel, so adding is locked. A path that is simply gone is not one: an agent may delete a session mid-listing.
/// </summary>
public class UnreadablePaths
{
    private const int MaxListed = 5;

    private readonly HashSet<string> _files = [];
    private readonly HashSet<string> _folders = [];
    private readonly List<string> _pending = [];

    public IReadOnlySet<string> Files => _files;
    public IReadOnlySet<string> Folders => _folders;

    public void AddFile(string path, Exception error) => Add(_files, path, error);
    public void AddFolder(string path, Exception error) => Add(_folders, path, error);

    private void Add(HashSet<string> paths, string path, Exception error)
    {
        if (error is FileNotFoundException or DirectoryNotFoundException)
            return;
        lock (_pending)
        {
            if (paths.Add(path))
                _pending.Add(error.Message);
        }
    }

    /// <summary>A warning about the paths added since the last call, or null when there are none.</summary>
    public string? TakeWarning()
    {
        if (_pending.Count == 0)
            return null;

        _pending.Sort(StringComparer.OrdinalIgnoreCase);
        List<string> lines = ["Warning: some sessions may be missing or incomplete, as these could not be read:"];
        lines.AddRange(_pending.Take(MaxListed).Select(message => $"  {message}"));
        if (_pending.Count > MaxListed)
            lines.Add($"  and {_pending.Count - MaxListed} more.");
        _pending.Clear();
        return string.Join(Environment.NewLine, lines);
    }
}
