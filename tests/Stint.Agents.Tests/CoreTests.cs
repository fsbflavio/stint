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

        Assert.Equal("exemplo", StintConfig.DefaultGroupName(nested));
        Assert.Equal("exemplo", StintConfig.DefaultGroupName(main));
    }

    [Fact]
    public void Default_group_outside_git_is_the_folder_name()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_temp, "notes")).FullName;
        Assert.Equal("notes", StintConfig.DefaultGroupName(folder + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Groups_are_found_and_created_without_case()
    {
        var config = new StintConfig();
        var group = config.GetOrAddGroup("dont-forget");

        Assert.Same(group, config.GetOrAddGroup("DONT-FORGET"));
        Assert.Same(group, config.GetGroup("Dont-Forget"));
        Assert.Throws<StintException>(() => config.GetGroup("ideas"));
        Assert.True(group.Attach(new SessionRecord { Agent = "claude", Id = "abc" }));
        Assert.False(group.Attach(new SessionRecord { Agent = "Claude", Id = "ABC" }));
    }

    [Fact]
    public void Store_round_trips_config_shape()
    {
        var store = new StintStore(_temp);
        var config = new StintConfig();
        config.Profiles["trabalho"] = new ProfileConfig { Env = { ["CODEX_HOME"] = @"C:\Users\x\.codex-work" } };
        config.Groups.Add(new Group { Name = "notificação", Sessions = [new SessionRecord { Agent = "claude", Id = "abc" }] });

        store.Save(config);
        var json = File.ReadAllText(store.ConfigPath);
        var loaded = store.Load();

        Assert.Contains("\"groups\": [", json);
        Assert.DoesNotContain("\"projects\"", json);
        Assert.Contains("\"handoffFrom\": null", json);
        Assert.Contains("notificação", json);
        Assert.DoesNotContain("\"key\"", json);
        Assert.Equal(@"C:\Users\x\.codex-work", loaded.GetProfile("TRABALHO").GetEnv("CODEX_HOME"));
        Assert.Equal("abc", loaded.Groups.Single().Sessions.Single().Id);
    }

    [Fact]
    public void Older_files_load_projects_as_groups_and_drop_old_fields()
    {
        var store = new StintStore(_temp);
        File.WriteAllText(store.ConfigPath, """
            { "projects": [ { "name": "p", "path": "C:\\p", "sessions": [
              { "agent": "claude", "id": "abc", "profile": "default", "title": "old", "cwd": "C:\\p", "open": false } ] } ] }
            """);

        store.Save(store.Load());
        var json = File.ReadAllText(store.ConfigPath);

        Assert.Contains("\"name\": \"p\"", json);
        Assert.Contains("\"id\": \"abc\"", json);
        Assert.DoesNotContain("\"projects\"", json);
        Assert.DoesNotContain("\"path\"", json);
        Assert.DoesNotContain("\"title\"", json);
        Assert.DoesNotContain("\"open\"", json);
        Assert.DoesNotContain("\"profile\"", json);
        Assert.DoesNotContain("\"cwd\"", json);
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
    public void Ids_are_shortened_to_eight_chars_when_unique()
    {
        var prefixes = IdPrefix.Shortest(["1c610603-f99f-4f3d-9a07-8dbea6e4e831", "00fb4aa8-e0a8-40de-b722-197cee316189"]);

        Assert.Equal("1c610603", prefixes["1c610603-f99f-4f3d-9a07-8dbea6e4e831"]);
        Assert.Equal("00fb4aa8", prefixes["00fb4aa8-e0a8-40de-b722-197cee316189"]);
    }

    [Fact]
    public void Time_ordered_ids_grow_until_unique()
    {
        string[] ids =
        [
            "01a20e9c-2588-70c3-9d42-1e0635209ae9",
            "01a20e9c-2591-7481-abe3-5e907359bb0f",
            "01a20e9d-1903-7481-abe3-5e907359bb0f",
        ];

        var prefixes = IdPrefix.Shortest(ids);

        Assert.Equal("01a20e9c-258", prefixes[ids[0]]);
        Assert.Equal("01a20e9c-259", prefixes[ids[1]]);
        Assert.Equal("01a20e9d", prefixes[ids[2]]);
        Assert.All(ids, id => Assert.Single(ids, other => other.StartsWith(prefixes[id], StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Same_id_from_two_sources_is_not_a_collision()
    {
        var prefixes = IdPrefix.Shortest(["abcdef0123456789", "ABCDEF0123456789"]);
        Assert.Equal("abcdef01", prefixes.Values.Single());
    }

    [Fact]
    public void Missing_config_is_created_with_defaults()
    {
        var store = new StintStore(Path.Combine(_temp, "new-home"));

        var config = store.Load();

        Assert.True(File.Exists(store.ConfigPath));
        Assert.Equal("default", config.GetProfiles().Single().Name);
        Assert.Empty(config.Groups);
        var json = File.ReadAllText(store.ConfigPath);
        Assert.Contains("\"default\": {", json);
        Assert.Contains("\"groups\": []", json);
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
        Assert.Equal(@"C:\c", config.GetProfile("default").GetEnv("codex_home"));
    }
}
