namespace FluxCurator.Core.Infrastructure.Languages;

using System.Text.RegularExpressions;

/// <summary>
/// Language profile for Korean text processing.
/// Supports formal (합니다체), informal (해요체), and casual (반말) speech styles.
/// </summary>
public sealed partial class KoreanLanguageProfile : LanguageProfileBase
{
    private static readonly HashSet<string> KoreanAbbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "씨.", "님.", "님께서.", "선생님.", "박사님.", "교수님.",
        "Dr.", "Mr.", "Mrs.", "Ms.", "Prof.",
        "등.", "외.", "예.", "cf.", "vs.",
        "(주)", "(유)", "(합)", "(재)"
    };

    /// <inheritdoc/>
    public override string LanguageCode => "ko";

    /// <inheritdoc/>
    public override string LanguageName => "Korean";

    /// <inheritdoc/>
    public override string SentenceEndPattern =>
        // Korean sentence endings: formal, informal, questions, exclamations
        @"(?<=[가-힣])(?:" +
            // Formal declarative: -습니다, -입니다, -됩니다, etc.
            @"습니다|입니다|됩니다|셨습니다|였습니다|" +
            // Formal interrogative: -습니까, -입니까
            @"습니까|입니까|" +
            // Semi-formal: -세요, -에요, -아요, -어요, -여요, -이에요, -예요
            @"세요|에요|아요|어요|여요|이에요|예요|" +
            // Informal: -어, -아, -지, -야, -냐, -네, -군, -는데
            @"어\.|아\.|지\.|야\.|냐\.|네\.|군\.|는데\.|" +
            // Connective endings that can end sentences
            @"다\.|라\.|까\.|나\.|" +
            // Past tense indicators
            @"었다|았다|였다|" +
            // Common ending combinations
            @"거든요|잖아요|던데요" +
        @")[\.\?!]*(?=\s|$)|" +
        // Standard punctuation, which also ends a question. A word and its "?" are not matched as one:
        // that read a run of Hangul without spaces again from each of its syllables.
        @"[\.!?。！？](?=\s|$)";

    /// <inheritdoc/>
    public override string SectionMarkerPattern =>
        // Korean section markers: bullet points, numbering, special characters
        @"^[\s]*(?:" +
            // Korean/CJK bullets: □, ■, ○, ●, ◎, ◇, ◆, ▶, ▷, ►, ☆, ★, ※, ㅇ
            @"[□■○●◎◇◆▶▷►☆★※ㅇ]|" +
            // Standard bullets: -, *, •
            @"[\-\*•]|" +
            // Numbering: 1., 1), (1), ①, ㉠, 가., 가), (가)
            @"\d+[\.\)]|" +
            @"\(\d+\)|" +
            @"[①-⑳]|" +
            @"[㉠-㉻]|" +
            @"[가-힣][\.\)]|" +
            @"\([가-힣]\)|" +
            // Roman numerals
            @"[IVXivx]+[\.\)]|" +
            // Korean title markers: 제1장, 제1절, 제1조
            @"제\s*\d+\s*[장절조항편부]|" +
            // Chapter markers: 1장, 1절
            @"\d+\s*[장절조항편부]" +
        @")[\s]*";

    /// <inheritdoc/>
    public override IReadOnlySet<string> Abbreviations => KoreanAbbreviations;

    /// <inheritdoc/>
    public override IReadOnlyList<int> FindSentenceBoundaries(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var boundaries = new List<int>();
        var matches = SentenceEndRegex.Matches(text);
        var enclosing = new QuotesAndParentheses(text);

        foreach (Match match in matches)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var endPos = match.Index + match.Length;

            // Skip if inside parentheses or quotes
            if (enclosing.Enclose(match.Index))
                continue;

            // Skip if this is an abbreviation
            if (IsAbbreviationEnding(text, match.Index) || IsListNumber(text, match.Index))
                continue;

            boundaries.Add(endPos);
        }

        // Ensure we include the end of text
        if (boundaries.Count == 0 || boundaries[^1] != text.Length)
        {
            boundaries.Add(text.Length);
        }

        return boundaries;
    }

    /// <inheritdoc/>
    public override IReadOnlyList<(int Start, int End, string Header)> FindSectionHeaders(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var headers = new List<(int Start, int End, string Header)>();

        // Find Korean chapter/section markers
        foreach (Match match in ChapterMarker().Matches(text))
        {
            headers.Add((match.Index, match.Index + match.Length, match.Value.Trim()));
        }

        // Find markdown-style headers
        foreach (Match match in MarkdownHeader().Matches(text))
        {
            headers.Add((match.Index, match.Index + match.Length, match.Value.Trim()));
        }

        // Sort by position
        headers.Sort((a, b) => a.Start.CompareTo(b.Start));

        return headers;
    }

    /// <summary>
    /// Says whether a position is inside quotes or parentheses. Asked for positions in ascending order, it reads the text once:
    /// counting from the start of the text for every sentence end took hours on a text of tens of millions of characters.
    /// </summary>
    /// <remarks>
    /// A mark encloses text only when its partner follows in the same paragraph and near: an inch or year mark (<c>5"</c>,
    /// <c>'26</c>), an enumerator (<c>1)</c>) or a parenthesis nobody closed does not swallow the sentence ends after it.
    /// </remarks>
    private sealed class QuotesAndParentheses(string text)
    {
        // How far the partner may be. Quoted speech longer than this is worth splitting at its sentences.
        private const int Reach = 1000;

        private int _read;
        private int _enclosedUntil = -1;

        public bool Enclose(int position)
        {
            while (_read < position)
            {
                var close = FindClose(_read);
                if (close < 0)
                {
                    _read++;
                    continue;
                }

                _enclosedUntil = close;
                _read = close + 1;
            }

            return position <= _enclosedUntil;
        }

        /// <summary>The position of the mark that closes the one at <paramref name="open"/>, or -1 when nothing opens there.</summary>
        private int FindClose(int open)
        {
            var mark = text[open];
            switch (mark)
            {
                case '\'' or '"':
                    // After a letter or digit it closes, or is an apostrophe or an inch mark; before a digit ' marks a year.
                    if (open > 0 && char.IsLetterOrDigit(text[open - 1]))
                        return -1;
                    if (mark == '\'' && open + 1 < text.Length && char.IsAsciiDigit(text[open + 1]))
                        return -1;
                    return FindPartner(open, mark, mark);
                case '「':
                    return FindPartner(open, mark, '」');
                case '『':
                    return FindPartner(open, mark, '』');
                case '(':
                    return FindPartner(open, mark, ')');
                default:
                    return -1;
            }
        }

        private int FindPartner(int open, char opening, char closing)
        {
            var depth = 0;
            var end = Math.Min(text.Length, open + 1 + Reach);
            for (var i = open + 1; i < end; i++)
            {
                var c = text[i];
                if (c == closing)
                {
                    if (depth == 0)
                        return i;
                    depth--;
                }
                else if (c == opening)
                {
                    depth++;
                }
                else if (c == '\n' && IsBlankLineAfter(i))
                {
                    return -1;
                }
            }

            return -1;
        }

        private bool IsBlankLineAfter(int newline)
        {
            for (var i = newline + 1; i < text.Length; i++)
            {
                if (text[i] == '\n')
                    return true;
                if (!char.IsWhiteSpace(text[i]))
                    return false;
            }

            return false;
        }
    }

    [GeneratedRegex(@"^[\s]*(?:제\s*\d+\s*[장절조항편부]|\d+\s*[장절조항편부])[^\n]*", RegexOptions.Multiline)]
    private static partial Regex ChapterMarker();

    [GeneratedRegex(@"^#{1,6}\s+[^\n]+", RegexOptions.Multiline)]
    private static partial Regex MarkdownHeader();
}
