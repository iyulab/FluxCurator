namespace FluxCurator.Core.Infrastructure.Chunking;

using System.Text;
using FluxCurator.Core.Core;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.Languages;

/// <summary>
/// Default implementation of chunk balancing that merges undersized chunks
/// and splits oversized chunks while preserving natural text boundaries.
/// </summary>
public sealed class ChunkBalancer : IChunkBalancer
{
    /// <summary>
    /// Gets the singleton instance of ChunkBalancer.
    /// </summary>
    public static ChunkBalancer Instance { get; } = new();

    private ChunkBalancer() { }

    /// <inheritdoc/>
    public Task<IReadOnlyList<DocumentChunk>> BalanceAsync(
        IReadOnlyList<DocumentChunk> chunks,
        ChunkOptions options,
        CancellationToken cancellationToken = default) =>
        BalanceAsync(null, chunks, options, cancellationToken);

    /// <summary>
    /// Balances chunks of <paramref name="text"/>. With the text the pieces of a split chunk are found in it; without it their
    /// positions are counted in the chunk, whose line breaks and spaces can differ from those of the text.
    /// </summary>
    internal static Task<IReadOnlyList<DocumentChunk>> BalanceAsync(
        string? text,
        IReadOnlyList<DocumentChunk> chunks,
        ChunkOptions options,
        CancellationToken cancellationToken)
    {
        if (chunks.Count == 0)
            return Task.FromResult<IReadOnlyList<DocumentChunk>>([]);

        cancellationToken.ThrowIfCancellationRequested();

        // Step 1: Merge undersized chunks
        var merged = MergeUndersizedChunks(text, chunks, options, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        // Step 2: Split oversized chunks
        var balanced = SplitOversizedChunks(text, merged, options, cancellationToken);

        // Step 3: Reindex and update metadata
        var result = ReindexChunks(balanced);

        return Task.FromResult<IReadOnlyList<DocumentChunk>>(result);
    }

    /// <inheritdoc/>
    public ChunkBalanceStats CalculateStats(IReadOnlyList<DocumentChunk> chunks)
    {
        if (chunks.Count == 0)
        {
            return new ChunkBalanceStats { ChunkCount = 0 };
        }

        var tokenCounts = chunks.Select(c => c.Metadata.EstimatedTokenCount).ToList();
        var minTokens = tokenCounts.Min();
        var maxTokens = tokenCounts.Max();
        var avgTokens = tokenCounts.Average();

        // Calculate standard deviation
        var variance = tokenCounts.Sum(t => Math.Pow(t - avgTokens, 2)) / tokenCounts.Count;
        var stdDev = Math.Sqrt(variance);

        return new ChunkBalanceStats
        {
            ChunkCount = chunks.Count,
            MinTokenCount = minTokens,
            MaxTokenCount = maxTokens,
            AverageTokenCount = avgTokens,
            StandardDeviation = stdDev
        };
    }

    /// <summary>
    /// Calculates statistics with undersized/oversized counts based on options.
    /// </summary>
    public ChunkBalanceStats CalculateStats(IReadOnlyList<DocumentChunk> chunks, ChunkOptions options)
    {
        var stats = CalculateStats(chunks);

        if (chunks.Count > 0)
        {
            stats.UndersizedChunkCount = chunks.Count(c =>
                c.Metadata.EstimatedTokenCount < options.MinChunkSize);
            stats.OversizedChunkCount = chunks.Count(c =>
                c.Metadata.EstimatedTokenCount > options.MaxChunkSize);
        }

        return stats;
    }

    private static List<DocumentChunk> MergeUndersizedChunks(
        string? text,
        IReadOnlyList<DocumentChunk> chunks,
        ChunkOptions options,
        CancellationToken cancellationToken)
    {
        if (chunks.Count <= 1)
            return chunks.ToList();

        var result = new List<DocumentChunk>();
        var profile = GetLanguageProfile(chunks[0]);
        var buffer = new StringBuilder();
        DocumentChunk? bufferSource = null;
        DocumentChunk? bufferLast = null;
        int bufferStartPos = 0;

        for (int i = 0; i < chunks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunk = chunks[i];
            var tokenCount = chunk.Metadata.EstimatedTokenCount;

            // If current chunk is undersized, add to buffer
            if (tokenCount < options.MinChunkSize)
            {
                if (buffer.Length > 0)
                {
                    buffer.Append(Separator(text, bufferLast!, chunk));
                }
                else
                {
                    bufferSource = chunk;
                    bufferStartPos = chunk.Location.StartPosition;
                }

                buffer.Append(ReferenceEquals(bufferSource, chunk) ? chunk.Content : WithoutOverlap(chunk));
                bufferLast = chunk;
            }
            else
            {
                // Flush buffer if exists
                if (buffer.Length > 0)
                {
                    // Determine merge direction: merge with current chunk if combined size is acceptable
                    var bufferContent = buffer.ToString();
                    var bufferTokens = profile.EstimateTokenCount(bufferContent);
                    var mergedContent = bufferContent + Separator(text, bufferLast!, chunk) + WithoutOverlap(chunk);

                    if (Fits(mergedContent, options, profile))
                    {
                        // Merge buffer with current chunk
                        var mergedChunk = CreateMergedChunk(
                            mergedContent,
                            bufferStartPos,
                            chunk.Location.EndPosition,
                            profile,
                            bufferSource!,
                            chunk);
                        result.Add(mergedChunk);
                    }
                    else
                    {
                        // Buffer is significant enough on its own, or would exceed max
                        if (bufferTokens >= options.MinChunkSize)
                        {
                            result.Add(CreateChunkFromBuffer(
                                bufferContent, bufferStartPos, bufferSource!, bufferLast!, profile));
                        }
                        else if (result.Count > 0 && Fits(AfterPrevious(text, result[^1], bufferSource!, bufferContent), options, profile))
                        {
                            // Merge with previous chunk
                            var prev = result[^1];
                            result[^1] = CreateMergedChunk(
                                AfterPrevious(text, prev, bufferSource!, bufferContent),
                                prev.Location.StartPosition,
                                bufferLast!.Location.EndPosition,
                                profile,
                                prev,
                                bufferLast!);
                        }
                        else
                        {
                            // No choice but to add undersized buffer
                            result.Add(CreateChunkFromBuffer(
                                bufferContent, bufferStartPos, bufferSource!, bufferLast!, profile));
                        }
                        result.Add(chunk);
                    }
                    buffer.Clear();
                    bufferSource = null;
                }
                else
                {
                    result.Add(chunk);
                }
            }
        }

        // Handle remaining buffer
        if (buffer.Length > 0)
        {
            var bufferContent = buffer.ToString();

            if (result.Count > 0)
            {
                var prev = result[^1];
                var mergedContent = AfterPrevious(text, prev, bufferSource!, bufferContent);

                if (Fits(mergedContent, options, profile))
                {
                    // Merge with previous
                    var mergedChunk = CreateMergedChunk(
                        mergedContent,
                        prev.Location.StartPosition,
                        bufferLast!.Location.EndPosition,
                        profile,
                        prev,
                        bufferLast!);
                    result[^1] = mergedChunk;
                }
                else
                {
                    // Add as separate chunk (may still be undersized, final chunk exception)
                    result.Add(CreateChunkFromBuffer(
                        bufferContent, bufferStartPos, bufferSource!, bufferLast!, profile));
                }
            }
            else
            {
                result.Add(CreateChunkFromBuffer(
                    bufferContent, bufferStartPos, bufferSource!, bufferLast!, profile));
            }
        }

        return result;
    }

    private static bool Fits(string content, ChunkOptions options, ILanguageProfile profile) =>
        profile.EstimateTokenCount(content) <= options.MaxChunkSize;

    // The overlap a chunk begins with is the end of the chunk before it: joined with that chunk, it would stand there twice.
    private static string WithoutOverlap(DocumentChunk chunk) => WithoutOverlap(chunk, chunk.Content);

    private static string WithoutOverlap(DocumentChunk chunk, string content) =>
        chunk.Metadata.OverlapFromPrevious is { Length: > 0 } overlap && content.StartsWith(overlap, StringComparison.Ordinal)
            ? content[overlap.Length..].TrimStart()
            : content;

    private static string AfterPrevious(string? text, DocumentChunk previous, DocumentChunk first, string content) =>
        previous.Content + Separator(text, previous, first) + WithoutOverlap(first, content);

    // What stands between two chunks in the text: a space inside a paragraph, a line break in a list. A paragraph break where
    // the text is not at hand or something else stands there.
    private static string Separator(string? text, DocumentChunk previous, DocumentChunk next)
    {
        var from = previous.Location.EndPosition;
        var to = next.Location.StartPosition;
        if (text is null || from < 0 || to > text.Length || from > to)
            return "\n\n";

        var between = text[from..to];
        return string.IsNullOrWhiteSpace(between) ? between : "\n\n";
    }

    private static List<DocumentChunk> SplitOversizedChunks(
        string? text,
        List<DocumentChunk> chunks,
        ChunkOptions options,
        CancellationToken cancellationToken)
    {
        var result = new List<DocumentChunk>();

        foreach (var chunk in chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (chunk.Metadata.EstimatedTokenCount <= options.MaxChunkSize)
            {
                result.Add(chunk);
                continue;
            }

            // Need to split this chunk
            var splitChunks = SplitChunk(chunk, options, cancellationToken);
            if (text is not null)
                ChunkLines.LocatePieces(text, chunk, splitChunks);
            result.AddRange(splitChunks);
        }

        return result;
    }

    private static List<DocumentChunk> SplitChunk(DocumentChunk chunk, ChunkOptions options, CancellationToken cancellationToken)
    {
        var profile = GetLanguageProfile(chunk);
        var content = chunk.Content;
        var lines = new LineCounter(content);
        var result = new List<DocumentChunk>();

        // Try to split at natural boundaries
        var splitPoints = FindSplitPoints(content, options, profile, cancellationToken);

        if (splitPoints.Count == 0)
        {
            // No good split points, use token-based splitting
            return SplitByTokens(chunk, options, profile, cancellationToken);
        }

        int startPos = 0;
        foreach (var splitPoint in splitPoints)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (splitPoint <= startPos)
                continue;

            var segmentContent = content[startPos..splitPoint].Trim();
            if (!string.IsNullOrEmpty(segmentContent))
            {
                var segmentTokens = profile.EstimateTokenCount(segmentContent);

                // If segment is still too large, recursively split
                if (segmentTokens > options.MaxChunkSize)
                {
                    var tempChunk = CreateSplitChunk(
                        segmentContent, chunk, startPos, splitPoint, profile, lines);
                    result.AddRange(SplitByTokens(tempChunk, options, profile, cancellationToken));
                }
                else
                {
                    result.Add(CreateSplitChunk(
                        segmentContent, chunk, startPos, splitPoint, profile, lines));
                }
            }

            startPos = splitPoint;
        }

        // Handle remaining content
        if (startPos < content.Length)
        {
            var remaining = content[startPos..].Trim();
            if (!string.IsNullOrEmpty(remaining))
            {
                var remainingTokens = profile.EstimateTokenCount(remaining);
                if (remainingTokens > options.MaxChunkSize)
                {
                    var tempChunk = CreateSplitChunk(
                        remaining, chunk, startPos, content.Length, profile, lines);
                    result.AddRange(SplitByTokens(tempChunk, options, profile, cancellationToken));
                }
                else
                {
                    result.Add(CreateSplitChunk(
                        remaining, chunk, startPos, content.Length, profile, lines));
                }
            }
        }

        return result;
    }

