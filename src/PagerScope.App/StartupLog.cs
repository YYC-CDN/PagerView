// Produced by MrBungle
// 2026-12-19

using System.Diagnostics;

namespace PagerScope.App;

// Writes Documents\PagerView\startup-log.txt (0.10.9 beta): every start-up step with the time it took, the
// first samples from each dongle, and any moment the window stopped responding for more than a second.
// Made fresh on every start and only written for the first 3 minutes, so it stays tiny.
internal static class StartupLog
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly object Gate = new();
    private static string? _file;
    private static DateTime _untilUtc;

    public static void Begin()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView");
            Directory.CreateDirectory(folder);
            _file = Path.Combine(folder, "startup-log.txt");
            _untilUtc = DateTime.UtcNow.AddMinutes(3);
            File.WriteAllText(_file, $"PagerView {Branding.Version} started {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n");
        }
        catch (Exception)
        {
            _file = null;
        }
    }

    public static void Mark(string text)
    {
        if (_file == null || DateTime.UtcNow > _untilUtc)
        {
            return;
        }
        try
        {
            lock (Gate)
            {
                File.AppendAllText(_file, $"{DateTime.Now:HH:mm:ss.fff}  +{Clock.ElapsedMilliseconds,7} ms  {text}\r\n");
            }
        }
        catch (Exception)
        {
        }
    }

    // Pings the window's thread every quarter second; a reply that takes over a second is logged as a freeze,
    // so the step logged just before it is the one that held things up.
    public static void WatchWindow(Control window)
    {
        var thread = new Thread(() =>
        {
            while (DateTime.UtcNow < _untilUtc && !window.IsDisposed)
            {
                Thread.Sleep(250);
                if (!window.IsHandleCreated)
                {
                    continue;
                }
                var sw = Stopwatch.StartNew();
                using var done = new ManualResetEventSlim();
                try
                {
                    window.BeginInvoke(() => done.Set());
                }
                catch (Exception)
                {
                    return;
                }
                if (!done.Wait(1000))
                {
                    Mark("Window not responding...");
                    done.Wait(Timeout.Infinite);
                    Mark($"Window responding again after {sw.ElapsedMilliseconds} ms");
                }
            }
        }) { IsBackground = true, Name = "Startup watch" };
        thread.Start();
    }
}
