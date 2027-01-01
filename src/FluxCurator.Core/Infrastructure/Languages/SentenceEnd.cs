namespace FluxCurator.Core.Infrastructure.Languages;

/// <summary>
/// Judges whether the punctuation a <see cref="LanguageProfileBase.SentenceEndPattern"/> matched ends a sentence, and where
/// the sentence ends: closing quotes and brackets after the punctuation still belong to it.
/// </summary>
internal static class SentenceEnd
{
    internal static readonly char[] Opening = ['(', '[', '{', '"', '\'', '“', '‘', '«', '„', '¿', '¡'];

    /// <summary>The position after the sentence, or -1 when the match ends none.</summary>
    public static int Find(string text, int index, int length, LanguageProfileBase profile)
    {
        var end = index + length;
        var mark = index;
        while (mark < end && !IsMark(text[mark]))
            mark++;
        if (mark == end)
            return end;

        var afterMarks = mark;
        while (afterMarks < text.Length && IsMark(text[afterMarks]))
            afterMarks++;

        var closed = afterMarks;
        while (closed < text.Length && (IsClosing(text[closed]) || IsReference(text, closed, end)))
            closed++;

        // « Viens ! » has a space before the closing mark.
        if (closed + 1 < text.Length && text[closed] is ' ' or '\u00A0' or '\u202F' && text[closed + 1] == '»')
            closed += 2;

        var next = closed;
        var lineBreaks = 0;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
        {
            if (text[next] == '\n')
                lineBreaks++;
            next++;
        }

        if (closed > afterMarks)
        {
            // "Stop!" he said, (Is it?) and so on: the sentence goes on after the closing mark.
            if (text[mark] < 0x2E80 && next == closed && next < text.Length)
                return -1;
            // 「…。」と言った
            if (GoesOn(text, next) || (next == closed && next < text.Length && text[next] is 'と' or 'っ'))
                return -1;
            end = Math.Max(end, closed);
        }

        // - Halt! - rief er.
        if (next < text.Length && text[next] is '-' or '–' or '—' && lineBreaks == 0 && GoesOn(text, next))
            return -1;

        if (next == text.Length || lineBreaks > 1 || text[mark] != '.' || afterMarks - mark > 1)
            return end;

        if (LanguageProfileBase.IsListNumber(text, mark))
            return -1;

        var wordStart = mark;
        while (wordStart > 0 && mark - wordStart < 20 && !char.IsWhiteSpace(text[wordStart - 1]))
            wordStart--;
        var word = text[wordStart..mark].TrimStart(Opening);

        var abbreviation = profile.IsAbbreviation(text, mark);
        if (!abbreviation && !IsInitial(word) && !(profile.IsOrdinalLanguage && IsOrdinal(word)))
            return end;

        if (closed > afterMarks || (abbreviation && !IsInitial(word) && !profile.MayEndSentence(word + ".")))
            return -1;

        // "etc.", "min." and the like end the sentence before any word with a capital; a name may follow "Inc." or an initial.
        if (abbreviation && char.IsLower(word[0]) && char.IsUpper(text[next]))
            return end;

        return profile.OpensSentence(NextWord(text, next)) ? end : -1;
    }

    private static bool IsMark(char c) => c is '.' or '!' or '?' or '…' or '。' or '！' or '？' or '；' or ';';

    // Inside the match a pattern may take a reference along: .[12]
    private static bool IsReference(string text, int i, int matchEnd) =>
        i < matchEnd && (text[i] is '[' or ',' or '-' or '–' or ' ' || char.IsAsciiDigit(text[i])) && text.IndexOf(']', i, matchEnd - i) >= 0;

    private static bool IsClosing(char c) =>
        c is '"' or '\'' or '”' or '’' or '»' or ')' or ']' or '}' or '」' or '』' or '）' or '》' or '】';

    // The next letter is a small one, with or without a dash before it ("Halt!" - rief er).
    private static bool GoesOn(string text, int next)
    {
        while (next < text.Length && (text[next] is '-' or '–' or '—' or ',' || char.IsWhiteSpace(text[next])))
            next++;
        if (next == text.Length || !char.IsLower(text[next]))
            return false;

        // A name such as p53 or cDNA opens a sentence as it is written.
        for (var i = next + 1; i < text.Length && i < next + 5 && char.IsLetterOrDigit(text[i]); i++)
        {
            if (char.IsUpper(text[i]) || char.IsAsciiDigit(text[i]))
                return false;
        }

        return true;
    }

    // S, J.A, U.S, J.-C
    private static bool IsInitial(string word)
    {
        if (word.Length == 0)
            return false;

        for (var i = 0; i < word.Length; i++)
        {
            if (!char.IsUpper(word[i]))
                return false;
            if (++i == word.Length)
                return true;
            if (word[i] != '.')
                return false;
            if (i + 1 < word.Length && word[i + 1] == '-')
                i++;
        }

        return false;
    }

    private static bool IsOrdinal(string word) => word.Length is 1 or 2 && word.All(char.IsAsciiDigit);

    private static string NextWord(string text, int start)
    {
        while (start < text.Length && Array.IndexOf(Opening, text[start]) >= 0)
            start++;
        var end = start;
        while (end < text.Length && (char.IsLetter(text[end]) || text[end] is '\'' or '’'))
            end++;
        return text[start..end];
    }
}
