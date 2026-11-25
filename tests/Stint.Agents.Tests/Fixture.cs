using Stint.Core;

namespace Stint.Agents.Tests;

internal static class Fixture
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static AgentProfile Pessoal { get; } = new("pessoal", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-pessoal"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-pessoal"),
    });

    public static AgentProfile Trabalho { get; } = new("trabalho", new Dictionary<string, string>
    {
        ["CLAUDE_CONFIG_DIR"] = Path.Combine(Root, "claude-trabalho"),
        ["CODEX_HOME"] = Path.Combine(Root, "codex-trabalho"),
    });
}
