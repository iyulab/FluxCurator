namespace FluxCurator.Tests.Chunking;

using System.Globalization;
using System.Text;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.Languages;

/// <summary>
/// A long text is chunked in time that grows with its length, and a cancelled call ends soon. The limits are far above what the
/// work takes and far below what it took when each chunk or sentence went over the whole text again (minutes to hours).
/// </summary>
public class LargeTextTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static string Korean(int length) => Repeat(length, i => $"{i}번째 항목은 창고에 보관되어 있으며 수량은 {i * 37 % 1000}개입니다.\n");

    // No sentence ends and no blank lines: Auto cuts it by tokens.
    private static string Records(int length) => Repeat(length, i => $"{i:D7} status ok value {i * 37 % 1000}\n");

    private static string Repeat(int length, Func<int, FormattableString> line)
    {
        var text = new StringBuilder(length + 100);
        for (var i = 0; text.Length < length; i++)
            text.Append(line(i).ToString(CultureInfo.InvariantCulture));
        return text.ToString();
    }

    [Theory]
    [InlineData(ChunkingStrategy.Auto)]
    [InlineData(ChunkingStrategy.Sentence)]
    [InlineData(ChunkingStrategy.Paragraph)]
    [InlineData(ChunkingStrategy.Token)]
    [InlineData(ChunkingStrategy.Hierarchical)]
    public async Task ChunkAsync_FourMillionCharacters_Finishes(ChunkingStrategy strategy)
    {
        foreach (var text in new[] { Korean(4_000_000), Records(4_000_000) })
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(Limit);

            var chunks = await Task.Run(() => new Curator().ChunkAsync(text, new ChunkOptions { Strategy = strategy }, limit.Token), limit.Token)
                .WaitAsync(Limit, TestContext.Current.CancellationToken);

            Assert.True(chunks.Count > 1000);
            Assert.Equal(chunks.Select(c => c.Location.StartPosition).Order(), chunks.Select(c => c.Location.StartPosition));
        }
    }

    [Theory]
    [InlineData(ChunkingStrategy.Auto)]
    [InlineData(ChunkingStrategy.Sentence)]
    [InlineData(ChunkingStrategy.Paragraph)]
    [InlineData(ChunkingStrategy.Token)]
    [InlineData(ChunkingStrategy.Hierarchical)]
    public async Task ChunkAsync_AMillionHangulSyllablesWithoutASpace_Finishes(ChunkingStrategy strategy)
    {
        var text = string.Concat(Enumerable.Repeat("가나마바사아자차카타", 100_000));
        var limit = TimeSpan.FromSeconds(15);

        var chunks = await Task.Run(
                () => new Curator().ChunkAsync(text, new ChunkOptions { Strategy = strategy }, TestContext.Current.CancellationToken),
                TestContext.Current.CancellationToken)
            .WaitAsync(limit, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 100);
    }

    [Fact]
    public void FindSentenceBoundaries_WithACancelledToken_Stops()
    {
        var cancelled = new CancellationToken(canceled: true);

        foreach (var profile in new[] { LanguageProfileRegistry.Instance.GetProfile("ko"), LanguageProfileRegistry.Instance.GetProfile("en") })
            Assert.Throws<OperationCanceledException>(() => profile.FindSentenceBoundaries("One is here. Two is here.", cancelled));
    }

    [Fact]
    public async Task ChunkAsync_ByTokens_ARunWithoutSpacesAfterAWord_IsCutAndFinishes()
    {
        var text = "word " + new string('x', 20_000);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(10));

        var chunks = await Task.Run(
            () => new Curator().ChunkAsync(text, new ChunkOptions { Strategy = ChunkingStrategy.Token, OverlapSize = 0, PreserveSentences = false, EnableChunkBalancing = false }, limit.Token),
            limit.Token);

        Assert.Equal(text.Replace(" ", "", StringComparison.Ordinal), string.Concat(chunks.Select(c => c.Content)).Replace(" ", "", StringComparison.Ordinal));
    }
}
