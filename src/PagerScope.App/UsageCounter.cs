// Produced by MrBungle
// 2026-12-10

using System.Net.Http;
using System.Text;

namespace PagerView.Usage;

// Opt-in "app started" count. Sends ONE request per launch to GoatCounter with only the path
// "/app/start/<version>". No machine name, user name, settings, frequencies or pages are sent.
public static class UsageCounter
{
    public const string Site = "https://damageinc.goatcounter.com";

    // Token with only the "Record pageviews" permission. It can add counts, nothing else.
    public const string Token = "bg9i3r2fd1yi1n3tu0kzgeung1qap6o167c4151ldtbvlyym8yn";

    public static bool Configured => Token.Length > 0;

    public static void SendStart(string version)
    {
        if (!Configured)
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                using var req = new HttpRequestMessage(HttpMethod.Post, Site + "/api/v0/count");
                req.Headers.Add("Authorization", "Bearer " + Token);
                req.Headers.UserAgent.ParseAdd("PagerView/" + version);
                // GoatCounter treats a hit with no browser-style user_agent as a bot and leaves it out of the
                // dashboard (why MrBungle's own starts didn't show, 2026-12-11). 0.10.0's short "Mozilla/5.0 (Windows...) PagerView/x"
                // still didn't show (2026-12-12), so this is a full, generic desktop-Chrome string with PagerView added.
                string ua = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 PagerView/" + version;
                string body = "{\"no_sessions\":true,\"hits\":[{\"path\":\"/app/start/" + version + "\",\"title\":\"PagerView " + version +
                              " started\",\"user_agent\":\"" + ua + "\"}]}";
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                await http.SendAsync(req).ConfigureAwait(false);
            }
            catch
            {
                // Offline or blocked: never bother the user about it.
            }
        });
    }
}
