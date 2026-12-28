namespace FluxCurator.Tests.Chunking;

using System.Globalization;
using System.Text.RegularExpressions;
using global::FluxCurator;
using global::FluxCurator.Core.Core;
using global::FluxCurator.Core.Domain;

/// <summary>
/// A chunk says which lines of the document it came from. Every line of the document here carries its own number at both
/// ends, so what a chunk contains says where it is.
/// </summary>
public partial class ChunkLineNumberTests
{
    [GeneratedRegex(@"\b[AZ](\d+)\b")]
    private static partial Regex LineMark();

    private static string Document(string newLine, bool shortSections)
    {
        var lines = new List<string>();
        void Line(string prefix, string body, string suffix = "") =>
            lines.Add($"{prefix}A{lines.Count + 1} {body} Z{lines.Count + 1}{suffix}");

        // Sections of a line each, then a long one: balancing joins the short ones with each other and with their neighbours.
        for (var round = 0; shortSections && round < 12; round++)
        {
            for (var i = 0; i < 3; i++)
            {
                Line("# ", $"Short section {i}");
                lines.Add("");
                lines.Add("");
                Line("", "One line", ".");
                lines.Add("");
            }

            Line("# ", "Long section");
            lines.Add("");
            Line("", string.Join(" ", Enumerable.Repeat($"This sentence of round {round} explains one part of the plan in detail.", 3 + round)), ".");
            lines.Add("");
        }

        for (var section = 1; !shortSections && section <= 4; section++)
        {
            Line("# ", $"Section {section}");
            lines.Add("");
            for (var paragraph = 0; paragraph < 5; paragraph++)
            {
                for (var i = 0; i < 4; i++)
                    Line("", $"This sentence of paragraph {paragraph} explains one part of the plan in some detail.", ".");
                lines.Add("");
                if (paragraph == 2)
                    lines.Add("");
            }

            lines.Add("| Group | Detail |");
            lines.Add("| --- | --- |");
            for (var row = 0; row < 25; row++)
                Line("| ", $"program {row} | support for small business owners number {row}", " |");
            lines.Add("");
        }

        return string.Join(newLine, lines);
    }

    public static TheoryData<ChunkingStrategy, bool, bool, int, string, bool> Cases()
    {
        var data = new TheoryData<ChunkingStrategy, bool, bool, int, string, bool>();
        foreach (var strategy in Enum.GetValues<ChunkingStrategy>())
            foreach (var balancing in new[] { false, true })
                foreach (var tables in new[] { false, true })
                    foreach (var overlap in new[] { 0, 25 })
                        foreach (var newLine in new[] { "\n", "\r\n" })
                            foreach (var shortSections in new[] { false, true })
                                data.Add(strategy, balancing, tables, overlap, newLine, shortSections);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AChunk_NamesTheLinesOfTheDocument_ItsTextIsOn(ChunkingStrategy strategy, bool balancing, bool tables, int overlap, string newLine, bool shortSections)
    {
        var curator = Curator.Create().UseEmbedder(new TwoTopicEmbedder());
        var options = new ChunkOptions
        {
            Strategy = strategy,
            EnableChunkBalancing = balancing,
            PreserveTables = tables,
            OverlapSize = overlap,
            MinChunkSize = 20,
            TargetChunkSize = 90,
            MaxChunkSize = 130,
        };

        var document = Document(newLine, shortSections);
        var chunks = await curator.ChunkAsync(document, options, TestContext.Current.CancellationToken);

        Assert.True(chunks.Count > 10, $"{chunks.Count} chunks");
        var compared = 0;
        foreach (var chunk in chunks)
        {
            // The overlap is the end of the chunk before: the location is that of the text after it.
            var content = chunk.Metadata.OverlapFromPrevious is { Length: > 0 } before && chunk.Content.StartsWith(before, StringComparison.Ordinal)
                ? chunk.Content[before.Length..].TrimStart()
                : chunk.Content;
            var marks = LineMark().Matches(content);
            if (marks.Count == 0)
                continue;

            compared++;
            var (first, last) = (marks[0], marks[^1]);
            var start = Number(first) - NewLines(content[..first.Index]);
            var end = Number(last) + NewLines(content[last.Index..]);
            var said = $"The text is on lines {start}-{end}, the chunk says {chunk.Location.StartLine}-{chunk.Location.EndLine}: [{chunk.Content}]";

            // A later piece of a table repeats the header, which is not where the piece is.
            var repeatsHeader = chunk.Metadata.Custom?.TryGetValue("table_piece", out var piece) == true && (int)piece > 1;
            Assert.True((repeatsHeader ? Number(first) : start) == chunk.Location.StartLine, said);
            Assert.True(end == chunk.Location.EndLine, said);

            if (chunk.Metadata.Custom?.ContainsKey("table") != true)
                Assert.Equal(Words(content), Words(document[chunk.Location.StartPosition..chunk.Location.EndPosition]));
        }

        Assert.True(compared > 10, $"{compared} chunks compared");
    }

    private static int Number(Match mark) => int.Parse(mark.Groups[1].Value, CultureInfo.InvariantCulture);

    private static string Words(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static int NewLines(string text) => text.Count(c => c == '\n');

    /// <summary>Changes topic every few texts, so the semantic chunker cuts.</summary>
    private sealed class TwoTopicEmbedder : IEmbedder
    {
        public int EmbeddingDimension => 2;

        public Task<float[]> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken = default) =>
            Task.FromResult(Embed(text));

        public Task<IReadOnlyList<float[]>> GenerateEmbeddingsAsync(IEnumerable<string> texts, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<float[]>>([.. texts.Select(Embed)]);

        public float CalculateSimilarity(float[] embedding1, float[] embedding2) =>
            (embedding1[0] * embedding2[0]) + (embedding1[1] * embedding2[1]);

        private static float[] Embed(string text) => text.Length % 2 == 0 ? [1f, 0f] : [0f, 1f];
    }
}
