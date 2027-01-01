using Stint.Cli;
using Stint.Core;

namespace Stint.Agents.Tests;

public sealed class StintAppTests : IDisposable
{
    private const string Session = "6f1c2a10-0000-4000-8000-000000000001";
    private const string Other = "6f1c2a10-0000-4000-8000-000000000002";

    private readonly string _home = Directory.CreateTempSubdirectory("stint-tests-").FullName;
    private readonly StintStore _store;
    private readonly StintApp _app;

    public StintAppTests()
    {
        _store = new StintStore(Path.Combine(_home, "stint"));
        var agents = new AgentRegistry([new ClaudeAdapter(Path.Combine(Fixture.Root, "claude-personal"))]);
        _app = new StintApp(TextWriter.Null, TextWriter.Null, _store, agents);
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact]
    public void Attach_that_finds_nothing_creates_no_config()
    {
        Assert.Equal(1, _app.Attach(["bogus"], "g"));
        Assert.False(Directory.Exists(_store.Directory));
    }

    [Fact]
    public void Attaching_a_session_already_in_the_group_leaves_the_config_as_written()
    {
        // Laid out by hand, unlike what Save writes.
        var config = $$"""{ "groups": [ { "name": "g", "sessions": [ { "agent": "claude", "id": "{{Session}}" } ] } ] }""";
        Directory.CreateDirectory(_store.Directory);
        File.WriteAllText(_store.ConfigPath, config);

        Assert.Equal(0, _app.Attach([Session], "g"));
        Assert.Equal(1, _app.Attach([Session, "bogus"], "g"));

        Assert.Equal(config, File.ReadAllText(_store.ConfigPath));
    }

    [Fact]
    public void Attach_saves_the_sessions_it_found_when_others_fail()
    {
        Assert.Equal(1, _app.Attach([Session, "bogus", Other, Session], "g"));

        Assert.Equal([Session, Other], _store.Load().GetGroup("g").Sessions.Select(s => s.Id));
    }
}
