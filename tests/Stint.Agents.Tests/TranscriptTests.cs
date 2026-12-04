using Stint.Core;

namespace Stint.Agents.Tests;

public class TranscriptTests
{
    private static SessionFile ClaudeFile(string id) => new ClaudeAdapter().ListSessionFiles(Fixture.Personal).Single(f => f.Id.EndsWith(id));
    private static SessionFile CodexFile(string id) => new CodexAdapter().ListSessionFiles(Fixture.Personal).Single(f => f.Id.StartsWith(id));

    [Fact]
    public void Claude_transcript_keeps_conversation_and_tools_but_not_meta_records()
    {
        var entries = new ClaudeAdapter().ReadTranscript(ClaudeFile("01")).ToList();

        Assert.Equal([TranscriptRole.User, TranscriptRole.Assistant, TranscriptRole.ToolResult], entries.Select(e => e.Role));
        Assert.Contains("relatório de notificações", entries[0].Text);
        Assert.Equal("Ok.", entries[1].Text);
        Assert.Equal("(PowerShell completed with no output)", entries[2].Text);
        Assert.DoesNotContain(entries, e => e.Text.StartsWith("Caveat"));
    }

    [Fact]
    public void Codex_transcript_skips_injected_context()
    {
        var entries = new CodexAdapter().ReadTranscript(CodexFile("01a21438")).ToList();

        Assert.Equal("check which html templates for invoices use the logo image", Assert.Single(entries).Text);
    }

    [Fact]
    public void Tool_calls_show_their_most_telling_argument()
    {
        using var bash = System.Text.Json.JsonDocument.Parse("""{"description":"run tests","command":"dotnet   test\n--nologo"}""");
        using var edit = System.Text.Json.JsonDocument.Parse("""{"file_path":"src/App.cs","old_string":"a"}""");
        using var other = System.Text.Json.JsonDocument.Parse("""{"cell_id":"g3:57"}""");

        Assert.Equal("Bash: dotnet test --nologo", Jsonl.ToolCall("Bash", bash.RootElement));
        Assert.Equal("Edit: src/App.cs", Jsonl.ToolCall("Edit", edit.RootElement));
        Assert.Equal("""wait: {"cell_id":"g3:57"}""", Jsonl.ToolCall("wait", other.RootElement));
    }

    [Fact]
    public void Markdown_groups_by_speaker_and_cuts_tool_results()
    {
        var source = new NativeSession("codex", "abc", "default", "Frete", @"E:\src", DateTimeOffset.Now);
        var result = string.Join("\n", Enumerable.Range(1, 25).Select(i => $"line {i}"));
        TranscriptEntry[] entries =
        [
            new(TranscriptRole.User, "fix the freight"),
            new(TranscriptRole.Assistant, "Looking."),
            new(TranscriptRole.ToolCall, "Bash: rg freight"),
            new(TranscriptRole.ToolResult, result),
            new(TranscriptRole.Assistant, "Found it."),
        ];

        var md = TranscriptMarkdown.Write(source, @"C:\x.jsonl", entries);

        Assert.Contains("# Frete", md);
        Assert.Contains(@"- Original transcript: C:\x.jsonl", md);
        Assert.Single(md.Split("## Assistant").Skip(1));
        Assert.Contains("▸ Bash: rg freight", md);
        Assert.Contains("line 10\n", md.Replace("\r\n", "\n"));
        Assert.DoesNotContain("line 11", md);
        Assert.Contains("… (15 more lines)", md);
    }
}
