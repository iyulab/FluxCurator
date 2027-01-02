namespace FluxCurator.Tests.PII;

using System.Globalization;
using System.Text;
using FluxCurator.Core.Domain;
using FluxCurator.Core.Infrastructure.PII;

/// <summary>
/// What a national ID needs beyond its length: a check digit that holds, the written form, or a word that names it.
/// </summary>
public class NationalIdEvidenceTests
{
    private const string RandomKey = "0123456789abcdef0123456789abcdef";

    private static string Mask(string text, PIIMaskingOptions? options = null) =>
        new PIIMasker(options ?? PIIMaskingOptions.Default).Mask(text).MaskedText;

    // The share of random bare numbers the default options mask. The ceiling is what the check digits of the enabled
    // countries let through by chance; before, every 11- and 12-digit number was masked.
    [Theory]
    [InlineData(9, 0.25)]
    [InlineData(11, 0.06)]
    [InlineData(12, 0.25)]
    [InlineData(15, 0.12)]
    public void BareNumbers_AreMaskedOnlyWhenACheckDigitHolds(int digits, double ceiling)
    {
        const int count = 4000;
        var random = new Random(2020);
        var masker = new PIIMasker();
        var masked = 0;
        for (var i = 0; i < count; i++)
        {
            var number = new StringBuilder().Append(random.Next(2, 10));
            while (number.Length < digits)
                number.Append(random.Next(10));
            if (masker.ContainsPII($"주문번호 {number} 확인"))
                masked++;
        }

        Assert.InRange(masked / (double)count, 0, ceiling);
    }

    [Theory]
    [InlineData("주문 260112345678 접수")] // twelve digits, wrong My Number check digit
    [InlineData("자산 26011234567 등록")]  // eleven digits, wrong CPF and Steuer-ID check digits
    [InlineData("금액 234567890 원")]      // nine digits: an SSN has no check digit
    [InlineData("LOT L202612341")]        // German ID card shape, wrong check digit
    [InlineData("주문 20261227-0002")]    // a date and a serial number
    [InlineData("LOT 20261227A")]         // Spanish DNI shape, wrong check letter
    [InlineData("REF 185017512345678")]   // French INSEE shape, wrong check digits
    public void BusinessNumbers_StayInTheText(string text) => Assert.Equal(text, Mask(text));

    [Theory]
    [InlineData("법인등록번호 131111-2553046")]
    [InlineData("법인번호: 131111-2553046")]
    [InlineData("| 법인등록번호 | 131111-2553046 |")]
    [InlineData("\"corporate_registration_no\": \"131111-2553046\"")]
    [InlineData("바코드 8801236608942")]
    [InlineData("EAN-13 8801236608942")]
    public void ANumberNamedAsAnotherThirteenDigitNumber_StaysInTheText(string text) => Assert.Equal(text, Mask(text));

    [Theory]
    [InlineData("131111-2553046")]
    [InlineData("법인등록번호 없음, 주민등록번호 131111-2553046")]
    [InlineData("법인등록번호 미기재 131111-2553046")]
    [InlineData("바코드 8801236608 대표자 131111-2553046")]
    [InlineData("Korean 131111-2553046")] // "ean" inside a word
    public void AResidentNumber_IsMaskedWhenTheOtherNameIsNotItsOwn(string text) =>
        Assert.Contains("[NATIONAL_ID]", Mask(text), StringComparison.Ordinal);

    // Two columns with one space between them: 4 + 8 digits, as in the process table of a kernel's out-of-memory log.
    [Theory]
    [InlineData(4, 8)]
    [InlineData(8, 4)]
    [InlineData(3, 6)]
    [InlineData(6, 3)]
    [InlineData(5, 4)]
    [InlineData(3, 8)]
    [InlineData(9, 2)]
    [InlineData(4, 12)]
    [InlineData(8, 8)]
    [InlineData(4, 11)]
    public void TwoColumnsOfATable_AreNotOneNumber(int first, int second)
    {
        var random = new Random(1);
        var masker = new PIIMasker();
        for (var i = 0; i < 5000; i++)
        {
            var line = $"[{Digits(random, 4),7}]  1000  {Digits(random, first)} {Digits(random, second)}    x";
            foreach (var match in masker.Detect(line))
                Assert.DoesNotContain(' ', match.Value);
        }
    }

    [Theory]
    [InlineData("2345 6789 0124")]   // Aadhaar
    [InlineData("1234-5678-9018")]   // My Number
    [InlineData("123456789-09")]     // CPF, only the check digits apart
    [InlineData("130 692 544")]      // SIN
    [InlineData("My Number 1234 56789018")]
    [InlineData("aadhaar: 2345 67890124")]
    [InlineData("SSN 234-567890")]
    public void ANumberInItsWrittenFormOrNamed_IsMasked(string value) =>
        Assert.Contains("[NATIONAL_ID]", Mask(value), StringComparison.Ordinal);

