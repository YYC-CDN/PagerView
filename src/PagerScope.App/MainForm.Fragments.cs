// Produced by MrBungle
// 2026-12-27

using PagerScope.Core;

namespace PagerScope.App;

// A page that timed out and was shown incomplete can get its missing tail much later. FragmentJoiner
// sends that tail as an update with the same PageId. Replace the row already on screen rather than
// adding a second "[...]" page, and judge the rules again on the whole text (MrBungle, 2026-12-27).
public sealed partial class MainForm
{
    private bool ApplyFragmentUpdate(PagerMessage m)
    {
        int index = -1;
        for (int i = _all.Count - 1; i >= 0; i--)
        {
            if (_all[i].Message.PageId == m.PageId)
            {
                index = i;
                break;
            }
        }
        if (index < 0)
        {
            return false;
        }
        Entry old = _all[index];
        FilterResult result = _filters.Evaluate(m, _settings.UseIgnoreRules);
        string? hidden = null;
        if (result.Rejected)
        {
            FilterRule rule = result.RejectRule!;
            hidden = rule.Kind == FilterKind.Text ? $"ignore rule text \"{rule.Text}\"" : $"ignore rule capcode {rule.Capcode}";
        }
        else if (!result.Favorite && _hideTests.Checked && Housekeeping.LooksLikeTest(m.Text))
        {
            hidden = "test/keep-alive";
        }
        else if (!result.Favorite && _hideUnreadable.Checked && (m.Type == PageType.Binary || Readability.LooksUnreadable(m.Text)))
        {
            hidden = "unreadable";
        }
        var entry = new Entry(m, hidden == null ? result.FavoriteRule : null, hidden);
        entry.Others.AddRange(old.Others);
        _all[index] = entry;
        if (result.Rejected || result.Favorite)
        {
            _filtersDirty = true;
        }
        // The log keeps one row per PageId: when read, this later row replaces the incomplete preview.
        if (_logToFile.Checked)
        {
            _log.Write(m, result.Label);
        }
        // Email once, either when the page first becomes a favorite or when a favorite that was hidden
        // (damaged) becomes showable. A warning sent for the incomplete preview is not sent again.
        if (hidden == null && result.FavoriteRule is FilterRule notifyRule && notifyRule.Notify && Passes(entry)
            && (!ReferenceEquals(old.Favorite, notifyRule) || !Passes(old)))
        {
            if (_alerts == null)
            {
                PagerView.Alerts.EmailAlerts.LogFolder = _log.Folder;
                _alerts = new PagerView.Alerts.EmailAlerts(() => _settings.Email);
            }
            _alerts.Notify(m, notifyRule, m.FrequencyHz > 0 ? ReportFreqName(m.FrequencyHz) : "");
        }
        bool wasShownFavorite = old.InFavPane && Passes(old);
        bool isShownFavorite = entry.InFavPane && Passes(entry);
        if (isShownFavorite && !wasShownFavorite && _settings.BeepOnFavorite)
        {
            PlayFavoriteSound();
        }
        WriteDiag(m, hidden ?? "updated");
        RebuildGrid();
        return true;
    }
}
