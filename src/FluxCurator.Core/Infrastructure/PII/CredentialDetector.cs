namespace FluxCurator.Core.Infrastructure.PII;

using System.Text.RegularExpressions;
using FluxCurator.Core.Domain;

/// <summary>
/// Detects secrets written outside a URL and reports the secret only, so masking keeps the line readable:
/// the value after a credential-named key (<c>password=…</c>, <c>"api_key": "…"</c>, <c>PGPASSWORD=…</c>,
/// <c>AWS_SECRET_ACCESS_KEY=…</c>, connection-string <c>Pwd=…;</c>), the credentials of an <c>Authorization</c> or
/// <c>Proxy-Authorization</c> header, and a PEM private-key block as a whole.
/// </summary>
/// <remarks>
/// <para>
/// The key has to name a credential: <c>password</c>, <c>passwd</c>, <c>pwd</c>, <c>secret</c>,
/// <c>client_secret</c>, <c>api_key</c>, <c>apikey</c>, <c>access_key</c>, <c>access_key_id</c>, <c>secret_access_key</c>,
/// <c>secret_key</c>, <c>private_key</c>, <c>token</c>, <c>access_token</c>, <c>refresh_token</c>, <c>auth_token</c>,
/// <c>id_token</c> (any case, <c>_</c>, <c>-</c> or nothing between the words). A prefix is allowed when it is joined
/// with <c>_</c> or <c>-</c> (<c>AWS_SECRET_ACCESS_KEY</c>, <c>X-Api-Key</c>), and directly before <c>password</c>
/// (<c>PGPASSWORD</c>). A bare <c>key</c> or <c>pass</c> is not a credential name, and a word without a following
/// <c>=</c> or <c>:</c> (<c>token refresh</c>, <c>password policy</c>) is not a key.
/// </para>
/// <para>
/// Prose and source code are not log lines: an unquoted value shorter than three characters
/// (<c>the token: a value</c>) and a code assignment - spaces on both sides of <c>=</c>, an unquoted value that is
/// followed by <c>;</c>, <c>,</c> or <c>)</c> or holds a <c>.</c> or <c>(</c> (<c>options.ApiKey = apiKey;</c>, a
/// variable, not a secret) - are not reported. A quoted literal is (<c>Password = "hunter2"</c>), and so is an INI or
/// config line (<c>password = hunter2</c>).
/// </para>
/// <para>
/// A PEM block is masked from its <c>BEGIN … PRIVATE KEY</c> line to its <c>END</c> line; when the text holds no
/// <c>END</c> line, the <c>BEGIN</c> line and the base64 lines that follow it (a block cut off mid-way), and nothing after
/// them - a sentence that only names the marker does not lose the rest of the text. Its base64 body lines carry no marker of their own, so text masked one line at a time
/// leaves them as they are: mask a multi-line record in one call.
/// </para>
/// <para>
/// A value that is empty or already a placeholder (<c>***</c>, <c>[CREDENTIAL]</c>, <c>&lt;redacted&gt;</c>,
/// <c>redacted</c>, <c>null</c>, <c>none</c>, <c>true</c>, <c>false</c>) is not reported, so masking a masked line
/// changes nothing.
/// </para>
/// </remarks>
public sealed partial class CredentialDetector : PIIDetectorBase
{
    /// <inheritdoc/>
    public override PIIType PIIType => PIIType.Credential;

    /// <inheritdoc/>
    public override string Name => "Credential Detector";

    /// <inheritdoc/>
    protected override string Pattern => KeyValueText;

    private const string Names =
        @"pass(?:word|wd)|pwd|secret|client[_-]?secret|api[_-]?key|apikey|access[_-]?key(?:[_-]?id)?|" +
        @"secret[_-]?access[_-]?key|secret[_-]?key|private[_-]?key|(?:access|refresh|auth|id)[_-]?token|token";

    // A quote inside a JSON string: \" or \u0022, with more backslashes when the JSON is nested deeper.
    private const string EscapedQuote = @"\\{1,8}(?:""|u0022)";
    private const string Quote = @"(?:" + EscapedQuote + @"|[""'])";

    private const string KeyValueText =
        @"(?:(?<![A-Za-z0-9_\-])" + NotInsideJsonEscape + "|" + AfterJsonEscape + ")" +
        @"(?<key>(?:[A-Za-z0-9]+[_-])*(?:" + Names + @")|[A-Za-z0-9]+password)" +
        @"(?![A-Za-z0-9_\-])" + Quote + @"?(?<before>[ \t]*)(?<sep>[:=])(?<after>[ \t]*)" +
        // An escaped quote first: in "{\"password\":\"x\"}" inside a JSON string the value ends before the backslash.
        @"(?:" + EscapedQuote + @"(?<value>(?:(?!" + EscapedQuote + @")[^\r\n])*)" + EscapedQuote +
        @"|""(?<value>[^""\r\n]*)""|'(?<value>[^'\r\n]*)'" +
        @"|(?<value>\[[A-Za-z_]+\]|(?:(?!" + EscapedQuote + @")[^\s;,&""'}\[\]])+))";

