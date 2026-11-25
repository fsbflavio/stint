namespace Stint.Agents.Tests;

public class CodexAdapterTests
{
    private readonly CodexAdapter _adapter = new();

    [Fact]
    public void Last_thread_name_in_index_wins()
    {
        var session = _adapter.ListSessions(@"E:\src\exemplo", Fixture.Pessoal).Single();

        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", session.Id);
        Assert.Equal("Check invoice template usage", session.Title);
        Assert.Equal(@"E:\src\exemplo", session.Cwd);
    }

    [Fact]
    public void Skips_internal_threads()
    {
        var ids = _adapter.ListSessions(null, Fixture.Pessoal).Select(s => s.Id);
        Assert.DoesNotContain("01a20e9d-1903-7481-abe3-5e907359bb0f", ids);
    }

    [Fact]
    public void Unnamed_thread_uses_first_typed_prompt()
    {
        var session = _adapter.ListSessions(@"E:\src\exemplo-wt1", Fixture.Pessoal).Single();
        Assert.StartsWith("there is an issue in the reports page.", session.Title);
        Assert.EndsWith("…", session.Title);
        Assert.Equal(80, session.Title!.Length);
    }

    [Fact]
    public void Scans_profile_home()
    {
        var session = _adapter.ListSessions(@"E:\src\exemplo", Fixture.Trabalho).Single();

        Assert.Equal("trabalho", session.Profile);
        Assert.Equal("planejar revisão do cálculo", session.Title);
    }

    [Fact]
    public void Finds_transcript_by_id()
    {
        var path = _adapter.GetTranscriptPath("01a20e9c-2588-70c3-9d42-1e0635209ae9", Fixture.Pessoal);
        Assert.EndsWith("rollout-2026-11-24T14-30-44-01a20e9c-2588-70c3-9d42-1e0635209ae9.jsonl", path);
    }

    [Fact]
    public void Builds_resume_spec()
    {
        var spec = _adapter.Resume("01a21438", @"E:\src\exemplo");
        Assert.Equal("codex", spec.FileName);
        Assert.Equal(["resume", "01a21438"], spec.Args);
        Assert.Equal(@"E:\src\exemplo", spec.Cwd);
    }
}
