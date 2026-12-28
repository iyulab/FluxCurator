namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Domain;

/// <summary>
/// Detects phone numbers in text.
/// Supports Korean, US, and international formats.
/// </summary>
public sealed partial class PhoneDetector : PIIDetectorBase
{
    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.Phone;

    /// <inheritdoc/>
    public override string Name => "Phone Detector";

    /// <inheritdoc/>
    protected override string Pattern => PatternText;

    // Mobile, area, internet telephony, toll-free and personal numbers.
    private const string KoreanPrefix = @"0(?:1[016789]|[2-6][1-5]?|70|80|50\d)";

    private const string PatternText =
        NumberStart + @"(?:" +
            // Korean mobile: 010-1234-5678, 010.1234.5678, 01012345678
            @"01[016789][-.\s]?\d{3,4}[-.\s]?\d{4}|" +
            // Korean number with its first part in parentheses: (02) 555-1234, (010) 1234-5678, (070) 1234-5678
            @"\(" + KoreanPrefix + @"\)\s?\d{3,4}[-.\s]?\d{4}|" +
            // ... or with the closing one alone, as Korean documents often write it: 02)555-1234, 031) 123-4567
            KoreanPrefix + @"\)\s?\d{3,4}[-.\s]\d{4}|" +
            // Korean landline: 02-1234-5678, 031-123-4567
            @"0[2-6][1-5]?[-.\s]?\d{3,4}[-.\s]?\d{4}|" +
            // Korean service numbers: 1588-1234, 1544-1234. The four-digit service numbers
            // need a separator: a bare 15xxxxxx / 16xxxxxx / 18xxxxxx is far more often an amount or a size.
            @"1(?:5[0-9]{2}|6[0-9]{2}|8[0-9]{2})[-.\s]\d{4}|" +
            // Korean numbers without an area: 070-1234-5678 (internet telephony), 080-123-4567 (toll-free),
            // 0505-123-4567 (personal and virtual numbers)
            @"070[-.\s]?\d{4}[-.\s]?\d{4}|" +
            @"(?:080|050\d)[-.\s]?\d{3,4}[-.\s]?\d{4}|" +
            // International format with country code: +82-10-1234-5678, +1-234-567-8900
            @"\+\d{1,3}[-.\s]?\d{1,4}[-.\s]?\d{1,4}[-.\s]?\d{1,4}(?:[-.\s]?\d{1,4})?|" +
            // US format: (123) 456-7890, 123-456-7890. Separators are required: a bare run of ten
            // digits is as likely to be a count, an amount or an identifier as a phone number.
            @"(?:\(\d{3}\)\s?|\d{3}[-.\s])\d{3}[-.\s]\d{4}" +
        @")" + NumberEnd;

    [GeneratedRegex(PatternText, RegexOptions.IgnoreCase)]
    private static partial Regex GeneratedPattern();

    /// <inheritdoc/>
    protected override Regex CreateRegex() => GeneratedPattern();

    /// <inheritdoc/>
    protected override bool ValidateMatch(string value, out float confidence)
    {
        confidence = 0.0f;

        if (string.IsNullOrEmpty(value))
            return false;

        var normalized = NormalizeValue(value);

        // Check minimum length (Korean special numbers are 8 digits, e.g. 1588-1234)
        if (normalized.Length < 8)
            return false;

        // Check maximum length
        if (normalized.Length > 15)
            return false;

        // Korean mobile validation
        if (IsKoreanMobile(normalized))
        {
            confidence = 0.95f;
            return true;
        }

        // Korean numbers without an area (070, 080, 050x)
        if (IsKoreanNonGeographic(normalized))
        {
            confidence = 0.95f;
            return true;
        }

        // Korean landline validation
        if (IsKoreanLandline(normalized))
        {
            confidence = 0.9f;
            return true;
        }

        // Korean service numbers (1588-1234)
        if (IsKoreanSpecial(normalized))
        {
            confidence = 0.9f;
            return true;
        }

        // International format
        if (value.StartsWith('+'))
        {
            confidence = 0.85f;
            return true;
        }

        // US format
        if (IsUSFormat(normalized))
        {
            confidence = 0.85f;
            return true;
        }

        // Generic phone number pattern
        if (normalized.All(char.IsDigit) && normalized.Length >= 10)
        {
            confidence = 0.7f;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks if the number is a Korean mobile number.
    /// Korean mobile: 010, 011, 016, 017, 018, 019
    /// </summary>
    private static bool IsKoreanMobile(string normalized)
    {
        if (normalized.Length < 10 || normalized.Length > 11)
            return false;

        if (!normalized.StartsWith("01", StringComparison.Ordinal))
            return false;

        var prefix = normalized[..3];
        var validPrefixes = new[] { "010", "011", "016", "017", "018", "019" };

        return validPrefixes.Contains(prefix);
    }

    /// <summary>
    /// Checks if the number is a Korean landline.
    /// Seoul: 02, Other regions: 031-064
    /// </summary>
    private static bool IsKoreanLandline(string normalized)
    {
        if (normalized.Length < 9 || normalized.Length > 11)
            return false;

        // Seoul (02)
        if (normalized.StartsWith("02", StringComparison.Ordinal))
            return true;

        // Other regions (031-064)
        if (normalized.StartsWith('0') && normalized.Length >= 2)
        {
            var areaCode = normalized[1..3];
            if (int.TryParse(areaCode, out var code))
            {
                return code >= 31 && code <= 64;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks if the number is a Korean number that belongs to no area: 070 (internet telephony), 080 (toll-free) or
    /// 050x (personal and virtual numbers).
    /// </summary>
    private static bool IsKoreanNonGeographic(string normalized) =>
        (normalized.StartsWith("070", StringComparison.Ordinal) && normalized.Length == 11)
        || (normalized.StartsWith("080", StringComparison.Ordinal) && normalized.Length is 10 or 11)
        || (normalized.StartsWith("050", StringComparison.Ordinal) && normalized.Length is 11 or 12);

    /// <summary>
    /// Checks if the number is a Korean four-digit-prefix service number (15xx, 16xx, 18xx).
    /// </summary>
    private static bool IsKoreanSpecial(string normalized) =>
        normalized.Length == 8
        && (normalized.StartsWith("15", StringComparison.Ordinal) || normalized.StartsWith("16", StringComparison.Ordinal)
            || normalized.StartsWith("18", StringComparison.Ordinal));

    /// <summary>
    /// Checks if the number matches US format.
    /// </summary>
    private static bool IsUSFormat(string normalized)
    {
        if (normalized.Length != 10)
            return false;

        // US numbers don't start with 0 or 1
        var firstDigit = normalized[0];
        return firstDigit >= '2' && firstDigit <= '9';
    }
}
