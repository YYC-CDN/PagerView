// Produced by MrBungle
// 2026-12-14

using System.Text.RegularExpressions;

namespace PagerScope.App;

// Settings > Pages > Tidy up email pages (0.10.8, MrBungle 2026-12-14). Pages that started life as an email
// (Google Voice texts forwarded to a pager, for example) carry every link as <https://...> and a footer of
// YOUR ACCOUNT / HELP CENTER / HELP FORUM. For the lists, alerts and the Favorites report this strips that
// clutter so only the message is left. Only what is shown changes: rules still match the page as received,
// the log keeps it whole, and the page window (double-click) shows the whole page with its links.
internal static class PageTidy
{
    public static bool Enabled { get; set; } = true;

    // <https://...>, <http://...>, <mailto:...>; a link cut off at the end of the page (no closing >) too.
    private static readonly Regex Link = new(@"<\s*(?:https?://|mailto:|www\.)[^>]*(?:>|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Google Voice's footer: everything from the first of these to the end goes.
    private static readonly Regex VoiceFooter = new(@"\s*\b(?:YOUR ACCOUNT|HELP CENTER|HELP FORUM|To respond to this text message|Google LLC)\b.*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex VoiceSubject = new(@"^\s*Subj(?:ect)?:\s*New text message from\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Spaces = new(@"[ \t]{2,}", RegexOptions.Compiled);

    // Takes and returns the page text with PagerView's <LF>/<CR> markers in it.
    public static string Apply(string text)
    {
        if (!Enabled || string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 && text.IndexOf("Subj", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return text;
        }
        bool voice = text.Contains("voice.google", StringComparison.OrdinalIgnoreCase) || VoiceSubject.IsMatch(text);
        string t = Link.Replace(text, " ");
        if (t == text && !voice)
        {
            return text;
        }
        if (voice)
        {
            t = VoiceFooter.Replace(t, "");
            t = VoiceSubject.Replace(t, "Text from ");
        }
        // Tidy the gaps the links left behind, and line breaks with nothing between them.
        t = Spaces.Replace(t, " ");
        t = Regex.Replace(t, @"\s*(<CR><LF>|<LF>|<CR>)\s*", "$1");
        t = Regex.Replace(t, @"(?:<CR><LF>|<LF>|<CR>){2,}", "<LF>");
        t = Regex.Replace(t, @"^(?:<CR><LF>|<LF>|<CR>|\s)+|(?:<CR><LF>|<LF>|<CR>|\s)+$", "");
        return t.Length == 0 ? text : t;
    }
}
