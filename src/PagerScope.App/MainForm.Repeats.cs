// Produced by MrBungle
// 2026-12-27

using PagerScope.Core;

namespace PagerScope.App;

// Same-capcode duplicates: when a later retransmission is cleaner than the copy already stored,
// replace that copy on screen and in the log instead of hiding it as a repeat (MrBungle, 2026-12-27).
public sealed partial class MainForm
{
    private static bool IsCleaner(PagerMessage candidate, PagerMessage existing)
    {
        if (!existing.HasErrors)
        {
            return false;
        }
        if (!candidate.HasErrors)
        {
            return true;
        }
        int a = BrokenMarkers(candidate.Text), b = BrokenMarkers(existing.Text);
        if (a != b)
        {
            return a < b;
        }
        return candidate.CorrectedBits + candidate.RepairedWords < existing.CorrectedBits + existing.RepairedWords;
    }

    private static int BrokenMarkers(string text)
    {
        int n = 0, at = 0;
        while ((at = text.IndexOf("???", at, StringComparison.Ordinal)) >= 0)
        {
            n++;
            at += 3;
        }
        return n;
    }

    private bool TryReplaceRepeat(PagerMessage m, PagerMessage previous, int recentIndex)
    {
        int index = -1;
        for (int i = _all.Count - 1; i >= 0; i--)
        {
            PagerMessage old = _all[i].Message;
            if (ReferenceEquals(old, previous) || (previous.PageId > 0 && old.PageId == previous.PageId))
            {
                index = i;
                break;
            }
        }
        if (index < 0 || _all[index].Message.PageId <= 0)
        {
            return false;
        }
        Entry oldEntry = _all[index];
        // Reuse the original row's time and PageId, so the log's preview/update rule treats this as the
        // same page (the newer row wins) and the page does not jump to the top or appear twice.
        PagerMessage fixedMessage = new()
        {
            Time = oldEntry.Message.Time,
            Protocol = m.Protocol,
            Capcode = m.Capcode,
            Type = m.Type,
            Function = m.Function,
            Text = m.Text,
            CorrectedBits = m.CorrectedBits,
            RepairedWords = m.RepairedWords,
            HasErrors = m.HasErrors,
            Detail = m.Detail,
            Fragment = m.Fragment,
            MoreFollows = m.MoreFollows,
            LongAddress = m.LongAddress,
            FrequencyHz = m.FrequencyHz,
            PageId = oldEntry.Message.PageId,
            IsPreview = false,
            IsUpdate = true,
        };
        FilterResult result = _filters.Evaluate(fixedMessage, _settings.UseIgnoreRules, countHit: false);
        string? hidden = null;
        if (result.Rejected)
        {
            FilterRule rule = result.RejectRule!;
            hidden = rule.Kind == FilterKind.Text ? $"ignore rule text \"{rule.Text}\"" : $"ignore rule capcode {rule.Capcode}";
        }
        else if (!result.Favorite && _hideTests.Checked && Housekeeping.LooksLikeTest(fixedMessage.Text))
        {
            hidden = "test/keep-alive";
        }
        else if (!result.Favorite && _hideUnreadable.Checked && (fixedMessage.Type == PageType.Binary || Readability.LooksUnreadable(fixedMessage.Text)))
        {
            hidden = "unreadable";
        }
        var entry = new Entry(fixedMessage, hidden == null ? result.FavoriteRule : null, hidden);
        entry.Others.AddRange(oldEntry.Others);
        _all[index] = entry;
        if (result.Rejected || result.Favorite)
        {
            _filtersDirty = true;
        }
        // Same PageId as the row already logged: readers keep the last row for an id, so the cleaner text wins.
        if (_logToFile.Checked)
        {
            _log.Write(fixedMessage, result.Label);
        }
        if (recentIndex >= 0 && recentIndex < _recent.Count)
        {
            _recent[recentIndex] = fixedMessage;
        }
        WriteDiag(fixedMessage, hidden ?? "cleaner copy");
        RebuildGrid();
        return true;
    }
}
