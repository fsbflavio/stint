namespace Stint.Core;

/// <summary>
/// Maps a linked worktree back to its main repository by reading the <c>.git</c> file,
/// so sessions in sibling worktree folders (e.g. <c>repo-wt1</c>) land in the repo's project.
/// A file read is enough here; spawning git per lookup would not be.
/// </summary>
public static class GitWorktree
{
    public static string? FindMainRepository(string dir)
    {
        for (var current = new DirectoryInfo(dir); current is not null; current = current.Parent)
        {
            var dotGit = Path.Combine(current.FullName, ".git");
            if (Directory.Exists(dotGit))
                return current.FullName;
            if (File.Exists(dotGit))
                return ResolveFromGitFile(current.FullName, dotGit);
        }
        return null;
    }

    private static string? ResolveFromGitFile(string worktree, string gitFile)
    {
        var line = File.ReadLines(gitFile).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.Ordinal));
        if (line is null)
            return null;

        var gitDir = line["gitdir:".Length..].Trim();
        if (!Path.IsPathRooted(gitDir))
            gitDir = Path.Combine(worktree, gitDir);
        gitDir = Path.GetFullPath(gitDir);

        var sep = Path.DirectorySeparatorChar;
        var index = gitDir.IndexOf($"{sep}.git{sep}worktrees{sep}", PathUtil.Comparison);
        return index > 0 ? gitDir[..index] : worktree;
    }
}