    private static List<int> FindSplitPoints(
        string content,
        ChunkOptions options,
        ILanguageProfile profile,
        CancellationToken cancellationToken)
    {
        var splitPoints = new List<int>();
        var targetSize = options.TargetChunkSize;

        // Priority 1: Paragraph boundaries
        if (options.PreserveParagraphs)
        {
            var paragraphs = profile.FindParagraphBoundaries(content);
            splitPoints.AddRange(paragraphs);
        }

        // Priority 2: Sentence boundaries
        if (options.PreserveSentences && splitPoints.Count < 2)
        {
            var sentences = profile.FindSentenceBoundaries(content, cancellationToken);
            splitPoints.AddRange(sentences);
        }

        // Filter and optimize split points
        splitPoints = splitPoints.Distinct().OrderBy(x => x).ToList();

        // Select split points that create chunks close to target size
        var optimizedPoints = new List<int>();
        int lastPoint = 0;
        int previousPoint = 0;
        int previousTokens = 0;

        foreach (var point in splitPoints)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (point <= lastPoint)
                continue;

            var segmentTokens = profile.EstimateTokenCount(content[lastPoint..point]);

            // This part would take the segment over the limit: end the segment before it, unless that leaves a scrap (a heading
            // without its text, the overlap alone)
            if (segmentTokens > options.MaxChunkSize && previousPoint > lastPoint && previousTokens >= targetSize / 2)
            {
                optimizedPoints.Add(previousPoint);
                lastPoint = previousPoint;
                segmentTokens = profile.EstimateTokenCount(content[lastPoint..point]);
            }

            if (segmentTokens >= targetSize)
            {
                optimizedPoints.Add(point);
                lastPoint = point;
            }

            previousPoint = point;
            previousTokens = segmentTokens;
        }

