// Produced by MrBungle
// 2026-12-10

namespace PagerScope.App;

// Menu behaviour MrBungle asked for: clicking a tick-box option keeps the menu open so the change can be
// seen (and several can be flipped in a row). An open menu closes when the mouse has been inside it
// and then stays outside the menu for a moment, or on a click elsewhere / Esc as usual.
// Options that open a window still close the menu straight away.
public static class StickyMenus
{
    private const int LeaveDelayMs = 600;

    public static void Attach(MenuStrip strip)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        bool wasInside = false;
        DateTime outsideSince = DateTime.MaxValue;

        timer.Tick += (_, _) =>
        {
            List<ToolStripDropDown> open = OpenDropDowns(strip.Items).ToList();
            if (open.Count == 0)
            {
                timer.Stop();
                return;
            }
            Point p = Cursor.Position;
            bool inside = open.Any(d => d.Bounds.Contains(p)) || strip.RectangleToScreen(strip.ClientRectangle).Contains(p);
            if (inside)
            {
                wasInside = true;
                outsideSince = DateTime.MaxValue;
                return;
            }
            if (!wasInside)
            {
                return; // opened with the keyboard, or the mouse has not reached it yet
            }
            if (outsideSince == DateTime.MaxValue)
            {
                outsideSince = DateTime.Now;
            }
            else if ((DateTime.Now - outsideSince).TotalMilliseconds >= LeaveDelayMs)
            {
                timer.Stop();
                foreach (ToolStripMenuItem top in strip.Items.OfType<ToolStripMenuItem>())
                {
                    top.HideDropDown();
                }
            }
        };

        foreach (ToolStripMenuItem top in strip.Items.OfType<ToolStripMenuItem>())
        {
            top.DropDownOpened += (_, _) =>
            {
                wasInside = false;
                outsideSince = DateTime.MaxValue;
                timer.Start();
            };
            Hook(top);
        }
    }

    // Shared by every level, so a tick-box in a sub-menu keeps its parent menus open too.
    private static ToolStripItem? _clicked;

    private static void Hook(ToolStripMenuItem parent)
    {
        parent.DropDown.ItemClicked += (_, e) => _clicked = e.ClickedItem;
        parent.DropDown.Closing += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && _clicked is ToolStripMenuItem { CheckOnClick: true, Enabled: true })
            {
                e.Cancel = true;
            }
        };
        parent.DropDown.Closed += (_, _) => _clicked = null;
        parent.DropDown.Opened += (_, _) => _clicked = null;
        foreach (ToolStripMenuItem child in parent.DropDownItems.OfType<ToolStripMenuItem>().Where(c => c.HasDropDownItems))
        {
            Hook(child);
        }
    }

    private static IEnumerable<ToolStripDropDown> OpenDropDowns(ToolStripItemCollection items)
    {
        foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>())
        {
            if (item.HasDropDownItems && item.DropDown.Visible)
            {
                yield return item.DropDown;
                foreach (ToolStripDropDown d in OpenDropDowns(item.DropDownItems))
                {
                    yield return d;
                }
            }
        }
    }
}