    [Theory]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("3782 822463 10005", true)]
    [InlineData("41111111 11111111", false)]
    [InlineData("card 41111111 11111111", true)]
    public void ACardNumber_IsSeparatedAsWrittenOrNamed(string text, bool masked) =>
        Assert.Equal(masked, Mask(text).Contains("[CARD]", StringComparison.Ordinal));

    private static string Digits(Random random, int count)
    {
        var number = new StringBuilder().Append(random.Next(1, 10));
        while (number.Length < count)
            number.Append(random.Next(10));
        return number.ToString();
    }

    [Theory]
    [InlineData("SSN 234567890")]
    [InlineData("ssn=234567890")]
    [InlineData("\"userSsn\":\"234567890\"")]
    [InlineData("social security number: 234567890")]
    [InlineData("マイナンバーは260112345678")]
    [InlineData("CPF 26011234567")]
    [InlineData("Personalausweis L202612341")]
    [InlineData("DNI: 20261227A")]
    [InlineData("NIR 185017512345678")]
    public void ANamedNumber_IsMaskedWhateverItsCheckDigit(string text) => Assert.Contains("[NATIONAL_ID]", Mask(text), StringComparison.Ordinal);

    [Theory]
    [InlineData("234-56-7890")]
    [InlineData("234 56 7890")]
    [InlineData("2601-1234-5678")]
    [InlineData("260.112.345-67")]
    [InlineData("1 85 01 75 123 456 78")]
    public void TheWrittenForm_IsMaskedWithoutAWord(string value) => Assert.Contains("[NATIONAL_ID]", Mask($"값 {value} 끝"), StringComparison.Ordinal);

    [Theory]
    [InlineData("companies 20261227A")]    // "nie" inside a word
    [InlineData("SSN 1건\n금액 234567890")] // the word is on another line
    public void AWordOfAnotherText_IsNoEvidence(string text) => Assert.Equal(text, Mask(text));

    // Numbers issued since October 2020 end in random digits: the old check digit holds for one in ten of them.
    [Theory]
    [InlineData("210315-3123456")]
    [InlineData("2103153123456")]
    [InlineData("주민번호 8501011234567")]
    [InlineData("850101-1234567")] // may be a number that was changed after October 2020
    public void RRN_WithRandomLastDigits_PassesAHighMinConfidence(string text)
    {
        foreach (var last in Enumerable.Range(0, 10))
        {
            var value = string.Concat(text.AsSpan(0, text.Length - 1), last.ToString(CultureInfo.InvariantCulture));
            Assert.Contains("[NATIONAL_ID]", Mask(value, new PIIMaskingOptions { MinConfidence = 0.9f }), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RRN_BareWithAnOldBirthDate_StillUsesTheCheckDigit()
    {
        var detected = Enumerable.Range(0, 10)
            .Count(last => new PIIMasker(new PIIMaskingOptions { MinConfidence = 0.9f }).ContainsPII($"850101123456{last}"));

        Assert.Equal(1, detected);
    }

    [Fact]
    public void Match_NamesTheKindOfNationalId()
    {
        Assert.Equal("SSN", Assert.Single(new PIIMasker().Detect("234-56-7890")).NationalIdType);
        Assert.Null(Assert.Single(new PIIMasker().Detect("a@example.com")).NationalIdType);
    }

    [Theory]
    [InlineData("SSN 234-56-7890", "SSN ***********")]
    [InlineData("DNI 12345678Z", "DNI *********")]
    [InlineData("주민번호 850101-1234567", "주민번호 850101*******")]
    [InlineData("mail ab@cd.kr", "mail a*@c*.kr")]
    [InlineData("mail a@example.com", "mail *@ex*****.com")]
    public void Partial_LeavesOnlyWhatIsSafeToShow(string text, string expected) =>
        Assert.Equal(expected, Mask(text, PIIMaskingOptions.Partial));

    [Fact]
    public void Partial_HidesASecretWhole() =>
        Assert.Equal("password=*********", Mask("password=hunter2xy", new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Partial,
            TypesToMask = PIIType.Credential
        }));

    [Fact]
    public void Partial_UsesTheMaskCharacterForEveryType() =>
        Assert.Equal("#########5678", Mask("010-1234-5678", new PIIMaskingOptions { Strategy = MaskingStrategy.Partial, MaskCharacter = '#' }));

    private static PIIMaskingOptions Hash(string key) => new()
    {
        Strategy = MaskingStrategy.Hash,
        HashKey = Encoding.UTF8.GetBytes(key)
    };

    [Fact]
    public void Hash_WithoutAKey_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new PIIMasker(new PIIMaskingOptions { Strategy = MaskingStrategy.Hash }));
        Assert.Throws<ArgumentException>(() => new PIIMasker(Hash("short")));

        var options = new PIIMaskingOptions();
        var masker = new PIIMasker(options);
        options.Strategy = MaskingStrategy.Hash;
        Assert.Throws<ArgumentException>(() => masker.Mask("010-1234-5678"));
    }

    [Fact]
    public void Hash_DependsOnTheKeyAndTheValue()
    {
        var first = Mask("010-1234-5678", Hash(RandomKey));

        Assert.Matches("^\\[HASH:[0-9a-f]{32}\\]$", first);
        Assert.Equal(first, Mask("010-1234-5678", Hash(RandomKey)));
        Assert.NotEqual(first, Mask("010-1234-5678", Hash("another-key-of-32-bytes-in-length")));
        Assert.NotEqual(first, Mask("010-1234-5679", Hash(RandomKey)));
    }

    [Fact]
    public void HashKey_IsNotSerializedWithAResult()
    {
        var result = new PIIMasker(Hash(RandomKey)).Mask("010-1234-5678");

        Assert.DoesNotContain("HashKey", System.Text.Json.JsonSerializer.Serialize(result), StringComparison.Ordinal);
    }
}
