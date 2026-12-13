namespace FluxCurator.Tests.PII;

using global::FluxCurator.Core.Domain;
using global::FluxCurator.Core.Infrastructure.PII;

/// <summary>
/// Secrets written in log text outside a URL - key/value pairs, HTTP authorization headers, connection strings and
/// PEM private keys - and the userinfo forms of a URL: the value is masked, the key and the host stay readable.
/// All values are fake; only their shape matters.
/// </summary>
public class CredentialDetectorTests
{
    private static PIIMasker LogMasker() => new(new PIIMaskingOptions
    {
        LanguageCodes = ["auto"],
        TypesToMask = PIIType.All,
        Strategy = MaskingStrategy.Token,
        MinConfidence = 0.8f,
    });

    public static TheoryData<string, string> MaskedLines => new()
    {
        { "db connect failed: password=S3cr3t-pass user=app", "db connect failed: password=[CREDENTIAL] user=app" },
        { "login request body {\"username\":\"kim\",\"password\":\"Hunter2-xx\"}", "login request body {\"username\":\"kim\",\"password\":\"[CREDENTIAL]\"}" },
        { "PGPASSWORD=Pg-secret-99 psql -h db01", "PGPASSWORD=[CREDENTIAL] psql -h db01" },
        { "Server=db;Database=app;User Id=sa;Password=Pa55-w0rd-fake;", "Server=db;Database=app;User Id=sa;Password=[CREDENTIAL];" },
        { "Authorization: Bearer fake.jwt.payload-not-a-real-token", "Authorization: Bearer [CREDENTIAL]" },
        { "access_key_id=FAKEACCESSKEY0000000", "access_key_id=[CREDENTIAL]" },
        { "secret_access_key=fakeSecretAccessKey/0000+0000", "secret_access_key=[CREDENTIAL]" },
        { "api_key: not-a-real-api-key-0000", "api_key: [CREDENTIAL]" },
        { "X-Api-Key: 0000fakeapikey0000", "X-Api-Key: [CREDENTIAL]" },
        { "client_secret=fake-client-secret-0000", "client_secret=[CREDENTIAL]" },
        { "redis://:r3d1s-fake@cache01:6379/0", "redis://:[CREDENTIAL]@cache01:6379/0" },
        { "git clone https://fake-token-000@git.example.com/org/repo", "git clone https://[CREDENTIAL]@git.example.com/org/repo" },
        { "Proxy-Authorization: Basic ZmFrZTpmYWtl", "Proxy-Authorization: Basic [CREDENTIAL]" },
        { "AWS_SECRET_ACCESS_KEY=fakeSecret0000", "AWS_SECRET_ACCESS_KEY=[CREDENTIAL]" },
        { "Data Source=db;Uid=app;Pwd=fake-pwd-01;", "Data Source=db;Uid=app;Pwd=[CREDENTIAL];" },
        { "token: \"fake-bearer-0000\"", "token: \"[CREDENTIAL]\"" },
        { "password = hunter2-ini", "password = [CREDENTIAL]" },
        { "{\"Authorization\":\"Bearer fake-bearer-0000\"}", "{\"Authorization\":\"Bearer [CREDENTIAL]\"}" },
        { "var neo4j = new Settings { Password = \"fake-literal\" };", "var neo4j = new Settings { Password = \"[CREDENTIAL]\" };" },
    };

    [Theory]
    [MemberData(nameof(MaskedLines))]
    public void ASecretInALogLine_IsMaskedAndItsKeyKept(string line, string expected)
    {
        var result = LogMasker().Mask(line);

        Assert.Equal(expected, result.MaskedText);
        Assert.Contains(result.Matches, m => m.Type == PIIType.Credential);
    }

    [Fact]
    public void APemPrivateKeyBlock_IsMaskedWhole()
    {
        var line = "key loaded:\n-----BEGIN RSA PRIVATE KEY-----\nMIIBOgIBAAJBAKj34GkxFhD90vcNLYLInFEX6Ppy1tPf9Cnzj4p4WGeKLs1Pt8Qu\nKUpRKfFLfRYC9AIKjbJTWit+CqvjWYzvQwECAwEAAQ==\n-----END RSA PRIVATE KEY-----\ndone";

        var result = LogMasker().Mask(line);

        Assert.Equal("key loaded:\n[CREDENTIAL]\ndone", result.MaskedText);
    }

    [Fact]
    public void APemBlockCutOffBeforeItsEndLine_IsMaskedThroughItsBase64Lines()
    {
        var chunk = "config:\n-----BEGIN PRIVATE KEY-----\nMIIBOgIBAAJBAKj34GkxFhD90vcNLYLInFEX6Ppy1tPf9Cnzj4p4WGeKLs1Pt8Qu\nnext: kept";

        var result = LogMasker().Mask(chunk);

        Assert.Equal("config:\n[CREDENTIAL]\nnext: kept", result.MaskedText);
    }

    [Fact]
    public void AMentionOfThePemMarker_DoesNotEraseTheTextAfterIt()
    {
        var text = "error: expected -----BEGIN PRIVATE KEY----- at the start of the file\nThe rest of this guide explains how to export the key.";

        var result = LogMasker().Mask(text);

        Assert.EndsWith("\nThe rest of this guide explains how to export the key.", result.MaskedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ACredentialParameterOfAUrl_IsReportedOnce()
    {
        var result = LogMasker().Mask("GET https://api.example.com/v1/users?token=fake-token-0000&page=2");

        Assert.Equal("GET https://api.example.com/v1/users?token=[CREDENTIAL]&page=2", result.MaskedText);
        Assert.Single(result.Matches, m => m.Type == PIIType.Credential);
    }

    [Theory]
    [InlineData("password policy updated: minimum length 12")]
    [InlineData("cache key=user:123 evicted")]
    [InlineData("token refresh scheduled in 300 seconds")]
    [InlineData("job api_key_rotation finished")]
    [InlineData("ssh://git@github.example/org/repo.git")]
    [InlineData("password=")]
    [InlineData("password=[CREDENTIAL] already masked")]
    [InlineData("password=*** redacted upstream")]
    [InlineData("Authorization: Bearer")]
    [InlineData("the token is valid for 300 seconds")]
    [InlineData("var pass = result.Info.Passes.Single();")]
    [InlineData("the security pass: a document it removed")]
    [InlineData("a concurrency token: a write whose row changed")]
    [InlineData("options.OpenAI.ApiKey = apiKey;")]
    [InlineData("_options.GraphStore.Neo4jPassword = password;")]
    [InlineData("bypass=1 retry=3")]
    public void AnOrdinaryLine_IsLeftAlone(string line)
    {
        var result = LogMasker().Mask(line);

        Assert.Equal(line, result.MaskedText);
    }

    [Fact]
    public void Credentials_AreOptIn_LikeTheOtherTypesOutsideCommon()
    {
        Assert.False(PIIType.Common.HasFlag(PIIType.Credential));
        Assert.True(PIIType.All.HasFlag(PIIType.Credential));
        Assert.Equal("password=S3cr3t-pass", new PIIMasker().Mask("password=S3cr3t-pass").MaskedText);
    }

    [Fact]
    public void AUserOnlyUserInfo_IsNotAnEmailAddress()
    {
        var matches = new EmailDetector().Detect("https://fake-token-000@git.example.com/org/repo");

        Assert.Empty(matches);
    }
}
