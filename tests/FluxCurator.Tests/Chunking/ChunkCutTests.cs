namespace FluxCurator.Tests.Chunking;

using System.Globalization;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.Chunking;
using FluxCurator.Core.Infrastructure.Languages;

/// <summary>Where a text is cut: at the end of a sentence, else of a word, and near the target size.</summary>
public class ChunkCutTests
{
    private static string[] Sentences(string language, string text)
    {
        var ends = LanguageProfileRegistry.Instance.GetProfile(language).FindSentenceBoundaries(text, TestContext.Current.CancellationToken);
        return [.. ends.Select((end, i) => text[(i == 0 ? 0 : ends[i - 1])..end].Trim()).Where(s => s.Length > 0)];
    }

    [Theory]
    [InlineData("'26년 계획입니다.")]
    [InlineData("모니터는 5\" 크기입니다.")]
    [InlineData("점검 중(담당 미정 상태입니다.")]
    [InlineData("1) 점검합니다.")]
    [InlineData("'따옴표를 닫지 않았습니다.")]
    public void Korean_AMarkWithoutItsPartner_DoesNotHideTheSentencesAfterIt(string first)
    {
        var sentences = Sentences("ko", first + "\n\n둘째 문장입니다. 셋째 문장입니다.");

        Assert.Equal(["둘째 문장입니다.", "셋째 문장입니다."], sentences[^2..]);
    }

    [Fact]
    public void Korean_AnInchMark_DoesNotPairWithTheQuotesAfterIt()
        => Assert.Equal(["화면은 5\" 입니다.", "그는 \"좋습니다. 갑시다.\" 하고 말했습니다."], Sentences("ko", "화면은 5\" 입니다. 그는 \"좋습니다. 갑시다.\" 하고 말했습니다."));

    [Theory]
    [InlineData("그는 \"좋습니다. 갑시다.\" 하고 말했습니다.")]
    [InlineData("그는 '좋습니다. 갑시다.' 하고 말했습니다.")]
    [InlineData("표시(별도 보관합니다. (예외 있습니다.) 확인 바랍니다.) 끝났습니다.")]
    [InlineData("「인용입니다. 끝입니다.」 라고 적었습니다.")]
    public void Korean_ASentenceInsideQuotesOrParentheses_IsNoCut(string text) => Assert.Equal([text], Sentences("ko", text));

    [Theory]
    [InlineData("ko", "1. 목적을 적습니다.")]
    [InlineData("ko", "  12. 목적을 적습니다.")]
    [InlineData("ko", "나. 범위를 적습니다.")]
    [InlineData("en", "2. Describe the scope.")]
    [InlineData("en", "b. Describe the scope.")]
    public void AListNumber_EndsNoSentence(string language, string item)
        => Assert.Equal([item.Trim(), item.Trim()], Sentences(language, item + "\n" + item));

    [Fact]
    public void ANumberThatEndsASentence_StillEndsIt()
        => Assert.Equal(["The answer is 42.", "It is final."], Sentences("en", "The answer is 42. It is final."));

    [Fact]
    public async Task Token_WithoutSentenceEnds_CutsBetweenWords()
    {
        var text = string.Concat(Enumerable.Range(0, 3000).Select(i => string.Create(CultureInfo.InvariantCulture, $"record{i:D5} status value{i * 37 % 1000}\n")));

        var chunks = await new TokenChunker().ChunkAsync(
            text, new ChunkOptions { Strategy = ChunkingStrategy.Token, OverlapSize = 0 }, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 10);
        Assert.All(chunks.Skip(1), c => Assert.True(
            char.IsWhiteSpace(text[c.Location.StartPosition - 1]) || char.IsWhiteSpace(text[c.Location.StartPosition]),
            $"cut inside a word at {c.Location.StartPosition}"));
    }

    [Fact]
    public async Task Balancing_ALongChunk_MakesPiecesOfAboutTheTargetSize()
    {
        var text = string.Join(' ', Enumerable.Range(0, 400).Select(i => string.Create(CultureInfo.InvariantCulture, $"Item {i} was checked in the store today.")));
        var options = new ChunkOptions { Strategy = ChunkingStrategy.Paragraph, TargetChunkSize = 300, MaxChunkSize = 400, MinChunkSize = 50, OverlapSize = 0 };

        var chunk = new DocumentChunk
        {
            Content = text,
            Location = new ChunkLocation { StartPosition = 0, EndPosition = text.Length },
            Metadata = new ChunkMetadata { LanguageCode = "en", EstimatedTokenCount = LanguageProfileRegistry.Instance.GetProfile("en").EstimateTokenCount(text) },
        };

        var chunks = await ChunkBalancer.Instance.BalanceAsync([chunk], options, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 5);
        Assert.All(chunks.SkipLast(1), c => Assert.InRange(c.Metadata.EstimatedTokenCount, 280, 400));
    }
}
