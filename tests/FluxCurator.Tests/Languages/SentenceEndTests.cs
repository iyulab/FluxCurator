using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.Languages;

namespace FluxCurator.Tests.Languages;

public class SentenceEndTests
{
    // "|" marks where a sentence ends; the end of the text always is one.
    [Theory]
    [InlineData("en", "Weight fell (Figure 1).| We repeated the test.")]
    [InlineData("en", "Weight fell [12].| We repeated the test.")]
    [InlineData("en", "Weight fell.[12]| We repeated the test.[3,4]| It held.")]
    [InlineData("en", "It rose by 20%.| We repeated the test.")]
    [InlineData("en", "He said \"stop.\"| We stopped.")]
    [InlineData("en", "(We stopped.)| Then it went on.")]
    [InlineData("en", "Mice were used.| 12 died.")]
    [InlineData("en", "Mice were used.| (Two died.)| p53 was low.| cDNA was made.| (a) Wild type.")]
    [InlineData("en", "And then…| We left.")]
    [InlineData("en", "We thank S. Lindtner and J. K. Smith for help.")]
    [InlineData("en", "It needs vitamin C.| The dose was low.")]
    [InlineData("en", "As shown by Smith et al.| The dose was low.")]
    [InlineData("en", "As shown by Smith et al. (2003) and Jones et al. 2004.")]
    [InlineData("en", "See Fig. S1 and Figs. 2 and 3 (cf. Ref. 4, e.g. Table 2) for details.")]
    [InlineData("en", "He met\nDr. Smith of Acme Inc. Boston.")]
    [InlineData("en", "He works at Acme Inc.| However, he left.")]
    [InlineData("en", "Shake for 5 min.| Data were read.")]
    [InlineData("en", "Version 1.5 costs $3.50 in U.S. dollars.")]
    [InlineData("en", "1. Wash it.| 2 cups are enough.")]
    [InlineData("es", "Lo dijo J. G. Ballard.| \"¡Oliver!\" y otras obras.| (Era tarde.)| Nadie vino.")]
    [InlineData("fr", "« Viens ! » dit-elle.| « Viens ! »| Il partit avec J.-C. Martin.")]
    [InlineData("de", "Er kam am 3. Mai.| \"Halt!\" - rief er.| Es war der 3.| Dann ging er.")]
    [InlineData("pt", "Ele disse (ontem).| O Sr. Silva e J. Costa saíram.")]
    [InlineData("ru", "Это сказал Н. С. Хрущев.| - Стой! - сказал он.| И т. д. и т. п.| Потом ушли.")]
    [InlineData("ko", "진짜?| 정말 가능합니까?!| 왜 그런가요??| 네?| 갔다.| 끝")]
    [InlineData("ko", "그는 (진짜? 정말?) 물었다.| 몇 시죠?| 물음표?가 중간에 있다.")]
    [InlineData("zh", "他说：“走吧。”|我们走了。|")]
    [InlineData("ja", "「行こう。」と言った。|「はい。」|彼は出た。|")]
    public void SentencesEndWhereAReaderEndsThem(string language, string marked)
    {
        var text = marked.Replace("|", "", StringComparison.Ordinal);
        var expected = new List<string>(marked.Split('|').Select(s => s.Trim()).Where(s => s.Length > 0));

        var start = 0;
        var sentences = new List<string>();
        foreach (var end in LanguageProfileRegistry.Instance.GetProfile(language).FindSentenceBoundaries(text, TestContext.Current.CancellationToken))
        {
            sentences.Add(text[start..end].Trim());
            start = end;
        }

        Assert.Equal(expected, sentences);
    }

    [Fact]
    public async Task ChunksOfSentencesThatEndInABracket_KeepWholeSentences()
    {
        var text = string.Concat(Enumerable.Range(1, 60).Select(i =>
            $"Group {i} lost weight during the second week of the study, as the table shows (Table {i}). "));

        var chunks = await new Curator().WithChunkingOptions(ChunkOptions.ForMediumContext).ChunkAsync(text, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c =>
        {
            Assert.StartsWith("Group ", c.Content, StringComparison.Ordinal);
            Assert.EndsWith(").", c.Content, StringComparison.Ordinal);
        });
    }
}
