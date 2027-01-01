namespace FluxCurator.Core.Infrastructure.Languages;

using System.Text.RegularExpressions;
using FluxCurator.Core.Core;
using TokenEstimation;

/// <summary>
/// Base implementation for language profiles with common functionality.
/// </summary>
public abstract partial class LanguageProfileBase : ILanguageProfile
{
    private Regex? _sentenceEndRegex;
    private Regex? _sectionMarkerRegex;

    /// <inheritdoc/>
    public abstract string LanguageCode { get; }

    /// <inheritdoc/>
    public abstract string LanguageName { get; }

    /// <inheritdoc/>
    public abstract string SentenceEndPattern { get; }

    /// <inheritdoc/>
    public abstract string SectionMarkerPattern { get; }

    /// <inheritdoc/>
    public abstract IReadOnlySet<string> Abbreviations { get; }

    /// <summary>
    /// Gets the compiled sentence end regex.
    /// </summary>
    protected Regex SentenceEndRegex =>
        _sentenceEndRegex ??= new Regex(SentenceEndPattern, RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>
    /// Gets the compiled section marker regex.
    /// </summary>
    protected Regex SectionMarkerRegex =>
        _sectionMarkerRegex ??= new Regex(SectionMarkerPattern, RegexOptions.Compiled | RegexOptions.Multiline);

    /// <inheritdoc/>
    public IReadOnlyList<int> FindSentenceBoundaries(string text) => FindSentenceBoundaries(text, CancellationToken.None);

    /// <inheritdoc/>
    public virtual IReadOnlyList<int> FindSentenceBoundaries(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var boundaries = new List<int>();
        var matches = SentenceEndRegex.Matches(text);

        foreach (Match match in matches)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var endPos = SentenceEnd.Find(text, match.Index, match.Length, this);
            if (endPos >= 0 && (boundaries.Count == 0 || endPos > boundaries[^1]))
                boundaries.Add(endPos);
        }

        // Ensure we include the end of text if not already
        if (boundaries.Count == 0 || boundaries[^1] != text.Length)
        {
            boundaries.Add(text.Length);
        }

        return boundaries;
    }

    /// <inheritdoc/>
    public virtual IReadOnlyList<int> FindParagraphBoundaries(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var boundaries = new List<int>();
        var matches = ParagraphBreak().Matches(text);

        foreach (Match match in matches)
        {
            boundaries.Add(match.Index + match.Length);
        }

        // Ensure we include the end of text
        if (boundaries.Count == 0 || boundaries[^1] != text.Length)
        {
            boundaries.Add(text.Length);
        }

        return boundaries;
    }

    /// <inheritdoc/>
    public virtual IReadOnlyList<(int Start, int End, string Header)> FindSectionHeaders(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var headers = new List<(int Start, int End, string Header)>();
        var matches = SectionMarkerRegex.Matches(text);

        foreach (Match match in matches)
        {
            headers.Add((match.Index, match.Index + match.Length, match.Value.Trim()));
        }

        return headers;
    }

    /// <summary>
    /// Characters per token for each kind of character. A profile whose language spends more tokens on a kind than
    /// English text does (German compounds, Spanish inflection, Thai or Vietnamese script) overrides the ratio of that kind,
    /// fitted to o200k_base on that language's text; the other kinds keep the shared values, so mixed text stays consistent.
    /// </summary>
    private protected virtual CharTokenRatios TokenRatios => CharTokenRatios.O200k;

    /// <inheritdoc/>
    /// <remarks>
    /// Charged per kind of character (Latin, Hangul, kana, Han, digits, punctuation, whitespace runs, other scripts) at
    /// ratios fitted to o200k_base (<see cref="TokenRatios"/>).
    /// </remarks>
    public virtual int EstimateTokenCount(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        return Math.Max(1, CharTokenEstimator.Count(text, TokenRatios));
    }

    /// <summary>
    /// Whether the period at the position belongs to one of the <see cref="Abbreviations"/>, which may be of several words (<c>et al.</c>).
    /// </summary>
    protected virtual bool IsAbbreviationEnding(string text, int position)
    {
        if (position < 1)
            return false;

        // The word before the period, then that word and the one before it.
        var start = position;
        for (var words = 0; words < 2; words++)
        {
            while (words > 0 && start > 0 && text[start - 1] == ' ')
                start--;

            var wordStart = start;
            while (wordStart > 0 && position - wordStart < 20 && !char.IsWhiteSpace(text[wordStart - 1]))
                wordStart--;
            if (wordStart == start)
                return false;

            start = wordStart;
            var word = text[start..(position + 1)];
            if (Abbreviations.Contains(word) || Abbreviations.Contains(word.TrimStart(SentenceEnd.Opening)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Words that open a sentence and are no part of a name: before one of them an initial or one of the abbreviations
    /// of <see cref="EndingAbbreviations"/> does end the sentence (<c>vitamin C. The</c>, <c>Acme Inc. However</c>).
    /// </summary>
    private protected virtual IReadOnlySet<string> SentenceOpeners => NoWords;

    /// <summary>The <see cref="Abbreviations"/> that are often the last word of a sentence, as a title or "Fig." never is.</summary>
    private protected virtual IReadOnlySet<string> EndingAbbreviations => NoWords;

    /// <summary>Whether a number with a period is an ordinal in this language (German <c>am 3. Mai</c>).</summary>
    private protected virtual bool HasOrdinalPeriod => false;

    internal bool OpensSentence(string word) => SentenceOpeners.Contains(word);

    internal bool MayEndSentence(string word) => EndingAbbreviations.Contains(word);

    internal bool IsAbbreviation(string text, int position) => IsAbbreviationEnding(text, position);

    internal bool IsOrdinalLanguage => HasOrdinalPeriod;

    private static readonly HashSet<string> NoWords = [];

    /// <summary>
    /// Whether the period at the position numbers an item (<c>1. </c>, <c>a. </c>, <c>가. </c> at the start of a line with text after
    /// it) and so ends no sentence: cut there, a chunk ends with the bare number and the next one starts without it.
    /// </summary>
    internal static bool IsListNumber(string text, int position)
    {
        if (text[position] != '.')
            return false;

        var start = position;
        while (start > 0 && position - start < 3 && char.IsAsciiDigit(text[start - 1]))
            start--;
        if (start == position && start > 0 && (char.IsAsciiLetter(text[start - 1]) || "가나다라마바사아자차카타파하".Contains(text[start - 1], StringComparison.Ordinal)))
            start--;
        if (start == position)
            return false;

        for (var i = start - 1; i >= 0 && text[i] != '\n'; i--)
        {
            if (!char.IsWhiteSpace(text[i]))
                return false;
        }

        for (var i = position + 1; i < text.Length && text[i] != '\n'; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
                return true;
        }

        return false;
    }

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex ParagraphBreak();
}
