using Stint.Core;

namespace Stint.Agents.Tests;

public class SessionCatalogTests
{
    private readonly AgentRegistry _registry = new([new ClaudeAdapter(), new CodexAdapter()]);

    private static StintConfig Config(params SessionRecord[] attached)
    {
        var config = new StintConfig();
        config.Profiles.Clear();
        config.Profiles["pessoal"] = new ProfileConfig { Env = new(Fixture.Pessoal.Env) };
        config.Profiles["trabalho"] = new ProfileConfig { Env = new(Fixture.Trabalho.Env) };
        config.Groups.Add(new Group { Name = "exemplo", Sessions = [.. attached] });
        return config;
    }

    [Fact]
    public void Ids_come_from_file_names()
    {
        var claude = new ClaudeAdapter().ListSessionFiles(Fixture.Pessoal).Select(f => f.Id).Order();
        var codex = new CodexAdapter().ListSessionFiles(Fixture.Pessoal).Select(f => f.Id).Order();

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

    [Fact]
    public void Unknown_prefix_is_reported()
    {
        var error = Assert.Throws<StintException>(() => new SessionCatalog(_registry, Config()).Resolve("zzz"));
        Assert.Contains("No session id starts with 'zzz'", error.Message);
    }
}
