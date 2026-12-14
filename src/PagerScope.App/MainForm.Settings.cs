// Produced by MrBungle
// 2026-12-13

namespace PagerScope.App;

// File > Settings... (0.10.7, MrBungle 2026-12-13). BuildMenu registers the options here instead of on the menus;
// SettingsForm draws them. See SettingsForm.cs.
public sealed partial class MainForm
{
    private static readonly string[] SettingPages = { "General", "Radio", "Pages", "Display", "Alerts", "Backup" };

    private readonly List<(string Page, SettingItem Item)> _settingItems = new();

    // Shortcut keys of items that are no longer on a menu (the message font ones), so they keep working.
    private readonly Dictionary<Keys, Action> _settingShortcuts = new();

    private SettingsForm? _settingsForm;

    private void AddSetting(string page, SettingItem item, bool first = false)
    {
        if (first)
        {
            _settingItems.Insert(0, (page, item));
        }
        else
        {
            _settingItems.Add((page, item));
        }
    }

    private void ShowSettings(string? page)
    {
        if (_settingsForm is { IsDisposed: false })
        {
            if (page != null)
            {
                _settingsForm.ShowPage(page);
            }
            _settingsForm.Activate();
            return;
        }
        // Pages in a fixed order; inside a page, the order the options were added.
        List<(string Page, SettingItem Item)> items = _settingItems
            .Select((x, i) => (x, i))
            .OrderBy(t => Array.IndexOf(SettingPages, t.x.Page) is int p && p >= 0 ? p : SettingPages.Length)
            .ThenBy(t => t.i)
            .Select(t => t.x)
            .ToList();
        _settingsForm = new SettingsForm(items, _theme, _touch, page);
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_settingShortcuts.TryGetValue(keyData, out Action? run))
        {
            run();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
