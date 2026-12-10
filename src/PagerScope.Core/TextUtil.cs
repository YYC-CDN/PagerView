// Produced by MrBungle
// 2026-12-10

using System.Text;

namespace PagerScope.Core;

public static class TextUtil
{
    // Appends a 7-bit pager character. Control characters are shown in angle brackets.
    // Returns true when the character is ordinary printable text (used to guess alpha vs numeric).
    public static bool AppendPagerChar(StringBuilder sb, char c)
    {
        if (c >= 0x20 && c < 0x7F)
        {
            sb.Append(c);
            return true;
        }
        switch ((int)c)
        {
            case 0x0A:
                sb.Append("<LF>");
                return true;
            case 0x0D:
                sb.Append("<CR>");
                return true;
            case 0x00:
                sb.Append("<NUL>");
                return true;
            case 0x03:
                sb.Append("<ETX>");
                return true;
            case 0x04:
                sb.Append("<EOT>");
                return true;
            case 0x17:
                sb.Append("<ETB>");
                return true;
            case 0x7F:
                sb.Append("<DEL>");
                return false;
            default:
                sb.Append("<").Append(((int)c).ToString("X2")).Append(">");
                return false;
        }
    }

    public static string TrimTrailingControl(string s)
    {
        string[] tails = { "<NUL>", "<ETX>", "<EOT>", "<ETB>" };
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (string t in tails)
            {
                if (s.EndsWith(t, StringComparison.Ordinal))
                {
                    s = s.Substring(0, s.Length - t.Length);
                    changed = true;
                }
            }
        }
        return s.TrimEnd();
    }
}
