namespace Stint.Agents.Tests;

public class CodexAdapterTests
{
    private readonly CodexAdapter _adapter = new();

    [Fact]
    public void Last_thread_name_in_index_wins()
    {
        var session = _adapter.ListSessions(Fixture.Folder("exemplo"), Fixture.Personal).Single();

        Assert.Equal("01a21438-7cc7-7fa2-9a32-a4cd07e2370d", session.Id);
        Assert.Equal("Check invoice template usage", session.Title);
        Assert.Equal(Fixture.Folder("exemplo"), session.Cwd);
    }

    [Fact]
    public void Skips_internal_threads()
    {
        var ids = _adapter.ListSessions(null, Fixture.Personal).Select(s => s.Id);
        Assert.DoesNotContain("01a20e9d-1903-7481-abe3-5e907359bb0f", ids);
    }

    [Fact]
    public void Unnamed_thread_uses_first_typed_prompt()
    {
        var session = _adapter.ListSessions(Fixture.Folder("exemplo-wt1"), Fixture.Personal).Single();
        Assert.StartsWith("there is an issue in the reports page.", session.Title);
        Assert.EndsWith("…", session.Title);
        Assert.InRange(session.Title!.Length, 70, 80);
    }

    [Fact]
    public void Scans_profile_home()
    {
        var session = _adapter.ListSessions(Fixture.Folder("exemplo"), Fixture.Work).Single();

        Assert.Equal("work", session.Profile);
        Assert.Equal("planejar revisão do cálculo", session.Title);
    }

    [Fact]
    public void Builds_resume_spec()
    {
        var spec = _adapter.Resume("01a21438", Fixture.Folder("exemplo"));
        Assert.Equal("codex", spec.FileName);
        Assert.Equal(["resume", "01a21438"], spec.Args);
        Assert.Equal(Fixture.Folder("exemplo"), spec.Cwd);
    }
}
