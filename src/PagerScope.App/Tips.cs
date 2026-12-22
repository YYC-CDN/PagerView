// Produced by MrBungle
// 2026-12-21

namespace PagerScope.App;

// Tooltips that pop up the moment the mouse is over a control (MrBungle, 2026-12-21: the Windows tooltip waits
// for the mouse to stop and then a delay, so a quick mouse never saw them). Shown by hand on MouseEnter, under
// the control, and hidden on MouseLeave.
public static class Tips
{
    public static InstantTips Fast() => new();
}

public sealed class InstantTips
{
    private readonly ToolTip _tip = new() { ShowAlways = true, UseAnimation = false, UseFading = false };
    private readonly Dictionary<Control, string> _texts = new();

    public void SetToolTip(Control control, string text)
    {
        bool first = !_texts.ContainsKey(control);
        _texts[control] = text;
        if (!first)
        {
            return;
        }
        control.MouseEnter += (_, _) => Show(control);
        control.MouseLeave += (_, _) => Hide(control);
        control.MouseDown += (_, _) => Hide(control);
        control.Disposed += (_, _) => _texts.Remove(control);
        // A combo box's typing area is a child window: hovering it counts too.
        foreach (Control child in control.Controls)
        {
            child.MouseEnter += (_, _) => Show(control);
            child.MouseLeave += (_, _) => Hide(control);
        }
    }

    private void Show(Control control)
    {
        if (!_texts.TryGetValue(control, out string? text) || text.Length == 0 || control.FindForm() is not Form form || !form.ContainsFocus && !form.Visible)
        {
            return;
        }
        _tip.Show(text, control, 0, control.Height + 2, 30000);
    }

    private void Hide(Control control)
    {
        // Still over the control (moved onto a child)? Keep it up.
        if (control.ClientRectangle.Contains(control.PointToClient(Cursor.Position)))
        {
            return;
        }
        _tip.Hide(control);
    }
}
