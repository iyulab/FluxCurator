namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Domain;

/// <summary>
/// Detects secrets carried in a URL and reports the secret only, so masking keeps the URL readable:
/// the value of a query, fragment or matrix parameter named like a credential (<c>token</c>, <c>access_token</c>,
/// <c>api_key</c>, <c>key</c>, <c>sig</c>, <c>password</c>, <c>secret</c>, <c>code</c>, …) and the userinfo secret:
/// the password of <c>scheme://user:password@host</c> or <c>scheme://:password@host</c>, and the user of an http(s) URL
/// that has no password (<c>https://token@host</c>, the form a git access token takes). The user name of another scheme
/// (<c>ssh://git@host</c>) is not a secret and is left alone.
/// </summary>
/// <remarks>
/// <c>https://api.example.com/v1/users?token=abcd1234&amp;page=2</c> masks to
/// <c>https://api.example.com/v1/users?token=[CREDENTIAL]&amp;page=2</c>.
/// </remarks>
public sealed partial class UrlCredentialDetector : PIIDetectorBase
{
    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.Credential;

    /// <inheritdoc/>
    public override string Name => "URL Credential Detector";

    /// <inheritdoc/>
    protected override string Pattern => PatternText;

    private const string PatternText =
        @"(?<![A-Za-z0-9+.\-])[A-Za-z][A-Za-z0-9+.\-]*://[^\s""'<>`]+";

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
        foreach (Match url in CompiledPattern.Matches(text))
        {
            var userInfo = UserInfo().Match(url.Value);
            if (userInfo.Success)
            {
                var password = userInfo.Groups["password"];
                var user = userInfo.Groups["user"];
                if (password.Success)
                    matches.Add(PIIMatch.Create(PIIType, password.Value, url.Index + password.Index, 0.95f));
                else if (user.Length > 0 && userInfo.Groups["scheme"].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    matches.Add(PIIMatch.Create(PIIType, user.Value, url.Index + user.Index, 0.9f));
            }

            foreach (Match parameter in CredentialParameter().Matches(url.Value))
            {
                var value = parameter.Groups["value"];
                matches.Add(PIIMatch.Create(PIIType, value.Value, url.Index + value.Index, 0.9f));
            }
        }

        return matches;
    }

    /// <inheritdoc/>
    public override bool ContainsPII(string text) => Detect(text).Count > 0;

    [GeneratedRegex(@"^(?<scheme>[A-Za-z][A-Za-z0-9+.\-]*)://(?<user>[^/?#@:]*)(?::(?<password>[^/?#@]+))?@")]
    private static partial Regex UserInfo();

    [GeneratedRegex(
        @"[?&#;](?:access_token|refresh_token|id_token|auth_token|token|api_key|apikey|api-key|key|client_secret|secret|" +
        @"password|passwd|pwd|sig|signature|x-amz-signature|x-amz-credential|x-amz-security-token|code|session|sessionid|auth)" +
        @"=(?<value>[^&#;\s]+)",
        RegexOptions.IgnoreCase)]
    private static partial Regex CredentialParameter();
}
