// Produced by MrBungle
// 2026-12-11

using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace PagerView.Alerts;

// A small SMTP sender (EHLO, STARTTLS or port-465 TLS, AUTH PLAIN/LOGIN, MAIL, RCPT, DATA) used instead of
// .NET's SmtpClient, which Microsoft no longer recommends and which stalled sending to Gmail on MrBungle's PC.
// Every step has its own time limit, and a failure says which step stopped and what the server said.
public static class SmtpSender
{
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(20);

    public static async Task SendAsync(string host, int port, bool useTls, string user, string password,
        string from, IReadOnlyList<string> to, string subject, string body, List<string> transcript)
    {
        string step = "connecting";
        using var tcp = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            using (var cts = new CancellationTokenSource(StepTimeout))
            {
                await tcp.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            }
            Stream stream = tcp.GetStream();
            bool implicitTls = port == 465;
            if (implicitTls)
            {
                step = "secure connection (TLS)";
                stream = await StartTls(stream, host).ConfigureAwait(false);
            }

            step = "server greeting";
            await Expect(stream, transcript, null, 220).ConfigureAwait(false);
            step = "EHLO";
            string ehlo = await Expect(stream, transcript, "EHLO pagerview", 250).ConfigureAwait(false);
            if (useTls && !implicitTls)
            {
                step = "STARTTLS";
                await Expect(stream, transcript, "STARTTLS", 220).ConfigureAwait(false);
                step = "secure connection (TLS)";
                stream = await StartTls(stream, host).ConfigureAwait(false);
                transcript.Add("-- TLS on");
                step = "EHLO after TLS";
                ehlo = await Expect(stream, transcript, "EHLO pagerview", 250).ConfigureAwait(false);
            }
            if (user.Length > 0)
            {
                step = "login";
                if (ehlo.Contains("PLAIN", StringComparison.OrdinalIgnoreCase) || !ehlo.Contains("LOGIN", StringComparison.OrdinalIgnoreCase))
                {
                    string token = Convert.ToBase64String(Encoding.UTF8.GetBytes("\0" + user + "\0" + password));
                    await Expect(stream, transcript, "AUTH PLAIN " + token, 235, hide: "AUTH PLAIN ****").ConfigureAwait(false);
                }
                else
                {
                    await Expect(stream, transcript, "AUTH LOGIN", 334).ConfigureAwait(false);
                    await Expect(stream, transcript, Convert.ToBase64String(Encoding.UTF8.GetBytes(user)), 334, hide: "(user name)").ConfigureAwait(false);
                    await Expect(stream, transcript, Convert.ToBase64String(Encoding.UTF8.GetBytes(password)), 235, hide: "(password)").ConfigureAwait(false);
                }
            }
            step = "MAIL FROM";
            await Expect(stream, transcript, $"MAIL FROM:<{from}>", 250).ConfigureAwait(false);
            foreach (string r in to)
            {
                step = "RCPT TO " + r;
                await Expect(stream, transcript, $"RCPT TO:<{r}>", 250, 251).ConfigureAwait(false);
            }
            step = "DATA";
            await Expect(stream, transcript, "DATA", 354).ConfigureAwait(false);
            step = "sending the message";
            await Expect(stream, transcript, BuildMessage(from, to, subject, body) + "\r\n.", 250, hide: "(message)").ConfigureAwait(false);
            try
            {
                await Expect(stream, transcript, "QUIT", 221).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The mail is already accepted; a missing goodbye doesn't matter.
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Stopped at {step}: no answer from {host} within {StepTimeout.TotalSeconds:0} seconds.");
        }
        catch (SmtpReplyException ex)
        {
            throw new IOException($"Stopped at {step}: the server said \"{ex.Message}\"");
        }
        catch (Exception ex) when (ex is IOException or SocketException or System.Security.Authentication.AuthenticationException)
        {
            throw new IOException($"Stopped at {step}: {ex.Message}", ex);
        }
    }

