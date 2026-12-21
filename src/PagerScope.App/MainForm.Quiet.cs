// Produced by MrBungle
// 2026-12-20

namespace PagerScope.App;

// "Nothing decoded" warning (0.10.10): a dead antenna, LNA or cable still gives the dongle noise, so the samples look
// alive and receiver recovery can't tell. If nothing at all is decoded (hidden pages count) for QuietWarnMinutes while
// listening, the status bar says so, dongle-log.txt notes it, and an email/text alert can go out. When pages come
// back, that is noted too.
public sealed partial class MainForm
{
    private DateTime _quietSinceUtc = DateTime.UtcNow;
    private bool _quietWasRunning;
    private bool _quietWarned;
    private bool _quietEmailed;
    private DateTime _quietShownUtc;

    private string QuietText(int minutes) =>
        $"Nothing decoded for {QuietSpan(minutes)}. Check the antenna, LNA and cables (a dead antenna still looks like a working dongle).";

    private static string QuietSpan(int minutes) =>
        minutes % 60 == 0 ? (minutes == 60 ? "an hour" : $"{minutes / 60} hours") : $"{minutes} minutes";

    // Called for every page that comes in, hidden or not.
    private void QuietPageArrived()
    {
        _quietSinceUtc = DateTime.UtcNow;
        if (!_quietWarned)
        {
            return;
        }
        _quietWarned = false;
        _statusText.Text = $"Pages are coming in again ({DateTime.Now:HH:mm}).";
        LogRecovery("Pages are coming in again.");
        if (_quietEmailed)
        {
            _quietEmailed = false;
            SendQuietAlert("PagerView: decoding again", $"PagerView is decoding pages again ({DateTime.Now:yyyy-MM-dd HH:mm}).");
        }
    }

    // Called from the main timer.
    private void CheckQuiet()
    {
        DateTime now = DateTime.UtcNow;
        if (_running && !_quietWasRunning)
        {
            _quietSinceUtc = now;
        }
        _quietWasRunning = _running;
        int minutes = _settings.QuietWarnMinutes;
        if (!_running || minutes <= 0)
        {
            _quietWarned = false;
            return;
        }
        if (!_quietWarned)
        {
            if ((now - _quietSinceUtc).TotalMinutes < minutes)
            {
                return;
            }
            _quietWarned = true;
            _quietShownUtc = now;
            _statusText.Text = QuietText(minutes);
            LogRecovery($"Nothing decoded for {QuietSpan(minutes)}.");
            if (_settings.QuietWarnEmail)
            {
                _quietEmailed = true;
                SendQuietAlert("PagerView: nothing decoded",
                    $"PagerView hasn't decoded anything for {QuietSpan(minutes)} (since {_quietSinceUtc.ToLocalTime():HH:mm}). Check the antenna, LNA and cables.");
            }
            return;
        }
        // Other messages can take over the status bar; put the warning back once a minute while it lasts.
        if ((now - _quietShownUtc).TotalSeconds >= 60)
        {
            _quietShownUtc = now;
            _statusText.Text = QuietText((int)(now - _quietSinceUtc).TotalMinutes / 5 * 5);
        }
    }

    private void SendQuietAlert(string subject, string body)
    {
        if (_alerts == null)
        {
            PagerView.Alerts.EmailAlerts.LogFolder = _log.Folder;
            _alerts = new PagerView.Alerts.EmailAlerts(() => _settings.Email);
        }
        _alerts.NotifyText(subject, body);
    }
}
