using Stint.Core;

namespace Stint.Agents.Tests;

public class CopilotAdapterTests
{
    private const string Typed = "c0a1e001-0000-4000-8000-000000000001";
    private const string Resumed = "c0a1e001-0000-4000-8000-000000000002";
    private const string Empty = "c0a1e001-0000-4000-8000-000000000003";

    private readonly CopilotAdapter _adapter = new();

    [Fact]
    public void Title_is_the_session_name_first_line()
    {
        var session = _adapter.ListSessions(Fixture.Folder("exemplo"), Fixture.Personal).Single(s => s.Id == Typed);

        Assert.Equal("copilot", session.Agent);
        Assert.Equal("personal", session.Profile);
        Assert.Equal("Fix \"Invoice\" discount", session.Title);
        Assert.Equal(Fixture.Folder("exemplo"), session.Cwd);
    }

    [Theory]
    [InlineData("name: Configure Oracle Testcontainers", "Configure Oracle Testcontainers")]
    [InlineData("name: 'it''s quoted'", "it's quoted")]
    [InlineData("client_name: github/cli", null)]
    public void Reads_name_from_workspace(string line, string? expected)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, $"id: x\n{line}\nuser_named: false\n");
            Assert.Equal(expected, CopilotAdapter.ReadName(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Folder_is_where_the_session_was_last_resumed()
    {
        var session = _adapter.ListSessions(Fixture.Folder("exemplo-wt1"), Fixture.Personal).Single();

        Assert.Equal(Resumed, session.Id);
        // Its workspace.yaml has no name, so the first typed prompt stands in.
        Assert.Equal("planejar revisão do cálculo de comissão", session.Title);
        Assert.Empty(_adapter.ListSessions(Fixture.Folder("outro"), Fixture.Personal));
    }

    [Fact]
    public void Session_without_a_prompt_is_untitled()
    {
        var session = _adapter.ListSessions(null, Fixture.Personal).Single(s => s.Id == Empty);
        Assert.Null(session.Title);
    }

    [Fact]
    public void Folders_without_events_are_not_sessions()
    {
        var ids = _adapter.ListSessionFiles(Fixture.Personal).Select(f => f.Id).Order();
        Assert.Equal([Typed, Resumed, Empty], ids);
    }

    [Fact]
    public void Reads_a_session_from_its_file()
    {
        var file = _adapter.ListSessionFiles(Fixture.Personal).Single(f => f.Id == Resumed);
        Assert.Equal(Fixture.Folder("exemplo-wt1"), _adapter.ReadSession(file, Fixture.Personal)?.Cwd);
    }

    [Fact]
    public void Missing_home_has_no_sessions()
    {
        Assert.Empty(_adapter.ListSessionFiles(Fixture.Work));
        Assert.Empty(_adapter.ListSessions(null, Fixture.Work));
    }

    [Fact]
    public void Transcript_leaves_out_subagent_and_copilot_messages()
    {
        var file = _adapter.ListSessionFiles(Fixture.Personal).Single(f => f.Id == Typed);

        var entries = _adapter.ReadTranscript(file).Select(e => (e.Role, e.Text)).ToList();

        Assert.Equal(
        [
            (TranscriptRole.User, "the invoice total ignores the discount, find where it is computed"),
            (TranscriptRole.Assistant, "I'll search for the total computation."),
            (TranscriptRole.ToolCall, $"grep: {Fixture.Folder("exemplo")}"),
            (TranscriptRole.ToolResult, @"src\Billing\Invoice.cs:42: public decimal InvoiceTotal()"),
            (TranscriptRole.ToolResult, "Permission denied"),
            (TranscriptRole.Assistant, "Invoice.cs:42 sums the lines before applying the discount."),
            (TranscriptRole.User, "fix it"),
        ], entries);
    }

    [Fact]
    public void Listing_writes_nothing_to_copilots_folder()
    {
        var home = Fixture.Personal.Env["COPILOT_HOME"];
        var before = Snapshot(home);

        foreach (var file in _adapter.ListSessionFiles(Fixture.Personal))
        {
            _adapter.ReadSession(file, Fixture.Personal);
            _ = _adapter.ReadTranscript(file).ToList();
        }
        _ = _adapter.ListSessions(null, Fixture.Personal).ToList();

        Assert.Equal(before, Snapshot(home));
    }

    private static List<string> Snapshot(string root) =>
        Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
                 .Order()
                 .Select(p => $"{p}|{File.GetLastWriteTimeUtc(p):O}")
                 .ToList();

    [Fact]
    public void Builds_resume_spec()
    {
        var spec = _adapter.Resume(Typed, Fixture.Folder("exemplo"));
        Assert.Equal("copilot", spec.FileName);
        Assert.Equal(["--resume", Typed], spec.Args);
        Assert.Equal(Fixture.Folder("exemplo"), spec.Cwd);
    }

    [Fact]
    public void New_session_gets_its_id_up_front()
    {
        var spec = _adapter.StartNew(Fixture.Folder("exemplo"), "continue the task", @"C:\handoffs");

        Assert.NotNull(spec.SessionId);
        Assert.Equal(["--session-id", spec.SessionId!, "--add-dir", @"C:\handoffs", "-i", "continue the task"], spec.Args);
    }

    [Fact]
    public void Profile_sets_copilot_home()
    {
        var registry = AgentRegistry.CreateDefault();

        var home = registry.Homes([Fixture.Personal]).Single(h => h.Adapter.Name == "copilot");

        Assert.Equal("COPILOT_HOME", home.Adapter.HomeVariable);
        Assert.Equal(Fixture.Personal.Env["COPILOT_HOME"], home.Path);
    }
}
