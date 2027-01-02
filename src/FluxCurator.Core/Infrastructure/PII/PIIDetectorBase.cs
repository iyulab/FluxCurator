namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Core;
using FluxCurator.Core.Domain;

/// <summary>
/// Base class for PII detectors with common regex-based detection.
/// </summary>
public abstract class PIIDetectorBase : IPIIDetector
{
    private Regex? _compiledPattern;

    // The character of a JSON escape (\n, \t, \u003c): after it the escaped text goes on, whatever letter it ends in.
    private const string JsonEscapeBody = "(?-i:[bfnrt]|u[0-9A-Fa-f]{4})";

    /// <summary>
    /// Lookbehind asserting that a match starts right after a JSON escape sequence (<c>\n</c>, <c>\t</c>,
    /// <c>\u003c</c>), as in a log line serialized as a JSON string.
    /// </summary>
    protected const string AfterJsonEscape = @"(?<=\\" + JsonEscapeBody + ")";

    /// <summary>
    /// Lookbehind asserting that a match does not start at the letter of a JSON escape sequence, so masking never
    /// takes the <c>n</c> of <c>\n</c> and leaves a backslash that makes the JSON unreadable.
    /// </summary>
    protected const string NotInsideJsonEscape = @"(?<!\\(?=" + JsonEscapeBody + "))";

    /// <summary>
    /// Lookbehind asserting that a match does not start in the middle of a run of ASCII letters or digits.
    /// Place it at the start of <see cref="Pattern"/> so a detector never reports a slice of a longer token
    /// such as an identifier, a hash or a timestamp.
    /// </summary>
    /// <remarks>
    /// Unlike <c>\b</c>, which treats every Unicode letter as a word character, this only looks at ASCII
    /// letters and digits, so a value glued to text in a script written without spaces
    /// (for example <c>연락처010-1234-5678로</c>) still matches. The letter of a JSON escape sequence is not part of the
    /// token after it: the address in <c>one\n203.0.113.45</c> starts at the 2.
    /// </remarks>
    protected const string TokenStart = "(?:(?<![0-9A-Za-z])" + NotInsideJsonEscape + "|" + AfterJsonEscape + ")";

    /// <summary>
    /// Lookahead asserting that a match does not end in the middle of a run of ASCII letters or digits.
    /// The counterpart of <see cref="TokenStart"/>; place it at the end of <see cref="Pattern"/>.
    /// </summary>
    protected const string TokenEnd = "(?![0-9A-Za-z])";

    /// <summary>
    /// <see cref="TokenStart"/>, and additionally not a group of a longer hyphenated or colon-separated number: a
    /// match does not start right after a digit and a hyphen, or a digit and a colon. Use it for numeric
    /// identifiers, so the last group of <c>550e8400-e29b-41d4-a716-446655440000</c> is not read as a twelve-digit
    /// ID on its own, and the seconds of <c>10:24:03.5968830</c> are not read as a phone number. The fraction of a
    /// decimal number (<c>1642990909.850305080</c>) is not an identifier either; a number written in groups after a
    /// list number (<c>1.010-1234-5678</c>) is.
    /// </summary>
    protected const string NumberStart =
        TokenStart + "(?<![0-9][-:])" + @"(?<![0-9]\.(?=[0-9])(?![0-9]{1,6}[-.][0-9]|[0-9]{1,4} [0-9]))";

    /// <summary>
    /// The counterpart of <see cref="NumberStart"/>: <see cref="TokenEnd"/>, and a match does not end right before
    /// a hyphen and a digit, or a colon and a digit.
    /// </summary>
    protected const string NumberEnd = "(?![-:][0-9])" + TokenEnd;

    /// <inheritdoc/>
    public abstract PIIType PIIType { get; }

    /// <inheritdoc/>
    public abstract string Name { get; }

    /// <summary>
    /// Gets the regex pattern for detection.
    /// </summary>
    protected abstract string Pattern { get; }

    /// <summary>
    /// Gets the regex options for pattern matching.
    /// </summary>
    protected virtual RegexOptions RegexOptions => RegexOptions.Compiled | RegexOptions.IgnoreCase;

    /// <summary>
    /// Gets the compiled regex pattern.
    /// </summary>
    protected Regex CompiledPattern => _compiledPattern ??= CreateRegex();

