using Stint.Core;

namespace Stint.Agents.Tests;

internal static class Fixture
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static AgentProfile Personal { get; } = new("personal", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-personal"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-personal"),
        ["COPILOT_HOME"] = Path.Combine(Root, "copilot-personal"),
    });

    public static AgentProfile Work { get; } = new("work", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-work"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-work"),
        ["COPILOT_HOME"] = Path.Combine(Root, "copilot-work"),
    });
}
