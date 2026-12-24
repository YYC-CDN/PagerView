// Produced by MrBungle
// 2026-12-23

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace PagerScope.App;

// A tiny read-only web server for the phone and tablet view. Plain TcpListener (not HttpListener) so it works
// without admin rights or URL reservations. It answers GET requests only, and only when the link's key matches.
// Pages never leave the home network: it listens on the PC's network address, and the router keeps it inside.
public sealed class WebView : IDisposable
{
    private TcpListener? _listener;
    private CancellationTokenSource? _stop;
    private readonly string _key;
    private readonly Func<string> _page;
    private readonly Func<string, string> _data;

    public int Port { get; }
    public string? Error { get; private set; }
    public DateTime LastRequestUtc { get; private set; }

    // data(query) returns the JSON for /data?...; page() returns the HTML.
    public WebView(int port, string key, Func<string> page, Func<string, string> data)
    {
        Port = port;
        _key = key;
        _page = page;
        _data = data;
    }

    public bool Start()
    {
        try
        {
            _listener = new TcpListener(IPAddress.Any, Port);
            _listener.Start();
            _stop = new CancellationTokenSource();
            _ = AcceptLoop(_listener, _stop.Token);
            Error = null;
            return true;
        }
        catch (Exception ex)
        {
            Error = ex is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }
                ? $"Port {Port} is already used by another program. Pick another port in Settings."
                : ex.Message;
            _listener = null;
            return false;
        }
    }

    public void Dispose()
    {
        try
        {
            _stop?.Cancel();
            _listener?.Stop();
        }
        catch (Exception)
        {
        }
        _listener = null;
    }

    private async Task AcceptLoop(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop);
            }
            catch (Exception)
            {
                return;
            }
            _ = Task.Run(() => Serve(client), stop);
        }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                NetworkStream stream = client.GetStream();
                // Only the request line matters; read up to the end of the headers (8 KB max).
                var buf = new byte[8192];
                int got = 0;
                while (got < buf.Length)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(got, buf.Length - got)).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                    if (n == 0)
                    {
                        break;
                    }
                    got += n;
                    if (Encoding.ASCII.GetString(buf, 0, got).Contains("\r\n\r\n"))
                    {
                        break;
                    }
                }
                string head = Encoding.ASCII.GetString(buf, 0, got);
                string[] first = head.Split("\r\n")[0].Split(' ');
                if (first.Length < 2 || first[0] != "GET")
                {
                    await Send(stream, 405, "text/plain", "GET only");
                    return;
                }
                string target = first[1];
                string path = target.Split('?')[0];
                string query = target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "";
                var q = query.Split('&', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Split('=', 2))
                    .GroupBy(p => Uri.UnescapeDataString(p[0]))
                    .ToDictionary(g => g.Key, g => g.First().Length > 1 ? Uri.UnescapeDataString(g.First()[1]) : "");
                if (path == "/favicon.ico")
                {
                    await Send(stream, 404, "text/plain", "");
                    return;
                }
                if (!q.TryGetValue("k", out string? k) || k != _key)
                {
                    await Send(stream, 403, "text/html; charset=utf-8",
                        "<!doctype html><meta name=viewport content='width=device-width'><body style='font:18px sans-serif;background:#0f1419;color:#e6edf3;padding:30px'>" +
                        "PagerView: scan the QR code in PagerView (View &gt; Phone and tablet view) to open this page.</body>");
                    return;
                }
                LastRequestUtc = DateTime.UtcNow;
                if (path == "/")
                {
                    await Send(stream, 200, "text/html; charset=utf-8", _page());
                }
                else if (path == "/data")
                {
                    await Send(stream, 200, "application/json; charset=utf-8", _data(query));
                }
                else
                {
                    await Send(stream, 404, "text/plain", "Not found");
                }
            }
            catch (Exception)
            {
                // A phone that went to sleep mid-request: nothing to do.
            }
        }
    }

    private static async Task Send(NetworkStream stream, int code, string type, string body)
    {
        byte[] data = Encoding.UTF8.GetBytes(body);
        string status = code switch { 200 => "OK", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", _ => "Error" };
        string head = $"HTTP/1.1 {code} {status}\r\nContent-Type: {type}\r\nContent-Length: {data.Length}\r\n" +
                      "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(data);
        await stream.FlushAsync();
    }

    // The PC's address on the home network: the IPv4 address of a working adapter that has a gateway.
    public static string? LocalAddress()
    {
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces()
                         .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                         .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1))
            {
                IPInterfaceProperties props = ni.GetIPProperties();
                if (!props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                {
                    continue;
                }
                UnicastIPAddressInformation? a = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
                if (a != null)
                {
                    return a.Address.ToString();
                }
            }
        }
        catch (Exception)
        {
        }
        return null;
    }

    public static string NewKey()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(10);
        return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
    }

    public static string Json(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break;
                case '\t': sb.Append(' '); break;
                case '<': sb.Append("\\u003c"); break;
                case '>': sb.Append("\\u003e"); break;
                case '&': sb.Append("\\u0026"); break;
                default:
                    if (c < 0x20) sb.Append(' ');
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
