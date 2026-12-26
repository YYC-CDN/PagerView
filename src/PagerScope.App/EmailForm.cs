// Produced by MrBungle
// 2026-12-10

using PagerScope.Core;
using PagerView.Alerts;

namespace PagerScope.App;

// Favorites > Email alerts...: where alerts go. Which pages send one is the Email box on each rule.
public sealed class EmailForm : Form
{
    private readonly CheckBox _enabled = new() { Text = "Send email alerts for rules with the Email box ticked", AutoSize = true };
    private readonly TextBox _host = new() { Width = 220 };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Width = 80 };
    private readonly CheckBox _ssl = new() { Text = "Secure connection (STARTTLS)", AutoSize = true };
    private readonly TextBox _user = new() { Width = 260 };
    private readonly TextBox _password = new() { Width = 260, UseSystemPasswordChar = true };
    private readonly TextBox _from = new() { Width = 260 };
    private readonly TextBox _to = new() { Width = 360 };
    private readonly CheckBox _short = new() { Text = "Short message (160 characters) for text-message addresses like @tmomail.net", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(520, 0) };
    private readonly bool _hadPassword;

    public EmailSettings Result { get; }

    public EmailForm(EmailSettings current)
    {
        Result = current.Clone();
        Text = "Email alerts";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Font = new Font("Segoe UI", 9f);

        _enabled.Checked = current.Enabled;
        _host.Text = current.Host;
        _port.Value = Math.Clamp(current.Port, 1, 65535);
        _ssl.Checked = current.UseSsl;
        _user.Text = current.User;
        _hadPassword = current.ProtectedPassword.Length > 0;
        _password.PlaceholderText = _hadPassword ? "(saved - type to change)" : "";
        _from.Text = current.From;
        _to.Text = current.To;
        _short.Checked = current.ShortForTexts;

        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        int row = 0;
        void Add(string caption, Control c)
        {
            t.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 8, 3) }, 0, row);
            t.Controls.Add(c, 1, row++);
        }
        void Wide(Control c)
        {
            t.Controls.Add(c, 0, row);
            t.SetColumnSpan(c, 2);
            row++;
        }
        var help = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            Margin = new Padding(3, 0, 3, 8),
            Text = "Tick the Email box on the rules you want alerts for (Favorites > Edit favorites and ignore rules). " +
                   "Every different page gets its own alert; an exact repeat within 2 minutes is skipped, and at most 10 go out per minute.\n\n" +
                   "Gmail: server smtp.gmail.com, port 587, your Gmail address as user name, and an \"app password\" " +
                   "(Google account > Security > 2-Step Verification > App passwords), not your normal password.\n\n" +
                   "To get a text message, send to your carrier's email-to-text address (for example number@tmomail.net), " +
                   "if your carrier still offers one. Or just send to your own email: your phone's mail app will notify you.\n\n" +
                   "Alerts send page text off this PC. The password is stored encrypted for your Windows user only."
        };
        Wide(help);
        Wide(_enabled);
        var hostRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        hostRow.Controls.Add(_host);
        hostRow.Controls.Add(new Label { Text = "Port", AutoSize = true, Margin = new Padding(10, 7, 3, 3) });
        hostRow.Controls.Add(_port);
        Add("Mail server (SMTP):", hostRow);
        Add("", _ssl);
        Add("User name:", _user);
        Add("Password:", _password);
        Add("From address:", _from);
        Add("Send to:", _to);
        Wide(new Label { Text = "Several addresses: separate them with commas. From can stay empty (the user name is used).", AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(3, 0, 3, 6) });
        Wide(_short);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        var save = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.Cancel };
        var test = new Button { Text = "Send a test", AutoSize = true, MinimumSize = new Size(100, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        buttons.Controls.Add(test);
        Wide(buttons);
        Wide(_status);
        Controls.Add(t);
        AcceptButton = save;
        CancelButton = cancel;

        save.Click += (_, _) => Collect();
        test.Click += async (_, _) =>
        {
            Collect();
            if (!Result.Complete)
            {
                _status.Text = "Fill in the mail server, a user name or From address, and Send to.";
                return;
            }
            test.Enabled = false;
            _status.Text = "Sending a test...";
            try
            {
                var m = new PagerMessage { Capcode = 1234567, Type = PageType.Alpha, Text = "This is a PagerView test alert." };
                (string textTo, string mailTo) = EmailAlerts.SplitRecipients(Result);
                if (textTo.Length > 0)
                {
                    (string ss, string sb) = EmailAlerts.Compose(m, new FilterRule { Label = "Test" }, "", true, Result.TidyText);
                    await EmailAlerts.SendNowAsync(Result, ss, sb, textTo);
                }
                if (mailTo.Length > 0)
                {
                    (string subject, string body) = EmailAlerts.Compose(m, new FilterRule { Label = "Test" }, "", false, Result.TidyText);
                    await EmailAlerts.SendNowAsync(Result, subject, body, mailTo);
                }
                _status.Text = "The mail server accepted the test for " + Result.To.Trim() + ". It can take a minute to arrive. " +
                               "If an email-to-text address never shows up, the carrier dropped it: try your own email address too.";
                EmailAlerts.Log("TEST accepted by server for " + Result.To.Trim());
            }
            catch (Exception ex)
            {
                _status.Text = "Could not send: " + EmailAlerts.Describe(ex);
                EmailAlerts.Log("TEST FAILED for " + Result.To.Trim() + " -- " + EmailAlerts.Describe(ex));
            }
            finally
            {
                test.Enabled = true;
            }
        };
    }

    private void Collect()
    {
        Result.Enabled = _enabled.Checked;
        Result.Host = _host.Text.Trim();
        Result.Port = (int)_port.Value;
        Result.UseSsl = _ssl.Checked;
        Result.User = _user.Text.Trim();
        if (_password.Text.Length > 0 || !_hadPassword)
        {
            Result.Password = _password.Text;
        }
        Result.From = _from.Text.Trim();
        Result.To = _to.Text.Trim();
        Result.ShortForTexts = _short.Checked;
    }
}
