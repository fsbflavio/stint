using Stint.Core;

namespace Stint.Agents.Tests;

public class TextSearchTests
{
    private static readonly TranscriptEntry[] Conversation =
    [
        new(TranscriptRole.User, "Fix the invoice, please"),
        new(TranscriptRole.Assistant, "The discount is ignored.\n\nIn the invoice total, the discount comes last."),
        new(TranscriptRole.ToolCall, @"grep: E:\src\Billing"),
        new(TranscriptRole.ToolResult, "Revisão \u001b[31mfailed\u001b[0m: \"quoted\""),
    ];

    private static TextMatch? Find(string words, SearchScope scope = SearchScope.Conversation, params string?[] fields) =>
        TextSearch.Find(words.Split(' '), fields, Conversation, scope);

    [Fact]
    public void Every_word_must_be_somewhere_in_the_session()
    {
        Assert.NotNull(Find("please IGNORED billing"));
        Assert.Null(Find("please nowhere"));
        Assert.NotNull(Find("please myapp", fields: ["myapp", null]));
    }

    [Fact]
    public void Shows_the_entry_with_the_most_words()
    {
        Assert.Equal(TranscriptRole.Assistant, Find("invoice discount")?.Best?.Role);
        Assert.Equal(TranscriptRole.User, Find("invoice")?.Best?.Role);
    }

    [Fact]
    public void Words_all_in_the_fields_need_no_reading()
    {
        var entries = Enumerable.Range(0, 1).Select(TranscriptEntry (_) => throw new InvalidOperationException("read"));

        Assert.Equal(new TextMatch(null, null), TextSearch.Find(["MyApp"], ["myapp"], entries, SearchScope.Conversation));
    }

    [Theory]
    [InlineData("please", true, true, true)]
    [InlineData("ignored", false, true, true)]
    [InlineData(@"src\billing", false, true, true)]
    [InlineData("REVISÃO", false, false, true)]
    [InlineData("\"quoted\"", false, false, true)]
    [InlineData("revisao", false, false, true)]
    public void Scope_decides_what_is_searched(string word, bool user, bool conversation, bool withResults)
    {
        Assert.Equal(user, Find(word, SearchScope.User) is not null);
        Assert.Equal(conversation, Find(word) is not null);
        Assert.Equal(withResults, Find(word, SearchScope.WithToolResults) is not null);
    }

    [Theory]
    [InlineData("revisao", "revisão")]
    [InlineData("revisão", "revisao")]
    [InlineData("REVISAO", "revisão")]
    [InlineData("comissao", "COMISSÃO")]
    [InlineData("calculo", "cálculo")]
    [InlineData("notificacao", "notificac\u0327a\u0303o")]
    [InlineData("notificac\u0327a\u0303o", "notificação")]
    [InlineData("avô", "avó")]
    public void Accents_are_ignored_and_the_original_is_shown(string word, string stored)
    {
        var text = $"{new string('é', 300)} {stored} fim";

        var match = TextSearch.Find([word], [], [new(TranscriptRole.User, text)], SearchScope.User);

        Assert.Contains($" {stored.Normalize()} fim", match?.Snippet);
        Assert.NotNull(TextSearch.Find([word], [stored], [], SearchScope.User));
    }

    [Theory]
    [InlineData("и", "й")]
    [InlineData("a", "ø")]
    [InlineData("revisao", "revisto")]
    public void Different_letters_stay_different(string word, string stored)
    {
        Assert.Null(TextSearch.Find([word], [stored], [], SearchScope.User));
    }

    [Fact]
    public void Text_with_half_an_emoji_can_be_searched()
    {
        // What Text.Truncate can leave, next to an accent that would need joining.
        Assert.NotNull(TextSearch.Find(["titulo"], ["título a\u0303 \ud83d"], [], SearchScope.User));
    }

    [Fact]
    public void Snippet_is_one_clean_line()
    {
        Assert.Equal("Revisão [31mfailed [0m: \"quoted\"", Find("failed", SearchScope.WithToolResults)?.Snippet);
        Assert.Equal("The discount is ignored. In the invoice total, the discount comes last.", Find("total")?.Snippet);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Snippet_of_a_long_text_is_cut_around_the_word(int shift)
    {
        var emoji = string.Concat(Enumerable.Repeat("😀", 400));

        var entry = new TranscriptEntry(TranscriptRole.User, new string('x', shift) + emoji + " needle " + emoji);

        var snippet = TextSearch.Find(["needle"], [], [entry], SearchScope.User)!.Snippet!;

        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
        Assert.Contains(" needle ", snippet);
        Assert.InRange(snippet.Length, 100, 122);
        // A cut pair would not survive the round trip.
        Assert.Equal(snippet, System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(snippet)));
    }
}
