// Produced by MrBungle
// 2026-12-10

using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using PagerScope.Core;

namespace PagerView.Alerts;

// Email alerts, like PDW's "Send email": a rule with its Email box ticked sends the page to one or more
// addresses (a normal mailbox, or a carrier's email-to-text address such as number@tmomail.net).
// Sending happens on a background queue so decoding never waits; at most one alert per rule per minute.
public sealed class EmailSettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string User { get; set; } = "";

    // The password, encrypted with Windows (DPAPI) for this Windows user only. Never stored as plain text.
    public string ProtectedPassword { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";

    // Text-message addresses show the subject and body squeezed into one SMS: keep it short.
    public bool ShortForTexts { get; set; }
    // 0.10.8: strip <https://...> links and the Google Voice footer from email pages before sending (MrBungle 2026-12-15).
    public bool TidyText { get; set; } = true;
    // Since 0.9.7: every different page gets its own alert. Only an exact repeat (same capcode and text)
    // within RepeatSeconds is skipped, and at most MaxPerMinute alerts go out per minute (flood guard).
    public int RepeatSeconds { get; set; } = 120;
    public int MaxPerMinute { get; set; } = 10;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Password
    {
        get
        {
            if (ProtectedPassword.Length == 0)
            {
                return "";
            }
            try
            {
                byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception)
            {
                return "";
            }
        }
        set
        {
            ProtectedPassword = string.IsNullOrEmpty(value)
                ? ""
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
        }
    }

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PagerView email alerts");

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Complete => Host.Trim().Length > 0 && To.Trim().Length > 0 && (From.Trim().Length > 0 || User.Trim().Length > 0);

    public EmailSettings Clone() => (EmailSettings)MemberwiseClone();
}

