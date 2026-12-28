namespace FluxCurator.Core.Infrastructure.Chunking;

using FluxCurator.Core.Domain;

/// <summary>Says where in the document chunks were cut from.</summary>
internal static class ChunkLines
{
    /// <summary>
    /// Sets <see cref="ChunkLocation.StartLine"/> and <see cref="ChunkLocation.EndLine"/> from the positions of each chunk in
    /// <paramref name="text"/>: the lines its first and its last character other than whitespace are on. The line starts are
    /// found once, so the cost grows with the document and not with the document times its chunks.
    /// </summary>
    public static void Locate(string text, IEnumerable<DocumentChunk> chunks)
    {
        List<int>? lineStarts = null;
        foreach (var chunk in chunks)
        {
            var location = chunk.Location;
            lineStarts ??= LineStarts(text);

            var start = Math.Clamp(location.StartPosition, 0, text.Length);
            var end = Math.Clamp(location.EndPosition, start, text.Length);
            while (start < end && char.IsWhiteSpace(text[start]))
                start++;
            while (end > start && char.IsWhiteSpace(text[end - 1]))
                end--;

            // A trimmed chunk is where its text is, not where the whitespace before it was.
            if (chunk.Content.Length > 0 && end > start)
            {
                if (!char.IsWhiteSpace(chunk.Content[0]))
                    location.StartPosition = start;
                if (!char.IsWhiteSpace(chunk.Content[^1]))
                    location.EndPosition = end;
            }

            location.StartLine = LineOf(lineStarts, start);
            location.EndLine = LineOf(lineStarts, Math.Max(start, end - 1));
        }
    }

    /// <summary>
    /// Sets the positions of the <paramref name="pieces"/> a chunk was split into by following their characters through the
    /// chunk's stretch of <paramref name="text"/>. Whitespace is passed over, since a chunk can hold other line breaks than the
    /// text. A chunk that is more than its stretch of the text (a table's repeated header) keeps the positions it has.
    /// </summary>
    public static void LocatePieces(string text, DocumentChunk chunk, IReadOnlyList<DocumentChunk> pieces)
    {
        var start = Math.Clamp(chunk.Location.StartPosition, 0, text.Length);
        var end = Math.Clamp(chunk.Location.EndPosition, start, text.Length);
        var located = new List<(int Start, int End)>(pieces.Count);
        var position = start;
        foreach (var piece in pieces)
        {
            var overlap = piece.Metadata.OverlapFromPrevious;
            var from = !string.IsNullOrEmpty(overlap) && piece.Content.StartsWith(overlap, StringComparison.Ordinal) ? overlap.Length : 0;
            var first = -1;
            foreach (var c in piece.Content.AsSpan(from))
            {
                if (char.IsWhiteSpace(c))
                    continue;

                while (position < end && char.IsWhiteSpace(text[position]))
                    position++;
                if (position >= end || text[position] != c)
                    return;

                if (first < 0)
                    first = position;
                position++;
            }

            located.Add((first < 0 ? position : first, position));
        }

        for (var i = 0; i < pieces.Count; i++)
        {
            pieces[i].Location.StartPosition = located[i].Start;
            pieces[i].Location.EndPosition = located[i].End;
        }
    }

    private static List<int> LineStarts(string text)
    {
        List<int> starts = [0];
        for (var i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', i + 1))
            starts.Add(i + 1);

        return starts;
    }

    private static int LineOf(List<int> lineStarts, int position)
    {
        var found = lineStarts.BinarySearch(position);
        return found >= 0 ? found + 1 : ~found;
    }
}
