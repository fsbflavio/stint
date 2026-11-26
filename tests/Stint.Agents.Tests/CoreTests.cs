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
    public void New_config_has_an_empty_default_profile()
    {
        var config = new StintConfig();
        Assert.Equal(AgentProfile.DefaultName, config.GetProfiles().Single().Name);
        Assert.Empty(config.GetProfile(null).Env);
        Assert.Throws<StintException>(() => config.GetProfile("trabalho"));
    }

    [Fact]
    public void Missing_config_is_created_with_defaults()
    {
        var store = new StintStore(Path.Combine(_temp, "new-home"));

        var config = store.Load();

        Assert.True(File.Exists(store.ConfigPath));
        Assert.Equal("default", config.GetProfiles().Single().Name);
        Assert.Empty(config.Projects);
        var json = File.ReadAllText(store.ConfigPath);
        Assert.Contains("\"default\": {", json);
        Assert.Contains("\"projects\": []", json);
    }

    [Fact]
    public void Default_profile_is_added_first_to_a_file_without_it()
    {
        var store = new StintStore(_temp);
        File.WriteAllText(store.ConfigPath, """
            { "profiles": { "pessoal": { "env": {} }, "work": { "env": { "CLAUDE_CONFIG_DIR": "C:\\x" } } }, "projects": [] }
            """);

        var config = store.Load();
        store.Save(config);

        Assert.Equal(["default", "pessoal", "work"], config.GetProfiles().Select(p => p.Name));
        Assert.Equal("default", config.GetProfile("DEFAULT").Name);
        Assert.Contains("\"default\": {", File.ReadAllText(store.ConfigPath));
    }

    [Fact]
    public void Existing_default_profile_keeps_its_position_and_env()
    {
        var store = new StintStore(_temp);
        File.WriteAllText(store.ConfigPath, """
            { "profiles": { "pessoal": { "env": {} }, "Default": { "env": { "CODEX_HOME": "C:\\c" } } } }
            """);

        var config = store.Load();

        Assert.Equal(["pessoal", "Default"], config.GetProfiles().Select(p => p.Name));
        Assert.Equal(@"C:\c", config.GetProfile("default").GetEnv("CODEX_HOME"));
    }
}
