namespace FluxCurator.Core.Infrastructure.PII.NationalId;

using System.Text.RegularExpressions;
using FluxCurator.Core.Core;
using FluxCurator.Core.Domain;

/// <summary>
/// Base class for national ID detectors with language/country awareness.
/// </summary>
public abstract class NationalIdDetectorBase : PIIDetectorBase, INationalIdDetector
{
    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.NationalId;

    /// <inheritdoc/>
    public abstract string LanguageCode { get; }

    /// <inheritdoc/>
    public abstract string NationalIdType { get; }

    /// <inheritdoc/>
    public abstract string FormatDescription { get; }

    /// <inheritdoc/>
    public abstract string CountryName { get; }

    /// <summary>The confidence of a value whose shape fits and whose check digit does not.</summary>
    private protected const float WrongCheckDigit = 0.85f;

    // Words that name a national ID whatever the country.
    private static readonly string[] CommonWords = ["national id", "national_id", "nationalid", "identity number"];

    /// <summary>
    /// The words that name this ID. When set, a value whose check digit does not hold is an ID only in its written form
    /// (<see cref="WrittenSeparators"/>) or after one of them on the same line: a bare run of digits of the right length is
    /// far more often an order, a lot or an amount. Null when the shape itself (a birth date, a region code) is evidence enough.
    /// </summary>
    private protected virtual IReadOnlyList<string>? IdWords => null;

    /// <summary>
    /// How many separators the written form of this ID has; fewer is another number (<c>20261227-0001</c> is an order, not
    /// a My Number). Zero when the ID is written without any.
    /// </summary>
    private protected virtual int WrittenSeparators => 0;

    /// <summary>
    /// Whether <paramref name="value"/> is separated the way this ID is written, or not at all. A value separated elsewhere
    /// is two numbers side by side, whatever its check digit, unless a word names it.
    /// </summary>
    private protected virtual bool IsSeparatedAsWritten(string value) => true;

    /// <inheritdoc/>
    protected override bool ValidateMatch(string text, int index, string value, out float confidence)
    {
        if (!ValidateMatch(value, out confidence))
            return false;
        if (!IsSeparatedAsWritten(value) && !IsNamedBefore(text, index))
            return false;

        return IdWords is null || confidence != WrongCheckDigit
            || (WrittenSeparators > 0 && value.Count(c => c is '-' or ' ' or '.') == WrittenSeparators)
            || IsNamedBefore(text, index);
    }

    /// <summary>
    /// Whether one of <see cref="IdWords"/> stands as a word of its own on the same line, within 40 characters before
    /// <paramref name="index"/>. A word ends where the letters end or the case turns (<c>userSsn</c>, <c>cpfNumber</c>),
    /// so the <c>nie</c> of <c>companies</c> names nothing.
    /// </summary>
    private protected bool IsNamedBefore(string text, int index)
    {
        var start = Math.Max(0, index - 40);
        for (var i = index - 1; i >= start; i--)
        {
            if (text[i] is '\n' or '\r')
                start = i + 1;
        }

        return ContainsWord(text, start, index, IdWords ?? []) || ContainsWord(text, start, index, CommonWords);
    }

    private static bool ContainsWord(string text, int start, int end, IReadOnlyList<string> words)
    {
        foreach (var word in words)
        {
            for (var at = start; at < end; at++)
            {
                at = text.IndexOf(word, at, end - at, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                    break;
                if (IsWordEdge(text, at) && IsWordEdge(text, at + word.Length))
                    return true;
            }
        }

        return false;
    }

    // Only Latin letters run on into a word: Korean, Japanese and Chinese are written against it without a space.
    private static bool IsWordEdge(string text, int at) =>
        at <= 0 || at >= text.Length || !IsLatinLetter(text[at - 1]) || !IsLatinLetter(text[at])
        || (char.IsLower(text[at - 1]) && char.IsUpper(text[at]));

    private static bool IsLatinLetter(char c) => c < '\u0250' && char.IsLetter(c);

    private protected override PIIMatch CreateMatch(string value, int index, float confidence) =>
        PIIMatch.Create(PIIType, value, index, confidence, NationalIdType);
}
