// Produced by MrBungle
// 2026-12-14

using System.Text.RegularExpressions;

namespace PagerScope.App;

// Settings > Pages > Tidy up email pages (0.10.8, MrBungle 2026-12-14). Pages that started life as an email
// (Google Voice texts forwarded to a pager, for example) carry every link as <https://...> and a footer of
// YOUR ACCOUNT / HELP CENTER / HELP FORUM. In the Favorites report this strips that clutter so only the
// message is left; email/text alerts use it too (own switch). The lists, the page window, the log and rules
// keep the whole page (MrBungle's choice).
internal static class PageTidy
{
    public static bool Enabled { get; set; } = true;

    // <https://...>, <http://...>, <mailto:...>; a link cut off at the end of the page (no closing >) too.
    private static readonly Regex Link = new(@"<\s*(?:https?://|mailto:|www\.)[^>]*(?:>|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Google Voice's footer: everything from the first of these to the end goes.
    private static readonly Regex VoiceFooter = new(@"\s*\b(?:YOUR ACCOUNT|HELP CENTER|HELP FORUM|To respond to this text message|Google LLC)\b.*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex VoiceSubject = new(@"^\s*Subj(?:ect)?:\s*New text message from\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Some Google Voice pages start with the email's From line: From:"Name (SMS)" <long-number@txt.voice.google.com>.
    // It pushes the message off a small screen (watch), and the Subj line already names the sender (MrBungle, 2026-12-22).
    private static readonly Regex VoiceFrom = new(@"^\s*From:\s*(?:""[^""]*""|[^<]*)\s*<[^>]*voice\.google[^>]*>\s*(?:<CR><LF>|<LF>|<CR>)*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // HTML that email-to-pager gateways leave in (receipts, newsletters): <img src="...">, <a href=...>, <br/> etc.
    private static readonly Regex Html = new(@"<\s*/?\s*(?:img|a|div|span|p|br|table|tbody|td|tr|font|b|i|u|strong|em|center|html|body|head|meta|style)\b[^>]*(?:>|$)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Spaces = new(@"[ \t]{2,}", RegexOptions.Compiled);

    // Same-page / repeat checks (MrBungle, 2026-12-17): two different Google Voice texts share a long header and
    // footer, so the 85% similarity check called them the same page and hid the second one as a repeat. Compare only
    // the message itself: links, footer and the "Text from Name (phone)" header are left out.
    private static readonly Regex VoiceHeader = new(@"^Text from [^<]*?\(\d{3}\)\s*\d{3}-\d{4}\s*(?:<CR><LF>|<LF>|<CR>)*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool SamePage(string a, string b)
    {
        if (a == b)
        {
            return true;
        }
        return PagerScope.Core.SamePage.Similar(ForCompare(a), ForCompare(b));
    }

    private static string ForCompare(string text)
    {
        string c = Clean(text);
        if (ReferenceEquals(c, text) || c == text)
        {
            return text;
        }
        string body = VoiceHeader.Replace(c, "");
        return body.Trim().Length > 0 ? body : c;
    }

    // Takes and returns the page text with PagerView's <LF>/<CR> markers in it.
    public static string Apply(string text) => Enabled ? Clean(text) : text;

    // The same clean-up whatever the report setting says (email alerts have their own switch).
    public static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 && text.IndexOf("Subj", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return text;
        }
        bool voice = text.Contains("voice.google", StringComparison.OrdinalIgnoreCase) || VoiceSubject.IsMatch(text);
        string t = Html.Replace(Link.Replace(text, " "), " ");
        if (t == text && !voice)
        {
            return text;
        }
        if (voice)
        {
            t = VoiceFrom.Replace(t, "");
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
