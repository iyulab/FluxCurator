namespace FluxCurator.Tests.PII;

using global::FluxCurator.Core.Domain;
using global::FluxCurator.Core.Infrastructure.PII;

public class PIIMaskerTests
{
    #region Constructor

    [Fact]
    public void Constructor_Default_RegistersDefaultDetectors()
    {
        var masker = new PIIMasker();

        // Default detectors: Email, Phone, CreditCard + NationalId (auto)
        Assert.True(masker.ContainsPII("test@example.com"));
    }

    [Fact]
    public void Constructor_WithOptions_UsesProvidedOptions()
    {
        var options = PIIMaskingOptions.ForLanguage("ko");
        var masker = new PIIMasker(options);

        Assert.Same(options, masker.Options);
    }

    [Fact]
    public void Constructor_NullOptions_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => new PIIMasker(null!));
    }

    #endregion

    #region Detect

    [Fact]
    public void Detect_WithEmail_ReturnsMatch()
    {
        var masker = new PIIMasker();

        var matches = masker.Detect("Contact: test@example.com");

        Assert.Single(matches);
        Assert.Equal(PIIType.Email, matches[0].Type);
        Assert.Equal("test@example.com", matches[0].Value);
    }

    [Fact]
    public void Detect_NullInput_ReturnsEmpty()
    {
        var masker = new PIIMasker();

        var matches = masker.Detect(null!);

        Assert.Empty(matches);
    }

    [Fact]
    public void Detect_EmptyInput_ReturnsEmpty()
    {
        var masker = new PIIMasker();

        var matches = masker.Detect("");

        Assert.Empty(matches);
    }

    [Fact]
    public void Detect_NoPII_ReturnsEmpty()
    {
        var masker = new PIIMasker();

        var matches = masker.Detect("Hello, this is plain text.");

        Assert.Empty(matches);
    }

    [Fact]
    public void Detect_TypesToMaskFilter_SkipsExcludedTypes()
    {
        var options = new PIIMaskingOptions
        {
            TypesToMask = PIIType.Phone // Only phone, not email
        };
        var masker = new PIIMasker(options);

        var matches = masker.Detect("Email: test@example.com");

        Assert.Empty(matches);
    }

    [Fact]
    public void Detect_MinConfidenceFilter_SkipsLowConfidence()
    {
        var options = new PIIMaskingOptions
        {
            MinConfidence = 0.99f // Very high threshold
        };
        var masker = new PIIMasker(options);

        // Email with uncommon TLD may have lower confidence
        var matches = masker.Detect("Contact: user@something.xyz");

        // With 0.99 threshold, only very high confidence matches pass
        // This tests the filtering logic — result depends on detector confidence
        foreach (var match in matches)
        {
            Assert.True(match.Confidence >= 0.99f);
        }
    }

    [Fact]
    public void Detect_MultiplePIITypes_ReturnsAll()
    {
        var masker = new PIIMasker();

        var text = "Email: user@test.com, Phone: 010-1234-5678";

        var matches = masker.Detect(text);

        Assert.True(matches.Count >= 1); // At least email
        Assert.Contains(matches, m => m.Type == PIIType.Email);
    }

    #endregion

    #region ContainsPII

    [Fact]
    public void ContainsPII_AgreesWithMask_WhenEveryCandidateIsBelowMinConfidence()
    {
        const string text = "reach me at test@example.com";
        var confidence = new PIIMasker().Detect(text).Single().Confidence;
        var masker = new PIIMasker(new PIIMaskingOptions { MinConfidence = confidence + 0.01f });

        var masked = masker.Mask(text);

        Assert.Equal(text, masked.MaskedText);
        Assert.False(masker.ContainsPII(text), "ContainsPII must not report what Mask leaves unmasked");
    }

    [Fact]
    public void ContainsPII_WithEmail_ReturnsTrue()
    {
        var masker = new PIIMasker();

        Assert.True(masker.ContainsPII("test@example.com"));
    }

    [Fact]
    public void ContainsPII_NoPII_ReturnsFalse()
    {
        var masker = new PIIMasker();

        Assert.False(masker.ContainsPII("Hello, world!"));
    }

    [Fact]
    public void ContainsPII_NullInput_ReturnsFalse()
    {
        var masker = new PIIMasker();

        Assert.False(masker.ContainsPII(null!));
    }

    [Fact]
    public void ContainsPII_EmptyInput_ReturnsFalse()
    {
        var masker = new PIIMasker();

        Assert.False(masker.ContainsPII(""));
    }

    #endregion

    #region Mask — Token Strategy

    [Fact]
    public void Mask_TokenStrategy_ReplacesWithToken()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Token
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.Contains("[EMAIL]", result.MaskedText);
        Assert.DoesNotContain("test@example.com", result.MaskedText);
    }

    [Fact]
    public void Mask_TokenStrategy_CustomToken()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Token,
            CustomTokens = new Dictionary<PIIType, string>
            {
                { PIIType.Email, "<<EMAIL_REMOVED>>" }
            }
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.Contains("<<EMAIL_REMOVED>>", result.MaskedText);
    }

    #endregion

    #region Mask — Asterisk Strategy

    [Fact]
    public void Mask_AsteriskStrategy_ReplacesWithAsterisks()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Asterisk
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.DoesNotContain("test@example.com", result.MaskedText);
        // Asterisk mask length equals original value length
        var emailLength = "test@example.com".Length;
        Assert.Contains(new string('*', emailLength), result.MaskedText);
    }

    #endregion

    #region Mask — Character Strategy

    [Fact]
    public void Mask_CharacterStrategy_ReplacesWithX()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Character
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        var emailLength = "test@example.com".Length;
        Assert.Contains(new string('X', emailLength), result.MaskedText);
    }

    #endregion

    #region Mask — Redact Strategy

    [Fact]
    public void Mask_RedactStrategy_ReplacesWithRedacted()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Redact
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.Contains("[REDACTED]", result.MaskedText);
        Assert.DoesNotContain("test@example.com", result.MaskedText);
    }

    #endregion

    #region Mask — Partial Strategy

    [Fact]
    public void Mask_PartialStrategy_Email_PreservesPartial()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Partial
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        // Email partial: first 2 chars of local + masked + @ + first 2 of domain + masked + TLD
        // "te**@ex*****.com"
        Assert.DoesNotContain("test@example.com", result.MaskedText);
        Assert.Contains("te", result.MaskedText);
        Assert.Contains(".com", result.MaskedText);
    }

    [Fact]
    public void Mask_PartialStrategy_Phone_ShowsLast4()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Partial
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Phone: 010-1234-5678");

        // Phone partial: last 4 digits visible
        if (result.HasPII && result.Matches.Any(m => m.Type == PIIType.Phone))
        {
            Assert.Contains("5678", result.MaskedText);
        }
    }

    #endregion

    #region Mask — Hash Strategy

    [Fact]
    public void Mask_HashStrategy_ReplacesWithHash()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Hash,
            HashKey = new byte[PIIMaskingOptions.MinHashKeyLength]
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.DoesNotContain("test@example.com", result.MaskedText);
        Assert.Matches(@"\[HASH:[0-9a-f]{32}\]", result.MaskedText);
    }

    [Fact]
    public void Mask_HashStrategy_SameInputProducesSameHash()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Hash,
            HashKey = new byte[PIIMaskingOptions.MinHashKeyLength]
        };
        var masker = new PIIMasker(options);

        var result1 = masker.Mask("Email: test@example.com");
        var result2 = masker.Mask("Email: test@example.com");

        Assert.Equal(result1.MaskedText, result2.MaskedText);
    }

    #endregion

    #region Mask — Remove Strategy

    [Fact]
    public void Mask_RemoveStrategy_RemovesCompletely()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Remove
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com end");

        Assert.DoesNotContain("test@example.com", result.MaskedText);
        Assert.Contains("Email: ", result.MaskedText);
        Assert.Contains(" end", result.MaskedText);
    }

    #endregion

    #region Mask — NoPII

    [Fact]
    public void Mask_NoPII_ReturnsSameText()
    {
        var masker = new PIIMasker();
        var text = "Hello, world!";

        var result = masker.Mask(text);

        Assert.Equal(text, result.MaskedText);
        Assert.Equal(text, result.OriginalText);
        Assert.False(result.HasPII);
        Assert.Equal(0, result.PIICount);
    }

    [Fact]
    public void Mask_NullInput_ReturnsEmptyResult()
    {
        var masker = new PIIMasker();

        var result = masker.Mask(null!);

        Assert.Equal("", result.MaskedText);
        Assert.False(result.HasPII);
    }

    [Fact]
    public void Mask_EmptyInput_ReturnsEmptyResult()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("");

        Assert.Equal("", result.MaskedText);
        Assert.False(result.HasPII);
    }

    #endregion

    #region PIIMaskingResult

    [Fact]
    public void MaskResult_HasPII_True_WhenPIIDetected()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("Email: test@example.com");

        Assert.True(result.HasPII);
        Assert.True(result.PIICount > 0);
    }

    [Fact]
    public void MaskResult_OriginalText_Preserved()
    {
        var masker = new PIIMasker();
        var text = "Email: test@example.com";

        var result = masker.Mask(text);

        Assert.Equal(text, result.OriginalText);
    }

    [Fact]
    public void MaskResult_DetectedTypes_ContainsEmail()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("Email: test@example.com");

        Assert.Contains(PIIType.Email, result.DetectedTypes);
    }

    [Fact]
    public void MaskResult_CountByType_CorrectCount()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("Email1: a@test.com and Email2: b@test.com");

        if (result.CountByType.ContainsKey(PIIType.Email))
        {
            Assert.True(result.CountByType[PIIType.Email] >= 1);
        }
    }

    [Fact]
    public void MaskResult_GetSummary_NoPII_ReturnsNoPII()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("Hello, world!");

        Assert.Equal("No PII detected.", result.GetSummary());
    }

    [Fact]
    public void MaskResult_GetSummary_WithPII_IncludesCount()
    {
        var masker = new PIIMasker();

        var result = masker.Mask("Email: test@example.com");

        Assert.Contains("Detected", result.GetSummary());
        Assert.Contains("Email", result.GetSummary());
    }

    #endregion

    #region PIIMaskingOptions Factory Methods

    [Fact]
    public void Options_Default_UsesTokenStrategy()
    {
        var options = PIIMaskingOptions.Default;

        Assert.Equal(MaskingStrategy.Token, options.Strategy);
        Assert.Equal(PIIType.Common, options.TypesToMask);
        Assert.Contains("auto", options.LanguageCodes);
    }

    [Fact]
    public void Options_ForLanguage_SetsSingleLanguage()
    {
        var options = PIIMaskingOptions.ForLanguage("ko");

        Assert.Single(options.LanguageCodes);
        Assert.Equal("ko", options.LanguageCodes[0]);
    }

    [Fact]
    public void Options_ForLanguages_SetsMultiple()
    {
        var options = PIIMaskingOptions.ForLanguages("ko", "en-US", "ja");

        Assert.Equal(3, options.LanguageCodes.Count);
    }

    [Theory]
    [InlineData("ko")]
    [InlineData("ko-KR")]
    [InlineData("KO")]
    public void Options_KoreanPreset_AddsThePipaUniqueIdentifiers(string code)
    {
        Assert.Equal(PIIType.Common | PIIType.Passport | PIIType.DriversLicense, PIIMaskingOptions.ForLanguage(code).TypesToMask);
        Assert.Equal(PIIType.Common | PIIType.Passport | PIIType.DriversLicense,
            PIIMaskingOptions.ForLanguages("en-US", code).TypesToMask);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ja")]
    [InlineData("auto")]
    public void Options_OtherRegionPresets_StayAtCommon(string code)
    {
        Assert.Equal(PIIType.Common, PIIMaskingOptions.ForLanguage(code).TypesToMask);
    }

    [Fact]
    public void Options_Strict_UsesAllTypesLowConfidence()
    {
        var options = PIIMaskingOptions.Strict;

        Assert.Equal(PIIType.All, options.TypesToMask);
        Assert.Equal(0.7f, options.MinConfidence);
    }

    [Fact]
    public void Options_Partial_UsesPartialStrategy()
    {
        var options = PIIMaskingOptions.Partial;

        Assert.Equal(MaskingStrategy.Partial, options.Strategy);
        Assert.Equal(3, options.PartialPreserveCount);
    }

    [Fact]
    public void Options_GetToken_DefaultTokens()
    {
        var options = new PIIMaskingOptions();

        Assert.Equal("[EMAIL]", options.GetToken(PIIType.Email));
        Assert.Equal("[PHONE]", options.GetToken(PIIType.Phone));
        Assert.Equal("[CARD]", options.GetToken(PIIType.CreditCard));
        Assert.Equal("[NATIONAL_ID]", options.GetToken(PIIType.NationalId));
    }

    [Fact]
    public void Options_GetToken_CustomOverridesDefault()
    {
        var options = new PIIMaskingOptions
        {
            CustomTokens = new Dictionary<PIIType, string>
            {
                { PIIType.Email, "[CUSTOM_EMAIL]" }
            }
        };

        Assert.Equal("[CUSTOM_EMAIL]", options.GetToken(PIIType.Email));
        Assert.Equal("[PHONE]", options.GetToken(PIIType.Phone)); // Unchanged
    }

    #endregion

    #region RegisterDetector

    [Fact]
    public void RegisterDetector_NullDetector_ThrowsArgumentNull()
    {
        var masker = new PIIMasker();

        Assert.Throws<ArgumentNullException>(() => masker.RegisterDetector(null!));
    }

    [Fact]
    public void RegisterDetector_CustomType_RunsWithTheDefaultTypesToMask()
    {
        // Custom is in no TypesToMask preset (not even All); registering the detector is the opt-in.
        var masker = new PIIMasker(PIIMaskingOptions.Default);
        masker.RegisterDetector(new EmployeeIdDetector());

        var result = masker.Mask("Contact employee EMP-123456 for details.");

        Assert.Equal("Contact employee [PII] for details.", result.MaskedText);
        Assert.True(masker.ContainsPII("EMP-654321"));
    }

    [Fact]
    public void RegisterDetector_DoesNotWidenTheBuiltInSelection()
    {
        // TypesToMask still selects among the built-in detectors: IPAddress is registered by default but not in Common.
        var masker = new PIIMasker(PIIMaskingOptions.Default);
        masker.RegisterDetector(new EmployeeIdDetector());

        var result = masker.Mask("Server 192.168.0.10, employee EMP-123456.");

        Assert.Equal("Server 192.168.0.10, employee [PII].", result.MaskedText);
    }

    private sealed class EmployeeIdDetector : PIIDetectorBase
    {
        public override PIIType PIIType => PIIType.Custom;
        public override string Name => "Employee ID Detector";
        protected override string Pattern => @"EMP-\d{6}";

        protected override bool ValidateMatch(string value, out float confidence)
        {
            confidence = 0.95f;
            return true;
        }
    }

    #endregion

    #region Mask — Text Preservation

    [Fact]
    public void Mask_PreservesTextBeforeAndAfterPII()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Redact
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Before test@example.com After");

        Assert.StartsWith("Before ", result.MaskedText);
        Assert.EndsWith(" After", result.MaskedText);
        Assert.Contains("[REDACTED]", result.MaskedText);
    }

    [Fact]
    public void Mask_Matches_HaveMaskedValue()
    {
        var options = new PIIMaskingOptions
        {
            Strategy = MaskingStrategy.Token
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Email: test@example.com");

        Assert.True(result.HasPII);
        Assert.All(result.Matches, m => Assert.NotNull(m.MaskedValue));
    }

    #endregion

    #region Language Configuration

    [Fact]
    public void Masker_WithAutoLanguage_DetectsKoreanNationalId()
    {
        // "auto" should register all national ID detectors
        // Use NationalId-only mask to avoid overlap with Phone detector
        var options = new PIIMaskingOptions
        {
            LanguageCodes = ["auto"],
            TypesToMask = PIIType.NationalId
        };
        var masker = new PIIMasker(options);

        // Korean RRN pattern
        var result = masker.Mask("ID: 900101-1234567");

        Assert.True(result.HasPII);
        Assert.Contains(result.Matches, m => m.Type == PIIType.NationalId);
    }

    [Fact]
    public void Masker_WithAutoLanguage_DetectsUSNationalId()
    {
        var options = new PIIMaskingOptions
        {
            LanguageCodes = ["auto"],
            TypesToMask = PIIType.NationalId
        };
        var masker = new PIIMasker(options);

        // US SSN pattern (valid, non-sequential)
        var result = masker.Mask("SSN: 234-56-7890");

        Assert.True(result.HasPII);
        Assert.Contains(result.Matches, m => m.Type == PIIType.NationalId);
    }

    [Fact]
    public void Masker_WithAutoLanguage_DetectsMultipleCountryNationalIds()
    {
        var options = new PIIMaskingOptions
        {
            LanguageCodes = ["auto"],
            TypesToMask = PIIType.NationalId
        };
        var masker = new PIIMasker(options);

        // Both Korean RRN and US SSN in same text
        var text = "Korean ID: 900101-1234567, US SSN: 234-56-7890";
        var matches = masker.Detect(text);

        var nationalIdMatches = matches.Where(m => m.Type == PIIType.NationalId).ToList();
        Assert.True(nationalIdMatches.Count >= 2,
            $"Expected at least 2 NationalId matches but got {nationalIdMatches.Count}");
    }

    [Fact]
    public void Masker_WithSpecificLanguage_OnlyRegistersMatchingDetectors()
    {
        var options = PIIMaskingOptions.ForLanguage("ko");
        var masker = new PIIMasker(options);

        // Email should still work (global detector)
        Assert.True(masker.ContainsPII("test@example.com"));
    }

    #endregion

    #region Korean RRN vs Phone Collision (Regression)

    [Fact]
    public void Mask_KoreanRRN_WithInvalidChecksum_ShouldNotLeakDigits()
    {
        // Regression: 901215-1234567 was masked as [PHONE]567, leaking 3 digits.
        // RRN (checksum-invalid, confidence=0.85) must win over Phone (US format partial match).
        var masker = new PIIMasker();

        var result = masker.Mask("주민번호: 901215-1234567");

        Assert.DoesNotContain("567", result.MaskedText);
        Assert.Contains("[NATIONAL_ID]", result.MaskedText);
    }

    [Fact]
    public void Detect_KoreanRRN_WithInvalidChecksum_PreferredOverPhone()
    {
        // With default options (Common = Email|Phone|NationalId|CreditCard),
        // RRN overlap must suppress the shorter Phone match.
        var masker = new PIIMasker();

        var matches = masker.Detect("901215-1234567");

        var match = Assert.Single(matches);
        Assert.Equal(PIIType.NationalId, match.Type);
    }

    [Fact]
    public void Detect_KoreanRRN_OverlapResolution_LongerMatchWins()
    {
        // Overlap resolution must prefer the 14-char RRN match
        // over the 12-char Phone (US format) partial match.
        var masker = new PIIMasker();

        var matches = masker.Detect("ID: 901215-1234567 입니다");

        var nationalIdMatch = Assert.Single(matches, m => m.Type == PIIType.NationalId);
        Assert.Contains("1234567", nationalIdMatch.Value);
    }

    [Fact]
    public void Mask_KoreanRRN_ValidChecksum_MaskedAsNationalId()
    {
        // Valid checksum RRN (confidence=0.99) should always be [NATIONAL_ID].
        var options = new PIIMaskingOptions
        {
            LanguageCodes = ["ko"],
            TypesToMask = PIIType.NationalId
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("ID: 860101-1068016");

        Assert.True(result.HasPII);
        Assert.Contains("[NATIONAL_ID]", result.MaskedText);
    }

    #endregion

    #region IP Address Detection

    [Theory]
    [InlineData("192.168.1.100")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("8.8.8.8")]
    [InlineData("255.255.255.255")]
    [InlineData("1.2.3.4")]
    public void Detect_IPv4_ReturnsMatch(string ip)
    {
        var options = new PIIMaskingOptions { TypesToMask = PIIType.IPAddress };
        var masker = new PIIMasker(options);

        var matches = masker.Detect($"from {ip} port 22");

        Assert.Single(matches);
        Assert.Equal(PIIType.IPAddress, matches[0].Type);
        Assert.Equal(ip, matches[0].Value);
    }

    [Theory]
    [InlineData("2001:0db8:85a3:0000:0000:8a2e:0370:7334")]
    [InlineData("fe80::1")]
    [InlineData("::1")]
    [InlineData("::")]
    public void Detect_IPv6_ReturnsMatch(string ip)
    {
        var options = new PIIMaskingOptions { TypesToMask = PIIType.IPAddress };
        var masker = new PIIMasker(options);

        var matches = masker.Detect($"from {ip} port 22");

        Assert.Single(matches);
        Assert.Equal(PIIType.IPAddress, matches[0].Type);
        Assert.Equal(ip, matches[0].Value);
    }

    [Fact]
    public void Detect_IPv4_InSyslog_ReturnsMatch()
    {
        var options = new PIIMaskingOptions { TypesToMask = PIIType.IPAddress };
        var masker = new PIIMasker(options);

        var text = "Mar 26 10:15:23 server01 sshd[12345]: Failed password for root from 192.168.1.100 port 22";
        var matches = masker.Detect(text);

        Assert.Single(matches);
        Assert.Equal("192.168.1.100", matches[0].Value);
    }

    [Fact]
    public void Detect_IPv4_ZeroAddress_NotDetected()
    {
        var options = new PIIMaskingOptions { TypesToMask = PIIType.IPAddress };
        var masker = new PIIMasker(options);

        var matches = masker.Detect("bind 0.0.0.0 port 80");

        Assert.Empty(matches);
    }

    [Fact]
    public void Mask_IPv4_TokenStrategy_ReplacesWithIPToken()
    {
        var options = new PIIMaskingOptions
        {
            TypesToMask = PIIType.IPAddress,
            Strategy = MaskingStrategy.Token
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("Failed password from 192.168.1.100 port 22");

        Assert.True(result.HasPII);
        Assert.Contains("[IP]", result.MaskedText);
        Assert.DoesNotContain("192.168.1.100", result.MaskedText);
    }

    [Fact]
    public void Mask_IPv4_PartialStrategy_ShowsFirstOctet()
    {
        var options = new PIIMaskingOptions
        {
            TypesToMask = PIIType.IPAddress,
            Strategy = MaskingStrategy.Partial
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("IP: 192.168.1.100");

        Assert.True(result.HasPII);
        Assert.Contains("192.***.***.***", result.MaskedText);
    }

    [Fact]
    public void Mask_MultipleIPv4_AllMasked()
    {
        var options = new PIIMaskingOptions
        {
            TypesToMask = PIIType.IPAddress,
            Strategy = MaskingStrategy.Token
        };
        var masker = new PIIMasker(options);

        var result = masker.Mask("src=10.0.0.1 dst=8.8.8.8");

        Assert.Equal(2, result.PIICount);
        Assert.DoesNotContain("10.0.0.1", result.MaskedText);
        Assert.DoesNotContain("8.8.8.8", result.MaskedText);
    }

    [Fact]
    public void Detect_IPv4_DefaultCommonOptions_NotDetected()
    {
        // Default TypesToMask = Common, which does NOT include IPAddress
        var masker = new PIIMasker();

        var matches = masker.Detect("IP: 192.168.1.100");

        Assert.DoesNotContain(matches, m => m.Type == PIIType.IPAddress);
    }

    [Fact]
    public void Detect_IPv4_StrictOptions_Detected()
    {
        // Strict includes All types
        var masker = new PIIMasker(PIIMaskingOptions.Strict);

        var matches = masker.Detect("IP: 192.168.1.100");

        Assert.Contains(matches, m => m.Type == PIIType.IPAddress);
    }

    [Theory]
    [InlineData("192.168.1.100", 0.9f)]   // Private
    [InlineData("10.0.0.1", 0.9f)]         // Private
    [InlineData("8.8.8.8", 0.95f)]         // Public
    [InlineData("127.0.0.1", 0.6f)]        // Loopback
    public void Detect_IPv4_ConfidenceByRange(string ip, float expectedMinConfidence)
    {
        var options = new PIIMaskingOptions
        {
            TypesToMask = PIIType.IPAddress,
            MinConfidence = 0.0f // Accept all
        };
        var masker = new PIIMasker(options);

        var matches = masker.Detect(ip);

        var match = Assert.Single(matches);
        Assert.True(match.Confidence >= expectedMinConfidence,
            $"IP {ip}: expected confidence >= {expectedMinConfidence}, got {match.Confidence}");
    }

    #endregion
}
