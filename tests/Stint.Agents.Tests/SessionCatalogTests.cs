using Stint.Core;

namespace Stint.Agents.Tests;

public class SessionCatalogTests
{
    private readonly AgentRegistry _registry = new([new ClaudeAdapter(), new CodexAdapter()]);

    private static StintConfig Config(params SessionRecord[] attached)
    {
        var config = new StintConfig();
        config.Profiles.Clear();
        config.Profiles["personal"] = new ProfileConfig { Env = new(Fixture.Personal.Env) };
        config.Profiles["work"] = new ProfileConfig { Env = new(Fixture.Work.Env) };
        config.Groups.Add(new Group { Name = "exemplo", Sessions = [.. attached] });
        return config;
    }

    [Fact]
    public void Ids_come_from_file_names()
    {
        var claude = new ClaudeAdapter().ListSessionFiles(Fixture.Personal).Select(f => f.Id).Order();
        var codex = new CodexAdapter().ListSessionFiles(Fixture.Personal).Select(f => f.Id).Order();

        // The prompt-less Claude file and the Codex guardian thread are listed too: ids only.
        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002",
                      "6f1c2a10-0000-4000-8000-000000000003", "6f1c2a10-0000-4000-8000-000000000004"], claude);
        Assert.Equal(["01a20e9c-2588-70c3-9d42-1e0635209ae9", "01a20e9d-1903-7481-abe3-5e907359bb0f",
                      "01a21438-7cc7-7fa2-9a32-a4cd07e2370d"], codex);
    }

    [Fact]
    public void Resolves_a_unique_prefix_by_reading_that_session()
    {
        var resolved = new SessionCatalog(_registry, Config()).Resolve("01a21438");

        Assert.Equal("Check invoice template usage", resolved.Native?.Title);
        Assert.EndsWith("01a21438-7cc7-7fa2-9a32-a4cd07e2370d.jsonl", resolved.Live?.File.Path);
        Assert.Empty(resolved.Attachments);
    }

    [Fact]
    public void Ambiguous_prefix_is_rejected()
    {
        var error = Assert.Throws<StintException>(() => new SessionCatalog(_registry, Config()).Resolve("6f1c"));
        Assert.Contains("matches 5 sessions", error.Message);
    }

    [Fact]
    public void Prefix_unique_among_attached_but_shared_on_disk_is_rejected()
    {
        var attached = new SessionRecord { Agent = "claude", Id = "6f1c2a10-0000-4000-8000-000000000002" };
        var catalog = new SessionCatalog(_registry, Config(attached));

        Assert.Throws<StintException>(() => catalog.Resolve("6f1c"));
        Assert.Same(attached, catalog.Resolve("6f1c2a10-0000-4000-8000-000000000002").Attachments.Single().Session);
    }

    [Fact]
    public void Attached_session_without_transcript_still_resolves_and_counts_for_short_ids()
    {
        var gone = new SessionRecord { Agent = "claude", Id = "01a21438-7cc7-0000-0000-000000000000" };
        var catalog = new SessionCatalog(_registry, Config(gone));

        var resolved = catalog.Resolve("01a21438-7cc7-0");
        Assert.Null(resolved.Native);
        Assert.Same(gone, resolved.Attachments.Single().Session);
        Assert.Equal("01a21438-7cc7-7", catalog.ShortId("01a21438-7cc7-7fa2-9a32-a4cd07e2370d"));
    }

    [Fact]
    public void Reads_live_title_by_key()
    {
        var catalog = new SessionCatalog(_registry, Config());

        Assert.Equal("Frete PO-1234", catalog.Read(new SessionKey("claude", "6F1C2A10-0000-4000-8000-000000000002"))?.Title);
        Assert.Null(catalog.Read(new SessionKey("claude", "6f1c2a10-0000-4000-8000-000000000003")));
        Assert.Null(catalog.Read(new SessionKey("codex", "6f1c2a10-0000-4000-8000-000000000002")));
    }

    private const string Copied = "01a21438-7cc7-7fa2-9a32-a4cd07e2370d";

    /// <summary>The same Codex session in a and b. It went on in b, but a's file has the later date.</summary>
    private static ResolvedSession CopiedToTwoProfiles(TempHomes homes, AgentRegistry registry)
    {
        const string name = $"rollout-2026-11-25T16-39-36-{Copied}.jsonl";
        var rollout = Path.Combine(Fixture.Root, "codex-personal", "sessions", "2026", "11", "25", name);
        var a = homes.Copy(rollout, "codex-a", "sessions", "2026", "11", "25");
        var b = homes.Copy(rollout, "codex-b", "sessions", "2026", "11", "25");
        File.AppendAllText(b, """
            {"timestamp":"2026-11-27T12:00:00.000Z","type":"response_item","payload":{"type":"message","role":"user","content":[{"type":"input_text","text":"go on"}]}}

            """);
        File.SetLastWriteTimeUtc(a, new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(b, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
        return new SessionCatalog(registry, homes.Config).Resolve("01a21438");
    }

    [Fact]
    public void Same_session_in_two_profiles_is_refused_listing_the_newest_conversation_first()
    {
        using var homes = new TempHomes();
        var resolved = CopiedToTwoProfiles(homes, _registry);

        var error = Assert.Throws<StintException>(() => resolved.RequireSingleProfile("01a21438", "pick one"));

        var lines = error.Message.Split(Environment.NewLine);
        Assert.Equal("Session '01a21438' exists in 2 profiles; pick one:", lines[0]);
        Assert.StartsWith("  b: last message 2026-11-27", lines[1]);
        Assert.Contains("(newest)", lines[1]);
        Assert.StartsWith("  a: last message 2026-11-25", lines[2]);
        Assert.DoesNotContain("(newest)", lines[2]);
        Assert.All(lines[1..], l => Assert.EndsWith($"{Copied}.jsonl", l));
    }

    [Fact]
    public void Copy_can_be_chosen_by_profile()
    {
        using var homes = new TempHomes();
        var resolved = CopiedToTwoProfiles(homes, _registry);

        var chosen = resolved.RequireInProfile("01a21438", "A");
        Assert.Equal("a", chosen.Session.Profile);
        Assert.Contains("codex-a", chosen.File.Path);

        var error = Assert.Throws<StintException>(() => resolved.RequireInProfile("01a21438", "c"));
        Assert.Contains("is not in profile 'c'", error.Message);
    }

    [Fact]
    public void Identical_copies_are_not_told_apart_as_newest()
    {
        using var homes = new TempHomes();
        var transcript = Path.Combine(Fixture.Root, "codex-personal", "sessions", "2026", "11", "25", $"rollout-2026-11-25T16-39-36-{Copied}.jsonl");
        homes.Copy(transcript, "codex-a", "sessions");
        homes.Copy(transcript, "codex-b", "sessions");

        var resolved = new SessionCatalog(_registry, homes.Config).Resolve("01a21438");

        var error = Assert.Throws<StintException>(() => resolved.RequireSingleProfile("01a21438", "pick one"));
        Assert.DoesNotContain("(newest)", error.Message);
    }

    [Fact]
    public void Two_copies_in_one_profile_can_be_resumed()
    {
        using var homes = new TempHomes();
        const string name = "rollout-2026-11-25T16-39-36-01a21438-7cc7-7fa2-9a32-a4cd07e2370d.jsonl";
        var rollout = Path.Combine(Fixture.Root, "codex-personal", "sessions", "2026", "11", "25", name);
        homes.Copy(rollout, "codex-a", "sessions", "2026", "11", "25");
        homes.Copy(rollout, "codex-a", "archived_sessions");

        var resolved = new SessionCatalog(_registry, homes.Config).Resolve("01a21438");

        Assert.Equal(2, resolved.Copies.Count);
        Assert.Equal("a", resolved.RequireSingleProfile("01a21438", "").Session.Profile);
    }

    /// <summary>Profiles a and b, each with its own empty homes in a temporary folder.</summary>
    private sealed class TempHomes : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("stint-tests-").FullName;

        public StintConfig Config
        {
            get
            {
                var config = new StintConfig();
                config.Profiles.Clear();
                foreach (var name in new[] { "a", "b" })
                    config.Profiles[name] = new ProfileConfig
                    {
                        Env = new()
                        {
                            ["CLAUDE_CONFIG_DIR"] = Path.Combine(_root, $"claude-{name}"),
                            ["CODEX_HOME"] = Path.Combine(_root, $"codex-{name}"),
                        },
                    };
                return config;
            }
        }

        public string Copy(string file, params string[] folder)
        {
            var target = Directory.CreateDirectory(Path.Combine([_root, .. folder])).FullName;
            var copy = Path.Combine(target, Path.GetFileName(file));
            File.Copy(file, copy);
            return copy;
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Unknown_prefix_is_reported()
    {
        var error = Assert.Throws<StintException>(() => new SessionCatalog(_registry, Config()).Resolve("zzz"));
        Assert.Contains("No session id starts with 'zzz'", error.Message);
    }
}