    private sealed class SmtpReplyException : Exception
    {
        public SmtpReplyException(string reply) : base(reply)
        {
        }
    }

    private static async Task<Stream> StartTls(Stream inner, string host)
    {
        var ssl = new SslStream(inner, false);
        using var cts = new CancellationTokenSource(StepTimeout);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, cts.Token).ConfigureAwait(false);
        return ssl;
    }

    // Sends one command (unless null) and reads the whole reply; throws unless its code is one of 'ok'.
    private static async Task<string> Expect(Stream s, List<string> transcript, string? command, int ok, int ok2 = -1, string? hide = null)
    {
        using var cts = new CancellationTokenSource(StepTimeout);
        if (command != null)
        {
            transcript.Add("> " + (hide ?? command));
            byte[] data = Encoding.UTF8.GetBytes(command + "\r\n");
            await s.WriteAsync(data, cts.Token).ConfigureAwait(false);
            await s.FlushAsync(cts.Token).ConfigureAwait(false);
        }
        var reply = new StringBuilder();
        var line = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            int n = await s.ReadAsync(one, cts.Token).ConfigureAwait(false);
            if (n == 0)
            {
                throw new IOException("the server closed the connection");
            }
            if (one[0] != (byte)'\n')
            {
                if (one[0] != (byte)'\r')
                {
                    line.Add(one[0]);
                }
                continue;
            }
            string text = Encoding.UTF8.GetString(line.ToArray());
            line.Clear();
            reply.Append(text).Append('\n');
            transcript.Add("< " + text);
            // The last line of a reply has a space (not a dash) after the 3-digit code.
            if (text.Length < 4 || text[3] != '-')
            {
                int code = text.Length >= 3 && int.TryParse(text.AsSpan(0, 3), out int c) ? c : 0;
                if (code != ok && code != ok2)
                {
                    throw new SmtpReplyException(text);
                }
                return reply.ToString();
            }
        }
    }

    private static string BuildMessage(string from, IReadOnlyList<string> to, string subject, string body)
    {
        bool ascii = (subject + body).All(c => c < 128);
        var sb = new StringBuilder();
        sb.Append("Date: ").Append(DateTimeOffset.Now.ToString("ddd, dd MMM yyyy HH:mm:ss ", System.Globalization.CultureInfo.InvariantCulture))
          .Append(DateTimeOffset.Now.ToString("zzz", System.Globalization.CultureInfo.InvariantCulture).Replace(":", "")).Append("\r\n");
        sb.Append("From: PagerView <").Append(from).Append(">\r\n");
        sb.Append("To: ").Append(string.Join(", ", to.Select(t => "<" + t + ">"))).Append("\r\n");
        if (subject.Length > 0)
        {
            sb.Append("Subject: ").Append(ascii ? subject : "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(subject)) + "?=").Append("\r\n");
        }
        sb.Append("Message-ID: <").Append(Guid.NewGuid().ToString("N")).Append("@pagerview>\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append("Content-Type: text/plain; charset=utf-8\r\n");
        if (ascii)
        {
            sb.Append("Content-Transfer-Encoding: 7bit\r\n\r\n");
            foreach (string raw in body.Replace("\r\n", "\n").Split('\n'))
            {
                // Lines starting with a dot are doubled (SMTP "dot-stuffing"); very long lines are split.
                string l = raw;
                do
                {
                    string part = l.Length > 900 ? l.Substring(0, 900) : l;
                    l = l.Length > 900 ? l.Substring(900) : "";
                    sb.Append(part.StartsWith('.') ? "." + part : part).Append("\r\n");
                }
                while (l.Length > 0);
            }
        }
        else
        {
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(body.Replace("\r\n", "\n").Replace("\n", "\r\n")));
            for (int i = 0; i < b64.Length; i += 76)
            {
                sb.Append(b64, i, Math.Min(76, b64.Length - i)).Append("\r\n");
            }
        }
        return sb.ToString().TrimEnd('\r', '\n');
    }
}
