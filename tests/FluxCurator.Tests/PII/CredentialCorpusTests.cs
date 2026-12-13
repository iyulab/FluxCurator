namespace FluxCurator.Tests.PII;

using global::FluxCurator.Core.Domain;
using global::FluxCurator.Core.Infrastructure.PII;

/// <summary>
/// The secrets every secret detector in the ecosystem must find - <c>credential-samples.tsv</c>, kept byte for byte in
/// FluxGuard's tests too. A sample the masker misses is a secret the gate would stop but the masker would let through
/// (or the other way round). <c>\n</c> in a sample stands for a line break.
/// </summary>
public class CredentialCorpusTests
{
    private static readonly string[] Kinds = ["KeyValue", "ConnectionString", "Header", "UrlUserInfo", "UrlParameter", "PrivateKey"];

    public static TheoryData<string, string> Samples()
    {
        var data = new TheoryData<string, string>();
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "PII", "credential-samples.tsv")))
        {
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var parts = line.Split('\t', 2);
            data.Add(parts[0], parts[1].Replace("\\n", "\n", StringComparison.Ordinal));
        }

        return data;
    }

    [Fact]
    public void TheCorpus_NamesOnlyKnownKinds_AndHasSamplesOfEach()
    {
        var kinds = Samples().Select(row => row.Data.Item1).Distinct().Order().ToArray();

        Assert.Equal(Kinds.Order().ToArray(), kinds);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void EverySample_IsMaskedAsACredential(string kind, string text)
    {
        _ = kind;
        var masker = new PIIMasker(new PIIMaskingOptions { TypesToMask = PIIType.All });

        var result = masker.Mask(text);

        Assert.Contains(result.Matches, m => m.Type == PIIType.Credential);
        Assert.Contains("[CREDENTIAL]", result.MaskedText, StringComparison.Ordinal);
    }
}