public sealed class EmailAlerts : IDisposable
{
    private readonly Func<EmailSettings> _settings;
    private readonly Channel<(string Subject, string Body, string To)> _queue = Channel.CreateBounded<(string, string, string)>(
        new BoundedChannelOptions(20) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Dictionary<string, DateTime> _lastSent = new();
    private readonly Queue<DateTime> _recentSends = new();
    private readonly CancellationTokenSource _stop = new();

    public EmailAlerts(Func<EmailSettings> settings)
    {
        _settings = settings;
        _ = Task.Run(Worker);
    }

    // Last result, for the status bar: null = nothing sent yet.
    public string? LastStatus { get; private set; }
    public int SentCount { get; private set; }

    // Called on the UI thread for every page a rule with the Email box matched.
    public void Notify(PagerMessage m, FilterRule rule, string freqName)
    {
        EmailSettings s = _settings();
        if (!s.Enabled || !s.Complete)
        {
            return;
        }
        DateTime now = DateTime.Now;
        string key = m.CapcodeText + "|" + SamePage.Normalize(m.Text);
        if (_lastSent.TryGetValue(key, out DateTime last) && (now - last).TotalSeconds < Math.Max(0, s.RepeatSeconds))
        {
            Log($"skipped (exact repeat of a page alerted {(now - last).TotalSeconds:0} s ago): {m.CapcodeText}");
            return;
        }
        while (_recentSends.Count > 0 && (now - _recentSends.Peek()).TotalSeconds >= 60)
        {
            _recentSends.Dequeue();
        }
        if (_recentSends.Count >= Math.Max(1, s.MaxPerMinute))
        {
            Log($"skipped (already {s.MaxPerMinute} alerts in the last minute): {m.CapcodeText}");
            return;
        }
        _recentSends.Enqueue(now);
        _lastSent[key] = now;
        if (_lastSent.Count > 500)
        {
            foreach (string old in _lastSent.Where(kv => (now - kv.Value).TotalSeconds > s.RepeatSeconds).Select(kv => kv.Key).ToList())
            {
                _lastSent.Remove(old);
            }
        }
        // MrBungle, 2026-12-26: the short one-SMS form only goes to carrier text addresses (@tmomail.net etc.);
        // ordinary email addresses always get the whole page, even with "Short message" ticked.
        (string textTo, string mailTo) = SplitRecipients(s);
        if (textTo.Length > 0)
        {
            (string ss, string sb) = Compose(m, rule, freqName, true, s.TidyText);
            _queue.Writer.TryWrite((ss, sb, textTo));
        }
        if (mailTo.Length > 0)
        {
            (string subject, string body) = Compose(m, rule, freqName, false, s.TidyText);
            _queue.Writer.TryWrite((subject, body, mailTo));
        }
    }

    // Carrier email-to-text gateways: these show subject and body squeezed into one SMS.
    private static readonly string[] TextGateways =
    {
        "tmomail.net", "vtext.com", "vzwpix.com", "txt.att.net", "mms.att.net", "messaging.sprintpcs.com", "pm.sprint.com",
        "mymetropcs.com", "sms.myboostmobile.com", "myboostmobile.com", "sms.cricketwireless.net", "mms.cricketwireless.net",
        "email.uscc.net", "msg.fi.google.com", "text.republicwireless.com", "vmobl.com", "mmst5.tracfone.com", "message.ting.com",
        "txt.bell.ca", "pcs.rogers.com", "msg.telus.com", "txt.freedommobile.ca",
    };

    public static bool IsTextAddress(string address)
    {
        int at = address.LastIndexOf('@');
        return at >= 0 && TextGateways.Contains(address[(at + 1)..].Trim().ToLowerInvariant());
    }

    // (text-message addresses that get the short form, everyone else). With "Short message" unticked everyone gets the whole page.
    public static (string TextTo, string MailTo) SplitRecipients(EmailSettings s)
    {
        var all = s.To.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToList();
        var texts = s.ShortForTexts ? all.Where(IsTextAddress).ToList() : new List<string>();
        return (string.Join(",", texts), string.Join(",", all.Except(texts)));
    }

    // A plain alert that isn't a page, e.g. "nothing decoded for 30 minutes" (0.10.10). Uses the same email settings.
    public void NotifyText(string subject, string body)
    {
        EmailSettings s = _settings();
        if (!s.Enabled || !s.Complete)
        {
            return;
        }
        (string textTo, string mailTo) = SplitRecipients(s);
        if (textTo.Length > 0)
        {
            _queue.Writer.TryWrite(("", body.Length > 160 ? body.Substring(0, 157) + "..." : body, textTo));
        }
        if (mailTo.Length > 0)
        {
            _queue.Writer.TryWrite((subject, body + "\n-- sent by PagerView", mailTo));
        }
    }

    public static (string Subject, string Body) Compose(PagerMessage m, FilterRule? rule, string freqName, bool shortForm, bool tidy = true)
    {
        string text = (tidy ? PagerScope.App.PageTidy.Clean(m.Text) : m.Text).Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim();
        string label = rule?.Label.Trim() ?? "";
        if (shortForm)
        {
            // One SMS: no subject, "label capcode: text", cut to 160 characters.
            string sms = $"{(label.Length > 0 ? label + " " : "")}{m.CapcodeText}: {text.Replace('\n', ' ')}";
            return ("", sms.Length > 160 ? sms.Substring(0, 157) + "..." : sms);
        }
        string subject = $"PagerView: {(label.Length > 0 ? label : m.CapcodeText)}";
        string body = text + "\n\n" +
                      $"{m.Time:yyyy-MM-dd HH:mm:ss}  capcode {m.CapcodeText}" +
                      (freqName.Length > 0 ? "  " + freqName : "") +
                      (label.Length > 0 ? "  (" + label + ")" : "") +
                      "\n-- sent by PagerView";
        return (subject, body);
    }

    // Sends right away (Send test button). Throws with the server's reason on failure.
    public static async Task SendNowAsync(EmailSettings s, string subject, string body, string? toOverride = null)
    {
        string from = s.From.Trim().Length > 0 ? s.From.Trim() : s.User.Trim();
        var to = (toOverride ?? s.To).Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToList();
        var transcript = new List<string>();
        try
        {
            await SmtpSender.SendAsync(s.Host.Trim(), s.Port, s.UseSsl, s.User.Trim(), s.Password, from, to, subject, body, transcript).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // What the server and PagerView said, so the log shows exactly where it stopped (no password in it).
            Log("conversation with " + s.Host.Trim() + ":\r\n        " + string.Join("\r\n        ", transcript));
            throw;
        }
    }

    // Every alert attempt goes to Documents\PagerView\email-log.txt (time, who, sent or the reason it failed).
    public static string LogFolder { get; set; } = "";

    public static void Log(string line)
    {
        try
        {
            if (LogFolder.Length == 0)
            {
                return;
            }
            Directory.CreateDirectory(LogFolder);
            File.AppendAllText(Path.Combine(LogFolder, "email-log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}\r\n");
        }
        catch (Exception)
        {
        }
    }

    private static string Reason(Exception ex)
    {
        var sb = new StringBuilder(ex.Message);
        for (Exception? inner = ex.InnerException; inner != null; inner = inner.InnerException)
        {
            sb.Append(" / ").Append(inner.Message);
        }
        if (ex is System.Net.Mail.SmtpException smtp)
        {
            sb.Append(" (SMTP status ").Append(smtp.StatusCode).Append(')');
        }
        return sb.ToString();
    }

    public static string Describe(Exception ex) => Reason(ex);

    private async Task Worker()
    {
        try
        {
            await foreach ((string subject, string body, string toList) in _queue.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
            {
                EmailSettings s = _settings().Clone();
                string what = (subject.Length > 0 ? subject : body.Length > 40 ? body.Substring(0, 40) : body).Replace('\n', ' ');
                // Gmail now and then doesn't answer a new connection: try again after 10 s and 60 s.
                int[] waits = { 0, 10, 60 };
                for (int attempt = 0; attempt < waits.Length; attempt++)
                {
                    if (waits[attempt] > 0)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(waits[attempt]), _stop.Token).ConfigureAwait(false);
                    }
                    try
                    {
                        await SendNowAsync(s, subject, body, toList).ConfigureAwait(false);
                        SentCount++;
                        LastStatus = $"Email alert sent {DateTime.Now:HH:mm:ss}";
                        Log($"SENT to {toList}: {what}" + (attempt > 0 ? $" (try {attempt + 1})" : ""));
                        break;
                    }
                    catch (Exception ex)
                    {
                        bool last = attempt == waits.Length - 1;
                        LastStatus = "Email alert failed: " + Reason(ex);
                        Log($"{(last ? "FAILED" : "retrying")} to {toList}: {what} -- {Reason(ex)}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _queue.Writer.TryComplete();
    }
}
