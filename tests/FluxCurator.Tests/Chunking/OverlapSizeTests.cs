namespace FluxCurator.Tests.Chunking;

using FluxCurator.Core.Core;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.Chunking;
using FluxCurator.Core.Infrastructure.Languages;

/// <summary>
/// The overlap of a chunk is about <see cref="ChunkOptions.OverlapSize"/>: a "sentence" far longer than that (a code block, a
/// log, a list) was repeated whole, so its text was stored and found twice.
/// </summary>
public sealed class OverlapSizeTests
{
    private const string Prose = "The controller reads the configuration and starts the worker process.";

    private static readonly string Block = "```csharp\n"
        + string.Join('\n', Enumerable.Range(0, 60).Select(i => $"    Run(\"worker-{i}\", retry: true);   // step {i}")) + "\n```";

    public static TheoryData<string> Strategies => new("Hierarchical", "Sentence", "Paragraph", "Token");

    private static IChunker Create(string strategy) => strategy switch
    {
        "Hierarchical" => new HierarchicalChunker(),
        "Sentence" => new SentenceChunker(),
        "Paragraph" => new ParagraphChunker(),
        _ => new TokenChunker(),
    };

    private static ChunkOptions Options => new() { MaxChunkSize = 256, TargetChunkSize = 128, MinChunkSize = 10, OverlapSize = 32 };

    [Theory]
    [MemberData(nameof(Strategies))]
    public async Task CodeBlockWithoutSentenceEnds_IsNotRepeated(string strategy)
    {
        var paragraph = string.Join(' ', Enumerable.Repeat(Prose, 6));
        var chunks = await Create(strategy).ChunkAsync(
            $"# Guide\n\n{paragraph}\n\n{Block}\n\n{paragraph}\n", Options, TestContext.Current.CancellationToken);

        var all = string.Join('\n', chunks.Select(chunk => chunk.Content));
        var repeated = Enumerable.Range(0, 60).Count(i => all.Split($"// step {i}\n").Length > 2);

        Assert.All(Enumerable.Range(0, 60), i => Assert.Contains($"// step {i}\n", all, StringComparison.Ordinal));
        // A token chunker cuts the block several times, and each cut repeats its overlap; no line comes a third time.
        Assert.True(repeated <= 6 * chunks.Count, $"{repeated} lines repeated over {chunks.Count} chunks");
        Assert.All(chunks, chunk => Assert.True(
            Tokens(chunk.Metadata.OverlapFromPrevious) <= 2 * Options.OverlapSize, $"overlap of {Tokens(chunk.Metadata.OverlapFromPrevious)} tokens"));
    }

    [Fact]
    public async Task ProseAfterABlock_DoesNotStartWithTheBlocksClosingFence()
    {
        var paragraph = string.Join(' ', Enumerable.Repeat(Prose, 40));
        var chunks = await new SentenceChunker().ChunkAsync($"{Block}\n\n{paragraph}\n", Options, TestContext.Current.CancellationToken);

        Assert.All(chunks.Where(chunk => !chunk.Content.Contains("```csharp", StringComparison.Ordinal)),
            chunk => Assert.DoesNotContain("```", chunk.Content, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ShortSentences_AreStillRepeatedWhole()
    {
        var text = string.Join(' ', Enumerable.Range(0, 80).Select(i => $"Sentence number {i} is here."));
        var chunks = await new SentenceChunker().ChunkAsync(text, Options, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks.Skip(1), chunk => Assert.StartsWith("Sentence number", chunk.Metadata.OverlapFromPrevious?.TrimStart(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task LongLine_OverlapStartsAtAWord()
    {
        var text = string.Join(' ', Enumerable.Range(0, 900).Select(i => $"word{i}")) + ". " + string.Join(' ', Enumerable.Repeat(Prose, 10));
        var chunks = await new SentenceChunker().ChunkAsync(text, Options, TestContext.Current.CancellationToken);

        var overlaps = chunks.Select(chunk => chunk.Metadata.OverlapFromPrevious).OfType<string>().Where(overlap => overlap.Length > 0).ToList();
        Assert.NotEmpty(overlaps);
        Assert.All(overlaps, overlap => Assert.Contains($" {overlap}", $" {text}", StringComparison.Ordinal));
    }

    private static int Tokens(string? text) =>
        string.IsNullOrEmpty(text) ? 0 : LanguageProfileRegistry.Instance.GetProfile("en").EstimateTokenCount(text);
}