        return optimizedPoints;
    }

    private static List<DocumentChunk> SplitByTokens(
        DocumentChunk chunk,
        ChunkOptions options,
        ILanguageProfile profile,
        CancellationToken cancellationToken)
    {
        var result = new List<DocumentChunk>();
        var content = chunk.Content;
        var lines = new LineCounter(content);
        var targetSize = options.TargetChunkSize;

        // Estimate characters per token for this profile
        var totalTokens = profile.EstimateTokenCount(content);
        var charsPerToken = content.Length / (double)Math.Max(totalTokens, 1);
        var targetChars = (int)(targetSize * charsPerToken);

        int startPos = 0;
        while (startPos < content.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int endPos = Math.Min(startPos + targetChars, content.Length);

            // Near the target: the end of a sentence, else the end of a line, else the end of a word
            if (endPos < content.Length)
            {
                var searchStart = Math.Max(startPos, endPos - targetChars / 4);
                var searchEnd = Math.Min(content.Length, endPos + targetChars / 4);
                endPos = searchStart + FindCut(
                    content[searchStart..searchEnd], endPos - searchStart, options, profile);
            }

            // Ensure we make progress
            if (endPos <= startPos)
                endPos = Math.Min(startPos + targetChars, content.Length);

            var segmentContent = content[startPos..endPos].Trim();
            if (!string.IsNullOrEmpty(segmentContent))
            {
                result.Add(CreateSplitChunk(
                    segmentContent, chunk, startPos, endPos, profile, lines));
            }

            startPos = endPos;
        }

        return result;
    }

    private static int FindCut(string range, int target, ChunkOptions options, ILanguageProfile profile)
    {
        if (options.PreserveSentences)
        {
            // The end of the range is the end of what was looked at, not of a sentence
            var sentences = profile.FindSentenceBoundaries(range).Where(b => b > 0 && b < range.Length).ToList();
            if (sentences.Count > 0)
                return sentences.MinBy(b => Math.Abs(b - target));
        }

        var line = Nearest(static c => c == '\n');
        if (line > 0)
            return line;

        var word = Nearest(char.IsWhiteSpace);
        if (word > 0)
            return word;

        // One unbroken run of characters: only a surrogate pair must stay together
        return target > 0 && target < range.Length && char.IsLowSurrogate(range[target]) ? target - 1 : target;

        int Nearest(Func<char, bool> isBreak)
        {
            var best = -1;
            for (var i = 0; i < range.Length - 1; i++)
            {
                if (isBreak(range[i]) && (best < 0 || Math.Abs(i + 1 - target) < Math.Abs(best - target)))
                    best = i + 1;
            }

            return best;
        }
    }

    private static DocumentChunk CreateMergedChunk(
        string content,
        int startPos,
        int endPos,
        ILanguageProfile profile,
        DocumentChunk first,
        DocumentChunk last)
    {
        return new DocumentChunk
        {
            Content = content,
            Location = new ChunkLocation
            {
                StartPosition = startPos,
                EndPosition = endPos,
                StartLine = first.Location.StartLine,
                EndLine = last.Location.EndLine,
                SectionPath = first.Location.SectionPath
            },
            Metadata = new ChunkMetadata
            {
                LanguageCode = first.Metadata.LanguageCode,
                EstimatedTokenCount = profile.EstimateTokenCount(content),
                Strategy = first.Metadata.Strategy,
                StartsAtSentenceBoundary = first.Metadata.StartsAtSentenceBoundary,
                EndsAtSentenceBoundary = last.Metadata.EndsAtSentenceBoundary,
                OverlapFromPrevious = first.Metadata.OverlapFromPrevious,
                Custom = MergeCustomMetadata(first.Metadata.Custom, last.Metadata.Custom)
            }
        };
    }

    private static DocumentChunk CreateChunkFromBuffer(
        string content,
        int startPos,
        DocumentChunk source,
        DocumentChunk last,
        ILanguageProfile profile)
    {
        return new DocumentChunk
        {
            Content = content,
            Location = new ChunkLocation
            {
                StartPosition = startPos,
                EndPosition = last.Location.EndPosition,
                StartLine = source.Location.StartLine,
                EndLine = last.Location.EndLine,
                SectionPath = source.Location.SectionPath
            },
            Metadata = new ChunkMetadata
            {
                LanguageCode = source.Metadata.LanguageCode,
                EstimatedTokenCount = profile.EstimateTokenCount(content),
                Strategy = source.Metadata.Strategy,
                StartsAtSentenceBoundary = source.Metadata.StartsAtSentenceBoundary,
                EndsAtSentenceBoundary = last.Metadata.EndsAtSentenceBoundary,
                OverlapFromPrevious = source.Metadata.OverlapFromPrevious,
                Custom = source.Metadata.Custom
            }
        };
    }

    private static DocumentChunk CreateSplitChunk(
        string content,
        DocumentChunk source,
        int relativeStart,
        int relativeEnd,
        ILanguageProfile profile,
        LineCounter lines)
    {
        // The content is trimmed, so the piece starts at its first character: a piece that is split again counts from there.
        while (relativeStart < relativeEnd && char.IsWhiteSpace(source.Content[relativeStart]))
            relativeStart++;

        // The overlap a chunk begins with is the end of the chunk before it, and its positions start after it.
        var overlap = source.Metadata.OverlapFromPrevious;
        var overlapEnd = 0;
        if (!string.IsNullOrEmpty(overlap) && source.Content.StartsWith(overlap, StringComparison.Ordinal))
        {
            overlapEnd = overlap.Length;
            while (overlapEnd < source.Content.Length && char.IsWhiteSpace(source.Content[overlapEnd]))
                overlapEnd++;
            overlap = relativeStart < overlap.Length ? overlap[relativeStart..Math.Min(overlap.Length, relativeEnd)] : null;
        }
        else
        {
            overlap = null;
        }

        var ownStart = Math.Max(overlapEnd, relativeStart);
        var ownEnd = Math.Max(ownStart, relativeEnd);
        var startLine = source.Location.StartLine + lines.Between(overlapEnd, ownStart);
        return new DocumentChunk
        {
            Content = content,
            Location = new ChunkLocation
            {
                StartPosition = source.Location.StartPosition + ownStart - overlapEnd,
                EndPosition = source.Location.StartPosition + ownEnd - overlapEnd,
                StartLine = startLine,
                EndLine = startLine + source.Content.AsSpan(ownStart, ownEnd - ownStart).TrimEnd().Count('\n'),
                SectionPath = source.Location.SectionPath
            },
            Metadata = new ChunkMetadata
            {
                LanguageCode = source.Metadata.LanguageCode,
                EstimatedTokenCount = profile.EstimateTokenCount(content),
                Strategy = source.Metadata.Strategy,
                OverlapFromPrevious = overlap,
                Custom = source.Metadata.Custom != null
                    ? new Dictionary<string, object>(source.Metadata.Custom)
                    : null
            }
        };
    }

    /// <summary>
    /// Counts line breaks up to positions that ascend, reading the text once: a chunk of a whole document is split into
    /// thousands of pieces, and each of them asks for the lines before it.
    /// </summary>
    private sealed class LineCounter(string text)
    {
        private int _from = -1;
        private int _to;
        private int _count;

        public int Between(int from, int to)
        {
            if (from != _from || to < _to)
                (_from, _to, _count) = (from, from, 0);

            _count += text.AsSpan(_to, to - _to).Count('\n');
            _to = to;
            return _count;
        }
    }

    private static List<DocumentChunk> ReindexChunks(List<DocumentChunk> chunks)
    {
        for (int i = 0; i < chunks.Count; i++)
        {
            chunks[i].ChunkIndex = i;
            chunks[i].TotalChunks = chunks.Count;
        }
        return chunks;
    }

    private static ILanguageProfile GetLanguageProfile(DocumentChunk chunk)
    {
        var langCode = chunk.Metadata.LanguageCode ?? "en";
        return LanguageProfileRegistry.Instance.GetProfile(langCode);
    }

    private static Dictionary<string, object>? MergeCustomMetadata(
        Dictionary<string, object>? first,
        Dictionary<string, object>? second)
    {
        if (first == null && second == null)
            return null;

        var result = new Dictionary<string, object>();

        if (first != null)
        {
            foreach (var kvp in first)
                result[kvp.Key] = kvp.Value;
        }

        if (second != null)
        {
            foreach (var kvp in second)
            {
                if (!result.ContainsKey(kvp.Key))
                    result[kvp.Key] = kvp.Value;
            }
        }

        return result.Count > 0 ? result : null;
    }
}
