// Produced by MrBungle
// 2026-12-10

using System.Text.Json;
using System.Text.RegularExpressions;

namespace PagerScope.Core;

// What GitHub says about the latest release: version from the tag (e.g. "Version0.8.6"),
// the notes, and the full app zip (PagerView-<ver>-win-x64.zip).
public sealed class ReleaseInfo
{
    public string Tag { get; init; } = "";
    public Version Version { get; init; } = new(0, 0);
    public string VersionText { get; init; } = "";
    public string Notes { get; init; } = "";
    public string PageUrl { get; init; } = "";
    public string ZipUrl { get; init; } = "";
    public string ZipName { get; init; } = "";
    public long ZipSize { get; init; }

    private static readonly Regex VersionPattern = new(@"(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?", RegexOptions.Compiled);

    public static Version? ParseVersion(string text)
    {
        Match m = VersionPattern.Match(text ?? "");
        if (!m.Success)
        {
            return null;
        }
        int part(int g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value) : 0;
        return new Version(part(1), part(2), part(3), part(4));
    }

    public static string Short(Version v)
    {
        return v.Revision > 0 ? v.ToString(4) : v.ToString(3);
    }

    // Parses the JSON of GET /repos/{owner}/{repo}/releases/latest. Null if it is not usable.
    public static ReleaseInfo? Parse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        if (r.TryGetProperty("draft", out JsonElement d) && d.ValueKind == JsonValueKind.True)
        {
            return null;
        }
        if (r.TryGetProperty("prerelease", out JsonElement p) && p.ValueKind == JsonValueKind.True)
        {
            return null;
        }
        string tag = r.TryGetProperty("tag_name", out JsonElement t) ? t.GetString() ?? "" : "";
        Version? v = ParseVersion(tag);
        if (v == null && r.TryGetProperty("name", out JsonElement n))
        {
            v = ParseVersion(n.GetString() ?? "");
        }
        if (v == null)
        {
            return null;
        }
        string zipUrl = "", zipName = "";
        long size = 0;
        if (r.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
        {
            // Prefer the full app zip; never the small update zip (it needs an existing folder of the right version).
            foreach (JsonElement a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out JsonElement an) ? an.GetString() ?? "" : "";
                if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.Contains("win-x64", StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("source", StringComparison.OrdinalIgnoreCase))
                {
                    zipName = name;
                    zipUrl = a.TryGetProperty("browser_download_url", out JsonElement u) ? u.GetString() ?? "" : "";
                    size = a.TryGetProperty("size", out JsonElement s) && s.TryGetInt64(out long sz) ? sz : 0;
                    break;
                }
            }
        }
        return new ReleaseInfo
        {
            Tag = tag,
            Version = v,
            VersionText = Short(v),
            Notes = r.TryGetProperty("body", out JsonElement b) ? b.GetString() ?? "" : "",
            PageUrl = r.TryGetProperty("html_url", out JsonElement h) ? h.GetString() ?? "" : "",
            ZipUrl = zipUrl,
            ZipName = zipName,
            ZipSize = size,
        };
    }

    public bool IsNewerThan(string currentVersion)
    {
        Version? cur = ParseVersion(currentVersion);
        return cur != null && Version > cur;
    }
}
