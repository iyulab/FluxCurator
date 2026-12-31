namespace FluxCurator.Core.Infrastructure.Chunking;

using System.Text;
using System.Text.RegularExpressions;
using FluxCurator.Core.Core;
using FluxCurator.Core.Domain;

/// <summary>
/// Chunks text while preserving document structure through hierarchical sections.
/// Optimal for structured documents with headers and nested content.
/// </summary>
public sealed partial class HierarchicalChunker : ChunkerBase
{
    /// <summary>
    /// Metadata key for parent chunk ID.
    /// </summary>
    public const string ParentIdKey = "ParentId";

    /// <summary>
    /// Metadata key for child chunk IDs.
    /// </summary>
    public const string ChildIdsKey = "ChildIds";

    /// <summary>
    /// Metadata key for hierarchy level (0 = root, 1 = first level, etc.).
    /// </summary>
    public const string HierarchyLevelKey = "HierarchyLevel";

    /// <summary>
    /// Metadata key for section title.
    /// </summary>
    public const string SectionTitleKey = "SectionTitle";

    /// <inheritdoc/>
    public override string StrategyName => "Hierarchical";

    /// <inheritdoc/>
    protected override ChunkingStrategy GetChunkingStrategy() => ChunkingStrategy.Hierarchical;

    /// <inheritdoc/>
    protected override Task<IReadOnlyList<DocumentChunk>> SplitAsync(
        string text,
        ChunkOptions options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Task.FromResult<IReadOnlyList<DocumentChunk>>([]);

        var profile = GetLanguageProfile(text, options);
        var sections = ParseSections(text, options.PreserveSectionHeaders);
        var chunks = new List<DocumentChunk>();
        var parentStack = new Stack<DocumentChunk>();

        foreach (var section in sections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Pop parent stack until we find a parent with lower level
            while (parentStack.Count > 0)
            {
                var parentLevel = GetHierarchyLevel(parentStack.Peek());
                if (parentLevel < section.Level)
                    break;
                parentStack.Pop();
            }

            // Create chunk for this section
            var sectionChunks = CreateSectionChunks(
                section,
                parentStack.Count > 0 ? parentStack.Peek() : null,
                chunks.Count,
                profile,
                options,
                cancellationToken);

            foreach (var chunk in sectionChunks)
            {
                chunks.Add(chunk);
            }

            // Push main section chunk to parent stack if it has a title
            if (sectionChunks.Count > 0 && !string.IsNullOrEmpty(section.Title))
            {
                parentStack.Push(sectionChunks[0]);
            }
        }

        // Update total chunk count and child references
        foreach (var chunk in chunks)
        {
            chunk.TotalChunks = chunks.Count;
        }

        UpdateChildReferences(chunks);

        return Task.FromResult<IReadOnlyList<DocumentChunk>>(chunks);
    }

    /// <inheritdoc/>
    public override int EstimateChunkCount(string text, ChunkOptions options)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var profile = GetLanguageProfile(text, options);
        var sections = ParseSections(text, options.PreserveSectionHeaders);
        var totalTokens = 0;
        var estimatedChunks = 0;

        foreach (var section in sections)
        {
            var sectionTokens = profile.EstimateTokenCount(section.Content);
            totalTokens += sectionTokens;

            // Estimate chunks needed for this section
            if (sectionTokens <= options.MaxChunkSize)
            {
                estimatedChunks++;
            }
            else
            {
                var effectiveSize = options.TargetChunkSize - options.OverlapSize;
                if (effectiveSize <= 0)
                    effectiveSize = options.TargetChunkSize / 2;
                estimatedChunks += (int)Math.Ceiling((double)sectionTokens / effectiveSize);
            }
        }

