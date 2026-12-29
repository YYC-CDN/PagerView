// Produced by MrBungle
// 2026-12-28

namespace PagerScope.App;

// Help > Getting started... in a themed, resizable window, using the same UI font as the main window.
internal sealed class GettingStartedForm : Form
{
    public GettingStartedForm(string text, Theme theme, Font uiFont)
    {
        Text = "Getting started with PagerView";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        Font = uiFont;
        ClientSize = new Size(760, 600);
        MinimumSize = new Size(500, 320);
        ShowInTaskbar = false;
        MinimizeBox = false;

        var body = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            Font = uiFont,
            Text = text.Replace("\n", "\r\n"),
            HideSelection = false,
        };
        var bodyPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14), BackColor = theme.Back };
        bodyPanel.Controls.Add(body);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(10, 6, 10, 10),
            BackColor = theme.Back,
        };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(close);

        Controls.Add(bodyPanel);
        Controls.Add(buttons);
        AcceptButton = close;
        CancelButton = close;
        theme.Apply(this);
        Shown += (_, _) => { body.SelectionLength = 0; body.Focus(); };
    }
}
