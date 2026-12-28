// Produced by MrBungle
// 2026-12-27

using System.Text;
using PagerScope.Core;

namespace PagerScope.App;

// Diagnostics for decode quality (MrBungle, 2026-12-27): timestamped drop lines in dongle-log.txt and a
// per-channel, per-minute frame summary in frame-log.txt.
public sealed partial class MainForm
{
    private DateTime _nextFrameLog = DateTime.MinValue;

    // Each rise in a radio's dropped-block count gets one timestamped line. Enqueue() stamps the drop
    // itself, so the time is right even if the UI was busy when it happened.
    private void LogNewDrops()
    {
        foreach (Radio r in _radios)
        {
            int dropped = r.Engine.Dropped;
            if (dropped <= r.LoggedDrops)
            {
                continue;
            }
            int delta = dropped - r.LoggedDrops;
            r.LoggedDrops = dropped;
            DateTime when = r.Engine.LastDropUtc;
            double seconds = delta * 262144.0 / (r.Engine.SampleRate * 2.0);
            string at = when == DateTime.MinValue ? "" : $"; last drop at {when.ToLocalTime():HH:mm:ss}";
            LogRecovery($"{r.Label}: {delta} radio block(s) skipped ({seconds:0.0} s of IQ), total {dropped}{at}");
        }
    }

    private void LogFrameDiagnostics()
    {
        DateTime now = DateTime.Now;
        if (_nextFrameLog == DateTime.MinValue)
        {
            _nextFrameLog = now.AddSeconds(60);
            return;
        }
        if (now < _nextFrameLog)
        {
            return;
        }
        _nextFrameLog = now.AddSeconds(60);

        var lines = new List<string>();
        foreach (Radio r in _radios)
        {
            foreach (RadioEngine.Channel c in r.Engine.Channels)
            {
                c.Hub.TakeDiagnostics(out int frames, out long words, out int messages, out int damagedMessages, out int damagedFrames);
                if (frames == 0)
                {
                    continue;
                }
                double avg = (double)words / frames;
                lines.Add($"{now:yyyy-MM-dd HH:mm:ss}  {c.FrequencyHz / 1e6:0.0000} MHz  radio=#{r.Number}  frames={frames} avgWords={avg:0.0} badFrames={damagedFrames} msgs={messages} badMsgs={damagedMessages}");
            }
        }
        if (lines.Count == 0)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(_log.Folder);
            string path = Path.Combine(_log.Folder, "frame-log.txt");
            if (!File.Exists(path))
            {
                File.AppendAllText(path,
                    "# PagerView FLEX frame diagnostics. One line per active channel per minute.\r\n" +
                    "# frames = best FLEX frames; avgWords = average valid BCH words per frame; badFrames = frames containing a damaged message; msgs = decoded messages/fragments; badMsgs = those with errors.\r\n",
                    Encoding.UTF8);
            }
            File.AppendAllText(path, string.Join(Environment.NewLine, lines) + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception)
        {
        }
    }
}
