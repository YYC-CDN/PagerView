// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Spots pages whose text is random-looking characters (encrypted or binary data sent as alpha),
// for example "mECn@QmH<4:anPYEYeK76<0RB". Ordinary text, numbers, e-mail addresses and URLs pass.
public static class Readability
{
    public static bool LooksUnreadable(string text)
    {
        if (MostlyGarbageTokens(text))
        {
            return true;
        }
        int letters = 0;
        int switches = 0;
        int symbols = 0;
        int longestToken = 0;
        int tokenLength = 0;
        char previous = ' ';
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                tokenLength = 0;
                previous = ' ';
                continue;
            }
            tokenLength++;
            if (tokenLength > longestToken)
            {
                longestToken = tokenLength;
            }
            if (char.IsLetter(c))
            {
                letters++;
                // A capital right after a small letter inside a word ("NurseCall" has one; random text has many).
                if (char.IsUpper(c) && char.IsLower(previous))
                {
                    switches++;
                }
            }
            else if (char.IsDigit(c))
            {
            }
            else if (!".,:;-/'!?()&#+=_\"".Contains(c))
            {
                symbols++;
            }
            previous = c;
        }
        if (text.Length < 12 || letters < 6 || longestToken < 12)
        {
            return false;
        }
        double switchRate = (double)switches / letters;
        double symbolRate = (double)symbols / text.Length;
        return switchRate >= 0.15 || (switchRate >= 0.08 && symbolRate >= 0.08) || (switchRate >= 0.05 && symbolRate >= 0.12);
    }

    // Long "words" that mix capitals, small letters and digits (2IQSGXNWihO:?WZ^..., uC000F7038F08015D5C64v)
    // are not words; when they make up most of the page, the page is noise. URLs and e-mail addresses are exempt.
    private static bool MostlyGarbageTokens(string text)
    {
        text = text.Replace("<CR>", " ").Replace("<LF>", " ");
        int total = 0;
        int garbage = 0;
        foreach (string t in text.Split(new[] { ' ', '\t', '|' }, StringSplitOptions.RemoveEmptyEntries))
        {
            total += t.Length;
            if (t.Length < 12 || t.Contains("://") || t.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || (t.Contains('@') && t.Contains('.')))
            {
                continue;
            }
            if (t.Any(char.IsUpper) && t.Any(char.IsLower) && t.Any(char.IsDigit))
            {
                garbage += t.Length;
            }
        }
        return total >= 12 && garbage >= total * 0.6;
    }
}
