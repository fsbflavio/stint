using Stint.Core;

namespace Stint.Agents.Tests;

public class AgentRegistryTests
{
    private readonly AgentRegistry _registry = new([new ClaudeAdapter(), new CodexAdapter()]);

    [Fact]
    public void Scans_every_agent_and_profile_newest_first()
    {
        var sessions = _registry.ScanAll([Fixture.Pessoal, Fixture.Trabalho], null);

        Assert.Equal(7, sessions.Count);
        Assert.Contains(sessions, s => s is { Agent: "claude", Profile: "trabalho" });
        Assert.Contains(sessions, s => s is { Agent: "codex", Profile: "trabalho" });
        Assert.Equal(sessions.OrderByDescending(s => s.LastActivity), sessions);
    }

    [Fact]
    public void Profiles_sharing_a_home_are_scanned_once()
    {
        var alias = new AgentProfile("alias", Fixture.Pessoal.Env);

        var sessions = _registry.ScanAll([Fixture.Pessoal, alias], null);

        Assert.DoesNotContain(sessions, s => s.Profile == "alias");
        Assert.Equal(sessions.Count, sessions.DistinctBy(s => s.Id).Count());
    }
}
