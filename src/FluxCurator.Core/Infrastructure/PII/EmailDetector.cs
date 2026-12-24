namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Domain;

/// <summary>
/// Detects email addresses in text.
/// </summary>
public sealed partial class EmailDetector : PIIDetectorBase
{
    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.Email;

    /// <inheritdoc/>
    public override string Name => "Email Detector";

    /// <inheritdoc/>
    /// <remarks>
    /// Local parts and domain labels may use any script (RFC 6531 addresses such as <c>홍길동@회사.kr</c> and
    /// internationalised domain names). The match starts where the run of local-part characters starts, so it never
    /// begins inside a longer word, and scanning stays linear on long runs that contain no <c>@</c>. An ASCII top-level
    /// domain ends at the first character that is not an ASCII letter or digit, so a particle written directly after
    /// the address (<c>홍길동@회사.kr로</c>) is not taken into it.
    /// </remarks>
    /// <inheritdoc/>
    protected override string Pattern => PatternText;

    private const string PatternText =
        @"(?:(?<![\p{L}\p{M}\p{N}._%+-])" + NotInsideJsonEscape + "|" + AfterJsonEscape + ")" +
        @"[\p{L}\p{M}\p{N}._%+-]+@" +
        // Not the userinfo@host of a URL's authority (scheme://user:password@host, https://token@host): that is a
        // credential or a user name and a host, not an address someone receives mail at. Checked only once an @ has
        // matched, so a long run with no @ is still scanned in linear time.
        @"(?<![A-Za-z][A-Za-z0-9+.\-]*://[^\s/?#@]*@)" +
        @"[\p{L}\p{M}\p{N}.-]+\." +
        @"(?:[A-Za-z]{2,63}" + TokenEnd + @"|[\p{L}\p{M}-[A-Za-z]]{2,63})";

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

        // Basic structure validation
        var atIndex = value.IndexOf('@');
        if (atIndex <= 0 || atIndex >= value.Length - 1)
            return false;

        var local = value[..atIndex];
        var domain = value[(atIndex + 1)..];

        // Local part validation
        if (local.Length == 0 || local.Length > 64)
            return false;

        if (local.StartsWith('.') || local.EndsWith('.') || local.Contains(".."))
            return false;

        // Domain validation
        if (domain.Length == 0 || domain.Length > 255)
            return false;

        var lastDot = domain.LastIndexOf('.');
        if (lastDot <= 0 || lastDot >= domain.Length - 1)
            return false;

        var tld = domain[(lastDot + 1)..];
        if (tld.Length < 2)
            return false;

        // Calculate confidence based on TLD commonality
        confidence = GetTLDConfidence(tld);

        return confidence >= 0.5f;
    }

    /// <summary>
    /// Gets confidence score based on TLD.
    /// </summary>
    private static float GetTLDConfidence(string tld)
    {
        var loweredTld = tld.ToLowerInvariant();

        // Common TLDs get high confidence
        var commonTlds = new HashSet<string>
        {
            "com", "org", "net", "edu", "gov", "mil",
            "co", "io", "me", "us", "uk", "de", "fr", "jp",
            "kr", "cn", "au", "ca", "in", "br", "ru"
        };

        // Korean TLDs (a second-level domain such as co.kr ends in kr, which is what is compared)
        var koreanTlds = new HashSet<string>
        {
            "kr", "한국"
        };

        if (koreanTlds.Contains(loweredTld))
            return 1.0f;

        if (commonTlds.Contains(loweredTld))
            return 0.95f;

        // Valid but less common TLDs
        if (tld.Length >= 2 && tld.Length <= 6 && tld.All(char.IsLetter))
            return 0.8f;

        return 0.6f;
    }
}
