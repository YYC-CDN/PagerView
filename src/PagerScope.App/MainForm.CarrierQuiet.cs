// Produced by MrBungle
// 2026-12-23

namespace PagerScope.App;

// "Carrier went quiet" warning (0.10.11): one channel stops while the others keep decoding, like Spok on
// 2026-12-22 while American Messaging carried on. Each ticked channel's pages over the last 24 hours give its
// normal rate; when a channel that should have sent at least 10 pages in the quiet time has sent none, while
// other channels are still decoding, the status bar says so, dongle-log.txt notes it and (if chosen) an
// email/text alert goes out. A second note says when it is back.
public sealed partial class MainForm
{
    private readonly Dictionary<long, Queue<DateTime>> _carrierPages = new();
    private readonly HashSet<long> _carrierQuiet = new();
    private DateTime _carrierWatchStartUtc = DateTime.UtcNow;
    private DateTime _carrierCheckedUtc;

    private static long ChannelKey(double hz) => (long)Math.Round(hz / 1000);

    // Called for every page that comes in, hidden or not.
    private void CarrierPageArrived(double hz)
    {
        if (hz <= 0)
        {
            return;
        }
        long key = ChannelKey(hz);
        if (!_carrierPages.TryGetValue(key, out Queue<DateTime>? q))
        {
            _carrierPages[key] = q = new Queue<DateTime>();
        }
        q.Enqueue(DateTime.UtcNow);
        if (_carrierQuiet.Remove(key))
        {
            string name = ChannelName(hz);
            _statusText.Text = $"{name} is decoding again ({DateTime.Now:HH:mm}).";
            LogRecovery($"{name} is decoding again.");
            if (_settings.CarrierQuietEmail)
            {
                SendQuietAlert($"PagerView: {name} is back", $"{name} is decoding pages again ({DateTime.Now:yyyy-MM-dd HH:mm}).");
            }
        }
    }

    // Called from the main timer; does its work once a minute.
    private void CheckCarrierQuiet()
    {
        DateTime now = DateTime.UtcNow;
        if (!_running)
        {
            _carrierWatchStartUtc = now;
            _carrierQuiet.Clear();
            return;
        }
        if (!_settings.CarrierQuietWarn || (now - _carrierCheckedUtc).TotalSeconds < 60)
        {
            return;
        }
        _carrierCheckedUtc = now;
        DateTime dayAgo = now.AddHours(-24);
        foreach (Queue<DateTime> q in _carrierPages.Values)
        {
            while (q.Count > 0 && q.Peek() < dayAgo)
            {
                q.Dequeue();
            }
        }
        double watchedHours = Math.Min(24, (now - _carrierWatchStartUtc).TotalHours);
        if (watchedHours < 2)
        {
            return; // too soon to know what normal is
        }
        var ticked = _settings.Channels.Select(ChannelKey).ToHashSet();
        // Only when something else is still decoding: if everything stopped, the "Nothing decoded" warning covers it.
        bool othersAlive = _carrierPages.Any(kv => kv.Value.Count > 0 && (now - kv.Value.Last()).TotalMinutes < 30);
        foreach (var kv in _carrierPages)
        {
            long key = kv.Key;
            Queue<DateTime> q = kv.Value;
            if (!ticked.Contains(key) || q.Count == 0 || _carrierQuiet.Contains(key))
            {
                continue;
            }
            double quietMinutes = (now - q.Last()).TotalMinutes;
            double perMinute = q.Count / (watchedHours * 60);
            if (quietMinutes < 30 || perMinute * quietMinutes < 10 || !othersAlive)
            {
                continue;
            }
            _carrierQuiet.Add(key);
            string name = ChannelName(key * 1000.0);
            string usual = perMinute * 60 >= 1 ? $"usually about {perMinute * 60:0} pages an hour" : "usually busier";
            _statusText.Text = $"{name} has gone quiet: nothing for {quietMinutes:0} minutes ({usual}), while other channels keep decoding.";
            LogRecovery($"{name} quiet for {quietMinutes:0} minutes ({usual}).");
            if (_settings.CarrierQuietEmail)
            {
                SendQuietAlert($"PagerView: {name} went quiet",
                    $"{name} hasn't sent a page for {quietMinutes:0} minutes ({usual}), while other channels are still decoding. It may be the carrier's transmitter.");
            }
        }
    }
}
