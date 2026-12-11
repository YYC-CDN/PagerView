// Produced by MrBungle
// 2026-12-10

using System.Net;
using System.Net.Mail;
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
    public int MinSecondsPerRule { get; set; } = 60;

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
    private readonly Channel<(string Subject, string Body)> _queue = Channel.CreateBounded<(string, string)>(
        new BoundedChannelOptions(20) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Dictionary<FilterRule, DateTime> _lastSent = new();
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
        if (_lastSent.TryGetValue(rule, out DateTime last) && (now - last).TotalSeconds < Math.Max(0, s.MinSecondsPerRule))
        {
            Log($"skipped (same rule alerted under {s.MinSecondsPerRule} s ago): {m.CapcodeText}");
            return;
        }
        _lastSent[rule] = now;
        (string subject, string body) = Compose(m, rule, freqName, s.ShortForTexts);
        _queue.Writer.TryWrite((subject, body));
    }

    public static (string Subject, string Body) Compose(PagerMessage m, FilterRule? rule, string freqName, bool shortForm)
    {
        string text = m.Text.Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim();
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
    public static async Task SendNowAsync(EmailSettings s, string subject, string body)
    {
        using var client = new SmtpClient(s.Host.Trim(), s.Port)
        {
            EnableSsl = s.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 20000,
        };
        if (s.User.Trim().Length > 0)
        {
            client.Credentials = new NetworkCredential(s.User.Trim(), s.Password);
        }
        string from = s.From.Trim().Length > 0 ? s.From.Trim() : s.User.Trim();
        using var mail = new MailMessage { From = new MailAddress(from, "PagerView"), Subject = subject, Body = body, BodyEncoding = Encoding.UTF8, SubjectEncoding = Encoding.UTF8 };
        foreach (string to in s.To.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            mail.To.Add(to.Trim());
        }
        // SmtpClient's Timeout only covers the old blocking Send, not SendMailAsync: without our own
        // time limit a stalled connection waited forever and every later alert queued up behind it.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await client.SendMailAsync(mail, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"No answer from {s.Host.Trim()} port {s.Port} within 30 seconds.");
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
        if (ex is SmtpException smtp)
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
            await foreach ((string subject, string body) in _queue.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
            {
                EmailSettings s = _settings().Clone();
                string what = (subject.Length > 0 ? subject : body.Length > 40 ? body.Substring(0, 40) : body).Replace('\n', ' ');
                try
                {
                    await SendNowAsync(s, subject, body).ConfigureAwait(false);
                    SentCount++;
                    LastStatus = $"Email alert sent {DateTime.Now:HH:mm:ss}";
                    Log($"SENT to {s.To.Trim()}: {what}");
                }
                catch (Exception ex)
                {
                    LastStatus = "Email alert failed: " + Reason(ex);
                    Log($"FAILED to {s.To.Trim()}: {what} -- {Reason(ex)}");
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
