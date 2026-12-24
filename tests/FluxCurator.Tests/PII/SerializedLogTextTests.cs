namespace FluxCurator.Tests.PII;

using System.Text.Json;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.PII;
using Xunit;

/// <summary>
/// Structured logs are masked as serialized JSON: a line break is the two characters <c>\n</c>, a quote is <c>\"</c>, and
/// numbers and paths sit beside the values to mask.
/// </summary>
public class SerializedLogTextTests
{
    private static readonly PIIMasker Masker = new(new PIIMaskingOptions
    {
        LanguageCodes = ["auto"],
        TypesToMask = PIIType.All,
        Strategy = MaskingStrategy.Token,
        MinConfidence = 0.8f,
    });

    private static string Mask(string text) => Masker.Mask(text).MaskedText;

    [Theory]
    [InlineData("line one\n203.0.113.45\nline two", "line one\n[IP]\nline two")]
    [InlineData("Accepted for user\t203.0.113.45 port 22", "Accepted for user\t[IP] port 22")]
    [InlineData("a\r\n203.0.113.45", "a\r\n[IP]")]
    [InlineData("a\n2001:db8::1 b", "a\n[IP] b")]
    [InlineData("a\n010-1234-5678", "a\n[PHONE]")]
    [InlineData("a\nuser@example.com", "a\n[EMAIL]")]
    [InlineData("a\n900101-1234568", "a\n[NATIONAL_ID]")]
    [InlineData("a\n4111 1111 1111 1111", "a\n[CARD]")]
    [InlineData("a\npwd=hunter2", "a\npwd=[CREDENTIAL]")]
    [InlineData("a\ntoken=abcdef123", "a\ntoken=[CREDENTIAL]")]
    [InlineData("<203.0.113.45>", "<[IP]>")]
    [InlineData("{\"password\":\"hunter2\",\"u\":1}", "{\"password\":\"[CREDENTIAL]\",\"u\":1}")]
    [InlineData("run \"mysql password=hunter2\" now", "run \"mysql password=[CREDENTIAL]\" now")]
    [InlineData("{\"Authorization\":\"Bearer abc.def\"}", "{\"Authorization\":\"Bearer [CREDENTIAL]\"}")]
    public void Mask_AValueInsideAJsonString_MasksItAndKeepsTheJsonReadable(string logged, string expected)
    {
        // The default encoder writes < and " as \u003C and \u0022; the relaxed one writes \".
        foreach (var options in new[]
        {
            new JsonSerializerOptions(),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping },
        })
        {
            var masked = Mask(JsonSerializer.Serialize(new { full_log = logged }, options));

            Assert.Equal(expected, JsonElement.Parse(masked).GetProperty("full_log").GetString());
        }
    }

    [Theory]
    [InlineData("{\"timestamp\": 1642990909.850305080}")]
    [InlineData("1642990909.850305080 10 accepted")]
    [InlineData("x 7.850305080 y")]
    [InlineData("x 0.01012345678 y")]
    public void Mask_TheFractionOfANumber_IsNotAnIdentifier(string text) => Assert.Equal(text, Mask(text));

    [Theory]
    [InlineData("1.010-1234-5678", "1.[PHONE]")]
    [InlineData("1.010 1234 5678", "1.[PHONE]")]
    [InlineData("1.900101-1234568", "1.[NATIONAL_ID]")]
    public void Mask_AWrittenValueRightAfterAListNumber_IsStillMasked(string text, string expected) =>
        Assert.Equal(expected, Mask(text));

    [Theory]
    [InlineData("{\"pwd\":\"/var/www/html/uploads\"}")]
    [InlineData("{\"pwd\":\"/root\"}")]
    [InlineData("{\"pwd\":\"C:\\\\Users\\\\Public\"}")]
    [InlineData("PWD=/home/deploy ; USER=root")]
    [InlineData("pwd=D:\\work next")]
    public void Mask_AWorkingDirectory_IsNotACredential(string text) => Assert.Equal(text, Mask(text));

    [Theory]
    [InlineData("{\"pwd\":\"hunter2\"}", "{\"pwd\":\"[CREDENTIAL]\"}")]
    [InlineData("pwd=/aB3xK9q", "pwd=[CREDENTIAL]")]
    [InlineData("{\"password\":\"/var/www/html\"}", "{\"password\":\"[CREDENTIAL]\"}")]
    public void Mask_APasswordThatIsNotAPath_IsStillMasked(string text, string expected) => Assert.Equal(expected, Mask(text));

    [Fact]
    public void Mask_ALongRunOfBackslashes_StaysFast()
    {
        var text = "password=" + new string('\\', 200_000);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Mask(text);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"took {watch.Elapsed}");
    }
}