    [GeneratedRegex(KeyValueText, RegexOptions.IgnoreCase)]
    private static partial Regex GeneratedPattern();

    /// <inheritdoc/>
    protected override Regex CreateRegex() => GeneratedPattern();

    /// <inheritdoc/>
    protected override RegexOptions RegexOptions => RegexOptions.Compiled | RegexOptions.IgnoreCase;

    /// <inheritdoc/>
    public override IReadOnlyList<PIIMatch> Detect(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var matches = new List<PIIMatch>();

        foreach (Match block in PemPrivateKey().Matches(text))
            matches.Add(PIIMatch.Create(PIIType, block.Value, block.Index, 0.99f));

        foreach (Match header in AuthorizationHeader().Matches(text))
            Add(matches, header.Groups["value"], 0.95f);

        foreach (Match pair in CompiledPattern.Matches(text))
        {
            var value = pair.Groups["value"];
            if (IsWorkingDirectory(pair.Groups["key"].ValueSpan, value.ValueSpan))
                continue;
            var quoted = value.Index > 0 && (text[value.Index - 1] is '"' or '\'' || EndsWithEscapedQuote(text.AsSpan(0, value.Index)));
            if (!quoted && value.Length < 3)
                continue;
            if (!quoted && IsCodeAssignment(text, pair, value))
                continue;
            Add(matches, value, 0.9f);
        }

        // A key=value inside a PEM block or a header is already covered by the larger match.
        return matches
            .Where(m => !matches.Any(o => !ReferenceEquals(o, m) && o.StartIndex <= m.StartIndex && o.EndIndex >= m.EndIndex
                                          && o.Value.Length > m.Value.Length))
            .GroupBy(m => (m.StartIndex, m.EndIndex))
            .Select(g => g.First())
            .OrderBy(m => m.StartIndex)
            .ToList();
    }

    /// <inheritdoc/>
    public override bool ContainsPII(string text) => Detect(text).Count > 0;

    // Shells and audit logs name the working directory pwd. A single segment is taken for one only when it is plain lower
    // case (/root, /tmp), since a password can begin with a slash too.
    private static bool IsWorkingDirectory(ReadOnlySpan<char> key, ReadOnlySpan<char> value) =>
        key.Equals("pwd", StringComparison.OrdinalIgnoreCase) && AbsolutePath().IsMatch(value);

    [GeneratedRegex(@"^(?:/|/[a-z]+/?|(?:/[\w.@+~ \-]+){2,}/?|[A-Za-z]:[\\/].*)$")]
    private static partial Regex AbsolutePath();

    private static bool EndsWithEscapedQuote(ReadOnlySpan<char> text) => text.EndsWith("\\u0022", StringComparison.OrdinalIgnoreCase);

    private static bool IsCodeAssignment(string text, Match pair, Group value)
    {
        if (pair.Groups["sep"].Value != "=" || pair.Groups["before"].Length == 0 || pair.Groups["after"].Length == 0)
            return false;
        var end = value.Index + value.Length;
        var next = end < text.Length ? text[end] : '\n';
        return next is ';' or ',' or ')' || value.Value.Contains('.') || value.Value.Contains('(');
    }

    private void Add(List<PIIMatch> matches, Group value, float confidence)
    {
        if (!value.Success || IsPlaceholder(value.Value))
            return;
        matches.Add(PIIMatch.Create(PIIType, value.Value, value.Index, confidence));
    }

    private static bool IsPlaceholder(string value) =>
        value.Length == 0 || Placeholder().IsMatch(value);

    [GeneratedRegex(@"^(?:\*+|\[[A-Z_]+\]|<[^>]*>|redacted|null|none|true|false)$", RegexOptions.IgnoreCase)]
    private static partial Regex Placeholder();

    [GeneratedRegex(
        @"(?:(?<![A-Za-z0-9\-])" + NotInsideJsonEscape + "|" + AfterJsonEscape + @")(?:proxy-)?authorization" + Quote + @"?[ \t]*:[ \t]*" + Quote +
        @"?(?:bearer|basic|token|digest)[ \t]+(?<value>(?:(?!" + EscapedQuote + @")[^\s""',;])+)",
        RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationHeader();

    [GeneratedRegex(@"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----(?:[\s\S]*?-----END (?:[A-Z0-9]+ )*PRIVATE KEY-----|(?:\r?\n[A-Za-z0-9+/=]{16,})*)")]
    private static partial Regex PemPrivateKey();
}
