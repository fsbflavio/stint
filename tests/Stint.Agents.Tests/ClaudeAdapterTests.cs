namespace Stint.Agents.Tests;

public class ClaudeAdapterTests
{
    private readonly ClaudeAdapter _adapter = new();

    [Fact]
    public void Lists_sessions_under_cwd_including_subfolders()
    {
        var sessions = _adapter.ListSessions(@"E:\src\exemplo", Fixture.Pessoal).ToDictionary(s => s.Id);

        Assert.Equal(["6f1c2a10-0000-4000-8000-000000000001", "6f1c2a10-0000-4000-8000-000000000002"],
                     sessions.Keys.Order());
        Assert.Equal(@"E:\src\exemplo\api", sessions["6f1c2a10-0000-4000-8000-000000000002"].Cwd);
        Assert.All(sessions.Values, s => Assert.Equal("pessoal", s.Profile));
    }

    [Fact]
    public void Skips_subagent_transcripts_and_files_without_a_prompt()
    {
        var ids = _adapter.ListSessions(null, Fixture.Pessoal).Select(s => s.Id).ToList();

        Assert.DoesNotContain("6f1c2a10-0000-4000-8000-000000000003", ids);
        Assert.Equal(3, ids.Count);
    }

    [Fact]
    public void Latest_ai_title_wins_when_not_renamed()
    {
        var session = _adapter.ListSessions(@"E:\src\exemplo", Fixture.Pessoal)
                              .Single(s => s.Id.EndsWith("01"));
        Assert.Equal("Notificação de prazo vencido", session.Title);
    }

    [Fact]
    public void Custom_title_beats_ai_title()
    {
        var session = _adapter.ListSessions(@"E:\src\exemplo", Fixture.Pessoal)
                              .Single(s => s.Id.EndsWith("02"));
        Assert.Equal("Frete PO-1234", session.Title);
    }

    [Fact]
    public void Falls_back_to_first_prompt()
    {
        var session = _adapter.ListSessions(@"E:\src\outro", Fixture.Pessoal).Single();
        Assert.Equal("what are the last commits?", session.Title);
    }

    [Fact]
    public void Reads_session_with_truncated_last_line()
    {
        var session = _adapter.ListSessions(null, Fixture.Trabalho).Single();

        Assert.Equal("user-permissions-review", session.Title);
        Assert.Equal(@"E:\src\exemplo-wt1", session.Cwd);
        Assert.Equal("trabalho", session.Profile);
    }

    [Fact]
    public void Sibling_folder_with_common_prefix_is_not_under_cwd()
    {
        Assert.Empty(_adapter.ListSessions(@"E:\src\exemplo", Fixture.Trabalho));
    }

    [Fact]
    public void Finds_transcript_by_id()
    {
        var path = _adapter.GetTranscriptPath("6f1c2a10-0000-4000-8000-000000000004", Fixture.Pessoal);
        Assert.NotNull(path);
        Assert.EndsWith(@"E--src-outro\6f1c2a10-0000-4000-8000-000000000004.jsonl", path);
        Assert.Null(_adapter.GetTranscriptPath("missing", Fixture.Pessoal));
    }

    [Fact]
    public void Builds_launch_specs()
    {
        Assert.Equal(["--resume", "abc"], _adapter.Resume("abc", @"E:\src").Args);

        var start = _adapter.StartNew(@"E:\src", "leia o arquivo");
        Assert.NotNull(start.SessionId);
        Assert.Equal(["leia o arquivo", "--session-id", start.SessionId], start.Args);
    }

    [Fact]
    public void Readable_dir_comes_last_so_it_cannot_swallow_the_prompt()
    {
        var start = _adapter.StartNew(@"E:\src", "leia", @"C:\Users\x\.claude\projects\E--src");
        Assert.Equal(["leia", "--session-id", start.SessionId!, "--add-dir", @"C:\Users\x\.claude\projects\E--src"], start.Args);
    }

    [Theory]
    [InlineData(@"E:\src\stint", "E--src-stint")]
    [InlineData(@"C:\Users\me\Documents\notes\", "C--Users-me-Documents-notes")]
    public void Encodes_project_folder_like_claude(string cwd, string expected)
    {
        Assert.Equal(expected, ClaudeAdapter.EncodePrefix(cwd));
    }
}
