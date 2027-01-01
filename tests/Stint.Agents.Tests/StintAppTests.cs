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

    private string Search(string text, SearchScope? scope)
    {
        var output = new StringWriter();
        var agents = new AgentRegistry([new CopilotAdapter(Path.Combine(Fixture.Root, "copilot-personal"))]);
        Assert.Equal(0, new StintApp(output, TextWriter.Null, _store, agents).Search(text, all: true, scope));
        return output.ToString();
    }

    [Fact]
    public void Text_search_shows_what_was_said_under_the_session()
    {
        const string id = "c0a1e001-0000-4000-8000-000000000001";
        Assert.Equal($"No sessions match 'before applying'. Try --text.{Environment.NewLine}", Search("before applying", null));

        var lines = Search("before applying", SearchScope.Conversation).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(4, lines.Length);
        Assert.StartsWith(id, lines[2]);
        Assert.Equal("    copilot: Invoice.cs:42 sums the lines before applying the discount.", lines[3]);
        Assert.Equal($"No sessions match 'before applying'.{Environment.NewLine}", Search("before applying", SearchScope.User));
    }

    [Fact]
    public void Text_search_finds_tool_output_only_when_asked()
    {
        Assert.StartsWith("No sessions match", Search("Permission denied", SearchScope.Conversation));
        Assert.Contains("    tool output: Permission denied", Search("Permission denied", SearchScope.WithToolResults));
    }

    [Fact]
    public void Text_search_shows_no_line_for_a_match_in_the_title()
    {
        var lines = Search("invoice copilot", SearchScope.Conversation).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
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