    /// <summary>
    /// Creates the regex for <see cref="Pattern"/> and <see cref="RegexOptions"/>, once per detector instance.
    /// </summary>
    /// <remarks>
    /// The default constructs it at run time. A detector whose pattern is a constant can return a
    /// <see cref="GeneratedRegexAttribute"/> method instead: the matcher is then compiled with the library, so it runs at
    /// full speed under Native AOT (where <see cref="RegexOptions.Compiled"/> falls back to the interpreter) and costs no
    /// construction at startup. Every built-in detector does.
    /// </remarks>
    protected virtual Regex CreateRegex() => new(Pattern, RegexOptions);

    /// <inheritdoc/>
    public virtual IReadOnlyList<PIIMatch> Detect(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var matches = new List<PIIMatch>();
        var regexMatches = CompiledPattern.Matches(text);

        foreach (Match match in regexMatches)
        {
            if (ValidateMatch(text, match.Index, match.Value, out var confidence))
                matches.Add(CreateMatch(match.Value, match.Index, confidence));
        }

        return matches;
    }

    /// <inheritdoc/>
    public virtual bool ContainsPII(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        foreach (Match match in CompiledPattern.Matches(text))
        {
            if (ValidateMatch(text, match.Index, match.Value, out _))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Validates a matched value and returns a confidence score.
    /// Override to add custom validation logic.
    /// </summary>
    /// <param name="value">The matched value to validate.</param>
    /// <param name="confidence">The confidence score (0.0 to 1.0).</param>
    /// <returns>True if the match is valid.</returns>
    protected virtual bool ValidateMatch(string value, out float confidence)
    {
        confidence = 1.0f;
        return true;
    }

    /// <summary>
    /// Validates a matched value where it stands in the text, for a value whose shape alone does not say what it is.
    /// The default judges the value alone (<see cref="ValidateMatch(string, out float)"/>).
    /// </summary>
    /// <param name="text">The text being searched.</param>
    /// <param name="index">Where the value starts in <paramref name="text"/>.</param>
    /// <param name="value">The matched value to validate.</param>
    /// <param name="confidence">The confidence score (0.0 to 1.0).</param>
    /// <returns>True if the match is valid.</returns>
    protected virtual bool ValidateMatch(string text, int index, string value, out float confidence) =>
        ValidateMatch(value, out confidence);

    private protected virtual PIIMatch CreateMatch(string value, int index, float confidence) =>
        PIIMatch.Create(PIIType, value, index, confidence);

    /// <summary>
    /// Whether one of <paramref name="words"/> appears on the same line within <paramref name="window"/> characters
    /// before <paramref name="index"/>, compared case-insensitively. For values whose shape alone is too common to call
    /// PII - a run of hyphenated digits is an account number only when the text says so.
    /// </summary>
    protected static bool HasContextBefore(string text, int index, IReadOnlyList<string> words, int window = 40)
    {
        if (index <= 0)
            return false;

        var start = Math.Max(0, index - window);
        var lineStart = text.LastIndexOf('\n', index - 1);
        if (lineStart >= start)
            start = lineStart + 1;

        var before = text.AsSpan(start, index - start);
        foreach (var word in words)
        {
            if (before.Contains(word, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the separators of <paramref name="value"/> stand where its written form has them: none at all, or one
    /// after every group of <paramref name="groups"/> digits. <c>2157 18067894</c> is two columns of a table, not a number
    /// written 4-4-4.
    /// </summary>
    private protected static bool IsWrittenInGroups(string value, ReadOnlySpan<int> groups)
    {
        var separators = value.Count(c => !char.IsDigit(c));
        if (separators == 0)
            return true;
        if (separators != groups.Length - 1)
            return false;

        var at = 0;
        foreach (var group in groups[..^1])
        {
            at += group;
            if (at >= value.Length || char.IsDigit(value[at]))
                return false;
            at++;
        }

        return true;
    }

    /// <summary>
    /// Normalizes a value by removing common separators.
    /// </summary>
    protected static string NormalizeValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.Replace("-", "")
                    .Replace(" ", "")
                    .Replace(".", "")
                    .Replace("(", "")
                    .Replace(")", "");
    }
}
