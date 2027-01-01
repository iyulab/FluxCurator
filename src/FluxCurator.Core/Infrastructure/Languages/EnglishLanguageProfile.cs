namespace FluxCurator.Core.Infrastructure.Languages;

/// <summary>
/// Language profile for English text processing.
/// </summary>
public sealed class EnglishLanguageProfile : LanguageProfileBase
{
    private static readonly HashSet<string> EnglishAbbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        // Titles
        "Mr.", "Mrs.", "Ms.", "Dr.", "Prof.", "Rev.", "Gen.", "Col.", "Lt.", "Sgt.",
        "Jr.", "Sr.", "Ph.D.", "M.D.", "B.A.", "M.A.", "B.S.", "M.S.",
        // Common abbreviations
        "etc.", "e.g.", "i.e.", "vs.", "viz.", "cf.", "et al.",
        "Inc.", "Corp.", "Ltd.", "Co.", "LLC.",
        "Jan.", "Feb.", "Mar.", "Apr.", "Jun.", "Jul.", "Aug.", "Sep.", "Sept.", "Oct.", "Nov.", "Dec.",
        "Mon.", "Tue.", "Wed.", "Thu.", "Fri.", "Sat.", "Sun.",
        "St.", "Ave.", "Blvd.", "Rd.", "Dr.", "Ln.", "Ct.",
        "No.", "Vol.", "pp.", "p.", "ed.", "eds.",
        "approx.", "est.", "min.", "max.", "avg.", "ca.", "c.f.", "a.m.", "p.m.", "Assoc.", "Asst.", "Dept.", "Univ.",
        // References
        "al.", "Fig.", "Figs.", "Eq.", "Eqs.", "Ref.", "Refs.", "Tab.", "Sec.", "Ch.", "Chap.", "Art.", "Nos.", "Suppl.", "resp.",
        // Names and species
        "Drs.", "Messrs.", "Hon.", "Gov.", "Sen.", "Rep.", "Capt.", "Maj.", "Mt.", "Ft.", "sp.", "spp.", "subsp.", "var.", "chr.",
        "U.S.", "U.K.", "E.U.", "U.N.",
    };

    private static readonly HashSet<string> Ending = new(StringComparer.OrdinalIgnoreCase)
    {
        "etc.", "al.", "Inc.", "Corp.", "Ltd.", "Co.", "LLC.", "Jr.", "Sr.", "Ph.D.", "M.D.", "B.A.", "M.A.", "B.S.", "M.S.",
        "a.m.", "p.m.", "min.", "sp.", "spp.", "St.", "Ave.", "Blvd.", "Rd.", "Ln.", "Ct.", "Dept.", "Univ.",
        "Jan.", "Feb.", "Mar.", "Apr.", "Jun.", "Jul.", "Aug.", "Sep.", "Sept.", "Oct.", "Nov.", "Dec.",
        "Mon.", "Tue.", "Wed.", "Thu.", "Fri.", "Sat.", "Sun.", "U.S.", "U.K.", "E.U.", "U.N.",
    };

    private static readonly HashSet<string> Openers = new(StringComparer.Ordinal)
    {
        "The", "This", "These", "That", "Those", "There", "We", "He", "She", "They", "It", "You", "Our", "His", "Her", "Its", "Their", "My", "Your",
        "In", "On", "At", "For", "From", "With", "By", "To", "Of", "As", "After", "Before", "During", "Since", "Until", "Under", "Over",
        "However", "But", "And", "Or", "If", "When", "While", "Where", "Although", "Though", "Because", "Thus", "Therefore", "Moreover",
        "Furthermore", "Finally", "Then", "Here", "Each", "Both", "Some", "Most", "Many", "All", "No", "Not", "Only", "One", "Two",
        "What", "Why", "How", "Who", "Which", "Is", "Are", "Was", "Were", "Do", "Does", "Did", "Please", "Also", "An", "So", "Once", "Every", "Such",
    };

    /// <inheritdoc/>
    public override string LanguageCode => "en";

    /// <inheritdoc/>
    public override string LanguageName => "English";

    /// <inheritdoc/>
    public override string SentenceEndPattern =>
        // The closing quotes and brackets after the mark, and a reference written against it (.[12]), belong to the sentence; the next one starts with a capital, a number
        // or a Greek letter, perhaps behind an opening quote or bracket, with a name like "p53" or "cDNA", or with "(a)" or "(a-f)".
        @"(?<=[^\s.!?…])[.!?…]+(?:[""'”’)\]]|\[\d{1,3}(?:[-–,]\s?\d{1,3})*\])*(?=\s+(?:[""'“‘(\[]*(?:[\p{Lu}0-9α-ω]|[a-z]{1,4}[\p{Lu}0-9α-ω])|\([a-z]{1,3}(?:[-–,]\s?[a-z]{1,3})?\))|\s*$|\s*\n)";

    /// <inheritdoc/>
    public override string SectionMarkerPattern =>
        @"^[\s]*(?:" +
            // Markdown headers
            @"#{1,6}\s+|" +
            // Numbered lists
            @"\d+[\.\)]\s+|" +
            // Lettered lists
            @"[a-zA-Z][\.\)]\s+|" +
            // Bullet points
            @"[\-\*•]\s+" +
        @")";

    /// <inheritdoc/>
    public override IReadOnlySet<string> Abbreviations => EnglishAbbreviations;

    private protected override IReadOnlySet<string> EndingAbbreviations => Ending;

    private protected override IReadOnlySet<string> SentenceOpeners => Openers;
}
