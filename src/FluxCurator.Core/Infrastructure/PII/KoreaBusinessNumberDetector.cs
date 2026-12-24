namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Domain;

/// <summary>
/// Detects Korean business registration numbers (사업자등록번호): the written form <c>123-45-67891</c> on its own, and the same
/// ten digits written together or with other separators when a business-number word comes before them on the same line
/// (<c>사업자</c>, <c>business registration</c>, <c>biz_no</c>, <c>brn</c>). Either way the check digit has to match, so an
/// order number or a timestamp of the same length is left alone.
/// </summary>
public sealed partial class KoreaBusinessNumberDetector : PIIDetectorBase
{
    /// <summary>Words that say the next value is a business registration number.</summary>
    private static readonly string[] ContextWords =
    [
        "사업자", "business registration", "business_registration", "business-registration", "businessregistration",
        "biz_no", "biz no", "biz-no", "bizno", "biz_reg", "brn",
    ];

    private static readonly int[] Weights = [1, 3, 7, 1, 3, 7, 1, 3, 5];

    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.TaxId;

    /// <inheritdoc/>
    public override string Name => "Korea Business Registration Number Detector";

    /// <inheritdoc/>
    protected override string Pattern => PatternText;

    private const string PatternText =
        NumberStart + @"(?:(?<written>[1-9]\d{2}-\d{2}-\d{5})|[1-9]\d{2}[- .]?\d{2}[- .]?\d{5})" + NumberEnd;

    [GeneratedRegex(PatternText)]
    private static partial Regex GeneratedPattern();

    /// <inheritdoc/>
    protected override Regex CreateRegex() => GeneratedPattern();

    /// <inheritdoc/>
    protected override RegexOptions RegexOptions => RegexOptions.Compiled;

    /// <inheritdoc/>
    public override IReadOnlyList<PIIMatch> Detect(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var matches = new List<PIIMatch>();
        foreach (Match match in CompiledPattern.Matches(text))
        {
            if (HasValidCheckDigit(NormalizeValue(match.Value))
                && (match.Groups["written"].Success || HasContextBefore(text, match.Index, ContextWords)))
            {
                matches.Add(PIIMatch.Create(PIIType, match.Value, match.Index, 0.95f));
            }
        }

        return matches;
    }

    /// <inheritdoc/>
    public override bool ContainsPII(string text) => Detect(text).Count > 0;

    private static bool HasValidCheckDigit(string digits)
    {
        var sum = (digits[8] - '0') * 5 / 10;
        for (var i = 0; i < Weights.Length; i++)
            sum += (digits[i] - '0') * Weights[i];

        return (10 - (sum % 10)) % 10 == digits[9] - '0';
    }
}