        return Math.Max(1, estimatedChunks);
    }

    /// <summary>
    /// Parses the text into hierarchical sections based on markdown headers.
    /// </summary>
    private static List<DocumentSection> ParseSections(string text, bool preserveSectionHeaders)
    {
        var sections = new List<DocumentSection>();
        var headerPattern = HeaderRegex();
        var matches = headerPattern.Matches(text);

        if (matches.Count == 0)
        {
            // No headers found, treat entire text as single section
            sections.Add(new DocumentSection
            {
                Title = null,
                Content = text,
                Level = 0,
                StartPosition = 0,
                EndPosition = text.Length
            });
            return sections;
        }

        // Add content before first header if exists
        var firstMatch = matches[0];
        if (firstMatch.Index > 0)
        {
            var preContent = text[..firstMatch.Index].Trim();
            if (!string.IsNullOrWhiteSpace(preContent))
            {
                sections.Add(new DocumentSection
                {
                    Title = null,
                    Content = preContent,
                    Level = 0,
                    StartPosition = FirstText(text, 0, firstMatch.Index),
                    EndPosition = firstMatch.Index
                });
            }
        }

        // Process each header and its content
        for (int i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var headerLevel = match.Groups[1].Value.Length; // Count # characters
            var headerTitle = match.Groups[2].Value.Trim();

            // Find content end (start of next header or end of text)
            var contentStart = match.Index + match.Length;
            var contentEnd = i + 1 < matches.Count
                ? matches[i + 1].Index
                : text.Length;

            var content = text[contentStart..contentEnd].Trim();
            var bodyPosition = FirstText(text, contentStart, contentEnd);

            // The header enters the content here and nowhere else. It used to be prepended a
            // second time to the first chunk of a split section, so a section that exceeded
            // MaxChunkSize carried its header twice.
            var fullContent = preserveSectionHeaders
                ? match.Value + "\n" + content
                : content;

            sections.Add(new DocumentSection
            {
                Title = headerTitle,
                Content = fullContent.Trim(),
                Level = headerLevel,
                StartPosition = preserveSectionHeaders || content.Length == 0 ? match.Index : bodyPosition,
                EndPosition = contentEnd,
                BodyOffset = preserveSectionHeaders ? match.Length + 1 : 0,
                BodyPosition = bodyPosition,
                HeaderLine = match.Value
            });
        }

        return sections;
    }

    /// <summary>The first position from <paramref name="start"/> that is not whitespace, or <paramref name="end"/>.</summary>
    private static int FirstText(string text, int start, int end)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
            start++;

        return start;
    }

    /// <summary>
    /// Creates chunks for a section, splitting if necessary.
    /// </summary>
    private List<DocumentChunk> CreateSectionChunks(
        DocumentSection section,
        DocumentChunk? parent,
        int startIndex,
        ILanguageProfile profile,
        ChunkOptions options,
        CancellationToken cancellationToken)
    {
        var chunks = new List<DocumentChunk>();
        var sectionTokens = profile.EstimateTokenCount(section.Content);

        // Build section path
        var sectionPath = BuildSectionPath(parent, section.Title);

        if (sectionTokens <= options.MaxChunkSize)
        {
            // Section fits in one chunk
            var chunk = CreateHierarchicalChunk(
                content: section.Content,
                index: startIndex,
                startPosition: section.StartPosition,
                endPosition: section.EndPosition,
                profile: profile,
                options: options,
                level: section.Level,
                title: section.Title,
                sectionPath: sectionPath,
                parent: parent);

            chunks.Add(chunk);
        }
        else
        {
            // Section needs to be split
            var splitChunks = SplitSectionContent(
                section,
                parent,
                startIndex,
                profile,
                options,
                sectionPath,
                cancellationToken);

            chunks.AddRange(splitChunks);
        }

        return chunks;
    }

    /// <summary>
    /// Splits section content into multiple chunks while maintaining hierarchy.
    /// </summary>
    private List<DocumentChunk> SplitSectionContent(
        DocumentSection section,
        DocumentChunk? parent,
        int startIndex,
        ILanguageProfile profile,
        ChunkOptions options,
        string? sectionPath,
        CancellationToken cancellationToken)
    {
        var chunks = new List<DocumentChunk>();
        var sentences = profile.FindSentenceBoundaries(section.Content, cancellationToken);
        var currentContent = new StringBuilder();
        var currentStart = section.StartPosition;
        var currentTokens = 0;
        string? overlapContent = null;

        // Sentence-by-sentence accumulation. Each sentence is the span between consecutive
        // boundaries — the previous implementation sliced 'boundary - MaxChunkSize .. boundary'
        // (token budget misused as a char index) and appended the region twice, duplicating
        // chunk content whenever a section exceeded MaxChunkSize.
        var prevBoundary = 0;
        foreach (var boundary in sentences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sentence = section.Content[prevBoundary..boundary];
            var sentenceTokens = profile.EstimateTokenCount(sentence);

            if (currentTokens + sentenceTokens > options.MaxChunkSize && currentContent.Length > 0)
            {
                // Finalize current chunk (the current sentence is NOT part of it)
                var chunkContent = currentContent.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(chunkContent))
                {
                    var chunk = CreateHierarchicalChunk(
                        content: chunkContent,
                        index: startIndex + chunks.Count,
                        startPosition: currentStart,
                        endPosition: section.PositionOf(prevBoundary),
                        profile: profile,
                        options: options,
                        level: section.Level,
                        title: section.Title,
                        sectionPath: sectionPath,
                        parent: parent,
                        overlapContent: overlapContent);

                    chunks.Add(chunk);

                    // Prepare overlap
                    overlapContent = options.OverlapSize > 0
                        ? ExtractOverlapContent(chunkContent, options.OverlapSize, profile)
                        : null;
                }

                currentContent.Clear();
                currentTokens = 0;
                currentStart = section.PositionOf(prevBoundary);

                // Add overlap to new chunk
                if (!string.IsNullOrEmpty(overlapContent))
                {
                    currentContent.Append(overlapContent);
                    currentTokens = profile.EstimateTokenCount(overlapContent);
                }
            }

            currentContent.Append(sentence);
            currentTokens += sentenceTokens;
            prevBoundary = boundary;
        }

        // Trailing text after the last sentence boundary belongs to the final chunk
        if (prevBoundary < section.Content.Length)
        {
            currentContent.Append(section.Content[prevBoundary..]);
        }

        // Handle remaining content
        if (currentContent.Length > 0)
        {
            var chunkContent = currentContent.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(chunkContent))
            {
                var chunk = CreateHierarchicalChunk(
                    content: chunkContent,
                    index: startIndex + chunks.Count,
                    startPosition: currentStart,
                    endPosition: section.EndPosition,
                    profile: profile,
                    options: options,
                    level: section.Level,
                    title: section.Title,
                    sectionPath: sectionPath,
                    parent: parent,
                    overlapContent: overlapContent);

                chunks.Add(chunk);
            }
        }

        // If no chunks created, create one with the full content
        if (chunks.Count == 0)
        {
            var chunk = CreateHierarchicalChunk(
                content: section.Content,
                index: startIndex,
                startPosition: section.StartPosition,
                endPosition: section.EndPosition,
                profile: profile,
                options: options,
                level: section.Level,
                title: section.Title,
                sectionPath: sectionPath,
                parent: parent);

            chunks.Add(chunk);
        }

        return chunks;
    }

    /// <summary>
    /// Creates a chunk with hierarchical metadata.
    /// </summary>
    private DocumentChunk CreateHierarchicalChunk(
        string content,
        int index,
        int startPosition,
        int endPosition,
        ILanguageProfile profile,
        ChunkOptions options,
        int level,
        string? title,
        string? sectionPath,
        DocumentChunk? parent,
        string? overlapContent = null)
    {
        var chunk = CreateChunk(
            content: content,
            index: index,
            totalChunks: 0,
            startPosition: startPosition,
            endPosition: endPosition,
            profile: profile,
            options: options,
            startsAtBoundary: true,
            endsAtBoundary: true,
            overlapContent: overlapContent);

        // Set section path
        chunk.Location.SectionPath = sectionPath;

        // Set hierarchical metadata
        chunk.Metadata.ContainsSectionHeader = !string.IsNullOrEmpty(title);
        chunk.Metadata.Custom ??= new Dictionary<string, object>();
        chunk.Metadata.Custom[HierarchyLevelKey] = level;

        if (!string.IsNullOrEmpty(title))
        {
            chunk.Metadata.Custom[SectionTitleKey] = title;
        }

        if (parent != null)
        {
            chunk.Metadata.Custom[ParentIdKey] = parent.Id;
        }

        // Initialize empty child list
        chunk.Metadata.Custom[ChildIdsKey] = new List<string>();

        // Calculate importance score based on hierarchy level
        // Lower level (closer to root) = higher importance
        chunk.Metadata.QualityScore = Math.Max(0.5f, 1.0f - (level * 0.1f));

        return chunk;
    }

    /// <summary>
    /// Builds the section path from parent and current title.
    /// </summary>
    private static string? BuildSectionPath(DocumentChunk? parent, string? title)
    {
        if (string.IsNullOrEmpty(title))
            return parent?.Location.SectionPath;

        if (parent?.Location.SectionPath == null)
            return title;

        return $"{parent.Location.SectionPath} > {title}";
    }

    /// <summary>
    /// Gets the hierarchy level from chunk metadata.
    /// </summary>
    private static int GetHierarchyLevel(DocumentChunk chunk)
    {
        if (chunk.Metadata.Custom?.TryGetValue(HierarchyLevelKey, out var level) == true)
        {
            return level is int intLevel ? intLevel : 0;
        }
        return 0;
    }

    /// <summary>
    /// Updates child references in parent chunks.
    /// </summary>
    private static void UpdateChildReferences(List<DocumentChunk> chunks)
    {
        var chunkMap = chunks.ToDictionary(c => c.Id);

        foreach (var chunk in chunks)
        {
            if (chunk.Metadata.Custom?.TryGetValue(ParentIdKey, out var parentIdObj) == true &&
                parentIdObj is string parentId &&
                chunkMap.TryGetValue(parentId, out var parent))
            {
                if (parent.Metadata.Custom?.TryGetValue(ChildIdsKey, out var childIdsObj) == true &&
                    childIdsObj is List<string> childIds)
                {
                    childIds.Add(chunk.Id);
                }
            }
        }
    }

    /// <summary>
    /// Regex pattern for markdown headers.
    /// </summary>
    [GeneratedRegex(@"^(#{1,6})\s+(.+)$", RegexOptions.Multiline)]
    private static partial Regex HeaderRegex();

    /// <summary>
    /// Represents a document section parsed from headers.
    /// </summary>
    private sealed class DocumentSection
    {
        public string? Title { get; init; }
        public required string Content { get; init; }
        public int Level { get; init; }
        public int StartPosition { get; init; }
        public int EndPosition { get; init; }

        /// <summary>Where the text under the header starts in <see cref="Content"/>, which joins the two with one line break.</summary>
        public int BodyOffset { get; init; }

        /// <summary>Where the text under the header starts in the document.</summary>
        public int? BodyPosition { get; init; }

        /// <summary>The position in the document of an index into <see cref="Content"/>.</summary>
        public int PositionOf(int index) => BodyPosition is { } body && index >= BodyOffset
            ? body + index - BodyOffset
            : StartPosition + index;
        public string? HeaderLine { get; init; }
    }
}
