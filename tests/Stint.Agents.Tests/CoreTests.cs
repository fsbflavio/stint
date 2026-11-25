using Stint.Core;

namespace Stint.Agents.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("stint-tests").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Fact]
    public void Linked_worktree_maps_to_main_repository()
    {
        var main = Directory.CreateDirectory(Path.Combine(_temp, "exemplo")).FullName;
        Directory.CreateDirectory(Path.Combine(main, ".git", "worktrees", "wt1"));
        var worktree = Directory.CreateDirectory(Path.Combine(_temp, "exemplo-wt1")).FullName;
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {main.Replace('\\', '/')}/.git/worktrees/wt1\n");
        var nested = Directory.CreateDirectory(Path.Combine(worktree, "src")).FullName;

        Assert.Equal(main, GitWorktree.FindMainRepository(nested));
        Assert.Equal(main, GitWorktree.FindMainRepository(main));

        var config = new StintConfig { Projects = [new Project { Name = "exemplo", Path = main }] };
        Assert.Equal("exemplo", config.FindProjectContaining(nested)?.Name);
    }

    [Fact]
    public void Deepest_project_wins()
    {
        var config = new StintConfig
        {
            Projects =
            [
                new Project { Name = "mono", Path = @"E:\src" },
                new Project { Name = "app", Path = @"E:\src\app" },
            ],
        };

        Assert.Equal("app", config.FindProjectContaining(@"E:\src\app\web")?.Name);
        Assert.Equal("mono", config.FindProjectContaining(@"E:\src\application")?.Name);
    }

    [Fact]
    public void Store_round_trips_config_shape()
    {
        var store = new StintStore(_temp);
        var config = new StintConfig();
        config.Profiles["trabalho"] = new ProfileConfig { Env = { ["CODEX_HOME"] = @"C:\Users\x\.codex-work" } };
        config.Projects.Add(new Project
        {
            Name = "exemplo", Path = @"C:\src\exemplo", DefaultProfile = "trabalho",
            Sessions = [new SessionRecord { Agent = "claude", Id = "abc", Profile = "trabalho", Title = "Notificação", Cwd = @"C:\src\exemplo-wt1", Open = true }],
        });

        store.Save(config);
        var json = File.ReadAllText(store.ConfigPath);
        var loaded = store.Load();

        Assert.Contains("\"defaultProfile\": \"trabalho\"", json);
        Assert.Contains("\"handoffFrom\": null", json);
        Assert.Contains("Notificação", json);
        Assert.Equal(@"C:\Users\x\.codex-work", loaded.GetProfile("TRABALHO").GetEnv("CODEX_HOME"));
        Assert.True(loaded.Projects.Single().Sessions.Single().Open);
    }

    [Fact]
    public void Without_profiles_a_default_one_is_used()
    {
        var config = new StintConfig();
        Assert.Equal(AgentProfile.DefaultName, config.GetProfiles().Single().Name);
        Assert.Same(AgentProfile.Default, config.GetProfile(null));
        Assert.Throws<StintException>(() => config.GetProfile("trabalho"));
    }
}
