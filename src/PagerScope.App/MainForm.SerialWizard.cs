// Produced by MrBungle
// 2026-12-11

using System.Diagnostics;

namespace PagerScope.App;

// Radio > Dongles... > Change serial...: a step-by-step guide (MrBungle, 2026-12-11: "walk the user through all
// this ... automate it as much as possible"). It stops PagerView if it is listening, checks no other program
// holds a dongle, writes and verifies the new serial, watches for the unplug / replug, and starts again.
public sealed partial class MainForm
{
    // Programs that commonly keep an RTL-SDR open.
    private static readonly (string Process, string Name)[] SdrPrograms =
    {
        ("SDRSharp", "SDR#"), ("SDRSharp.x86", "SDR#"), ("sdrangel", "SDRangel"), ("SDRuno", "SDRuno"),
        ("HDSDR", "HDSDR"), ("rtl_tcp", "rtl_tcp"), ("rtl_fm", "rtl_fm"), ("rtl_test", "rtl_test"),
        ("rtl_433", "rtl_433"), ("OnAir", "OnAir"), ("gqrx", "Gqrx"), ("CubicSDR", "CubicSDR"), ("dsdplus", "DSD+")
    };

    private static List<string> OtherSdrProgramsRunning()
    {
        var names = new List<string>();
        foreach (var (process, name) in SdrPrograms)
        {
            try
            {
                Process[] found = Process.GetProcessesByName(process);
                if (found.Length > 0 && !names.Contains(name))
                {
                    names.Add(name);
                }
                foreach (Process p in found)
                {
                    p.Dispose();
                }
            }
            catch (Exception)
            {
            }
        }
        return names;
    }

    private void RunSerialWizard(int? preselect = null)
    {
        bool wasRunning = _running;
        if (_running)
        {
            if (MessageBox.Show(this,
                    "PagerView has to stop listening while it changes a dongle's serial number.\n\n" +
                    "It will offer to start again when you're done.",
                    "Change a dongle's serial number", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            {
                return;
            }
            ToggleRunning();
        }

        using var form = new Form
        {
            Text = "Change a dongle's serial number",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            Size = new Size(620, 440),
            MinimumSize = new Size(560, 400),
            Font = new Font("Segoe UI", 9.5f),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false
        };
        var heading = new Label { Dock = DockStyle.Top, Height = 40, Padding = new Padding(14, 12, 14, 0), Font = new Font("Segoe UI", 12f, FontStyle.Bold), UseMnemonic = false };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 6, 16, 6), AutoScroll = true };
        var nav = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        var cancel = new Button { Text = "Cancel", Width = 90 };
        var next = new Button { Text = "Next >", Width = 110 };
        var back = new Button { Text = "< Back", Width = 90 };
        nav.Controls.Add(cancel);
        nav.Controls.Add(next);
        nav.Controls.Add(back);
        form.Controls.Add(body);
        form.Controls.Add(nav);
        form.Controls.Add(heading);
        form.AcceptButton = next;
        cancel.Click += (_, _) => form.Close();

        Label Text(string text, int height = 0)
        {
            var l = new Label { Dock = DockStyle.Top, AutoSize = height == 0, MaximumSize = new Size(560, 0), UseMnemonic = false, Text = text, Padding = new Padding(0, 4, 0, 6) };
            if (height > 0)
            {
                l.AutoSize = false;
                l.Height = height;
            }
            return l;
        }

        // Grows the window to fit the page's text (MrBungle, 2026-12-12: the "came back with the old number" text
        // was cut off), up to most of the screen; past that the page scrolls. Stays centred.
        void Fit()
        {
            int needed = body.Padding.Vertical;
            foreach (Control c in body.Controls)
            {
                if (c.Visible)
                {
                    needed += c.Height + c.Margin.Vertical;
                }
            }
            int extra = needed - body.ClientSize.Height;
            if (extra <= 0)
            {
                return;
            }
            Rectangle area = Screen.FromControl(form).WorkingArea;
            int height = Math.Min(form.Height + extra + 8, (int)(area.Height * 0.9));
            if (height > form.Height)
            {
                form.Height = height;
                form.Top = area.Top + (area.Height - form.Height) / 2;
            }
        }

        // Shared state.
        int page = 0;
        int chosen = -1;
        string oldSerial = "", newSerial = "", chosenLabel = "", backupPath = "";
        bool done = false;
        var replugTimer = new System.Windows.Forms.Timer { Interval = 800 };
        int replugStage = 0;
        int countBefore = 0;
        int backWithOldNumber = 0;
        bool ignoresEeprom = false;

        void Show(int p)
        {
            page = p;
            replugTimer.Stop();
            body.Controls.Clear();
            back.Visible = p is 1 or 2;
            next.Enabled = true;
            next.Text = "Next >";
            cancel.Text = "Cancel";
            switch (p)
            {
                case 0: PageCheck(); break;
                case 1: PagePick(); break;
                case 2: PageSerial(); break;
                case 3: PageWrite(); break;
                case 4: PageReplug(); break;
                case 5: PageDone(); break;
            }
            _theme.Apply(form);
            Fit();
        }

        // Step 1: nothing may be using the dongles.
        void PageCheck()
        {
            heading.Text = "Step 1 of 5: Make sure no program is using the dongles";
            var lines = new List<Label>();
            List<string> others = OtherSdrProgramsRunning();
            var devices = RtlSdr.Devices();
            int busy = devices.Count(d => !d.Ok);
            bool ok = !_running && busy == 0 && devices.Count > 0;
            var status = new System.Text.StringBuilder();
            status.AppendLine(_running ? "✗ PagerView is still listening." : "✓ PagerView is stopped.");
            if (devices.Count == 0)
            {
                status.AppendLine("✗ No RTL-SDR dongle is plugged in. Plug them in, then press Check again.");
            }
            else if (busy > 0)
            {
                status.AppendLine($"✗ {busy} dongle{(busy == 1 ? " is" : "s are")} being used by another program.");
            }
            else
            {
                status.AppendLine($"✓ {devices.Count} dongle{(devices.Count == 1 ? "" : "s")} found, none in use.");
            }
            if (others.Count > 0)
            {
                status.AppendLine((busy > 0 ? "✗ " : "• ") + "Open now: " + string.Join(", ", others) + (busy > 0 ? ". Close it, then press Check again." : " (not holding a dongle, so that's fine)."));
            }
            // Dock-top controls stack with the last one added at the top, so they are added bottom-up.
            var check = new Button { Text = "Check again", AutoSize = true, Dock = DockStyle.Top };
            check.Click += (_, _) => Show(0);
            body.Controls.Add(check);
            body.Controls.Add(Text(status.ToString()));
            body.Controls.Add(Text(
                "A serial number lets PagerView (and SDR#, OnAir and others) tell your dongles apart, so each one keeps " +
                "its own frequencies, gain and PPM even after you unplug them. Many dongles leave the factory with the " +
                "same number, 00000001.\n\nWhile the number is written, nothing else may be using the dongle."));
            next.Enabled = ok;
        }

        // Step 2: which dongle.
        ListBox? pick = null;
        List<(int Index, string Label, string Serial, bool Ok)> found = new();

        void PagePick()
        {
            heading.Text = "Step 2 of 5: Pick the dongle to change";
            found = RtlSdr.Devices();
            var dupes = found.Where(d => d.Serial.Length > 0).GroupBy(d => d.Serial).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            pick = new ListBox { Dock = DockStyle.Top, Height = 130, IntegralHeight = false, Font = new Font("Consolas", 10.5f) };
            foreach (var d in found)
            {
                pick.Items.Add($"#{d.Index + 1}  SN {d.Serial,-10} {d.Label.Replace($" (#{d.Index + 1})", "")}" + (dupes.Contains(d.Serial) ? "   <- same serial as another" : ""));
            }
            int initial = preselect is int pi && pi < found.Count ? pi : found.FindIndex(d => dupes.Contains(d.Serial));
            pick.SelectedIndex = found.Count == 0 ? -1 : Math.Max(0, chosen >= 0 ? chosen : initial);
            var refresh = new Button { Text = "Refresh list", AutoSize = true, Dock = DockStyle.Top };
            refresh.Click += (_, _) => Show(1);
            body.Controls.Add(Text(
                "Not sure which is which? Unplug one dongle and press Refresh list: the one that disappears is the one you " +
                "unplugged. Then plug it back in and press Refresh list again."));
            body.Controls.Add(refresh);
            body.Controls.Add(pick);
            body.Controls.Add(Text(dupes.Count > 0
                ? "The dongles marked with an arrow share a serial number. Change one of them (any one is fine)."
                : "Every dongle already has its own serial number, so you don't need to change any. You still can if you like."));
            next.Enabled = found.Count > 0;
        }

        // Step 3: the new number.
        TextBox? box = null;
        Label? verdict = null;

        bool Valid(string s, out string why)
        {
            why = "";
            if (s.Length != oldSerial.Length)
            {
                why = $"It must be exactly {oldSerial.Length} characters (now {s.Length}).";
            }
            else if (!s.All(char.IsAsciiLetterOrDigit))
            {
                why = "Use only letters and digits.";
            }
            else if (s == oldSerial)
            {
                why = "That is the number it has now.";
            }
            else if (found.Any(d => d.Index != chosen && d.Serial == s))
            {
                why = "Another dongle already has that number.";
            }
            return why.Length == 0;
        }

        void PageSerial()
        {
            heading.Text = "Step 3 of 5: Choose the new serial number";
            var d = found[chosen];
            oldSerial = d.Serial;
            chosenLabel = d.Label;
            var taken = found.Where(x => x.Index != chosen).Select(x => x.Serial).ToHashSet();
            string suggestion = oldSerial;
            for (int n = 2; n < 10000 && (taken.Contains(suggestion) || suggestion == oldSerial); n++)
            {
                string digits = (n * 111).ToString();
                suggestion = digits.Length >= oldSerial.Length ? digits[^oldSerial.Length..] : digits.PadLeft(oldSerial.Length, '0');
            }
            box = new TextBox { Dock = DockStyle.Top, Font = new Font("Consolas", 14f), Text = newSerial.Length > 0 ? newSerial : suggestion, MaxLength = oldSerial.Length };
            verdict = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 0), UseMnemonic = false };
            void Recheck()
            {
                bool good = Valid(box.Text.Trim(), out string why);
                verdict.Text = good ? "✓ Looks good." : "✗ " + why;
                verdict.ForeColor = good ? Color.FromArgb(40, 150, 70) : Color.OrangeRed;
                next.Enabled = good;
            }
            box.TextChanged += (_, _) => Recheck();
            body.Controls.Add(Text(
                "Before anything is written, PagerView saves a copy of the dongle's EEPROM (its small settings memory) to " +
                $"{_settings.LogFolder}. Only the serial number is changed; everything else stays exactly as it is."));
            body.Controls.Add(verdict);
            body.Controls.Add(box);
            body.Controls.Add(Text($"Dongle #{d.Index + 1}, {d.Label.Replace($" (#{d.Index + 1})", "")}, now has serial {oldSerial}.\n\n" +
                                   $"Type its new number: {oldSerial.Length} letters or digits, different from your other dongles. " +
                                   "We suggest one that's easy to write on a label."));
            next.Text = "Write it";
            Recheck();
            form.BeginInvoke(() => { box.Focus(); box.SelectAll(); });
        }

        // Step 4: write and verify.
        async void PageWrite()
        {
            heading.Text = "Step 4 of 5: Writing the new serial number";
            var label = Text("Writing... keep the dongle plugged in. This takes a few seconds.");
            body.Controls.Add(label);
            next.Enabled = false;
            back.Visible = false;
            cancel.Enabled = false;
            backupPath = Path.Combine(_settings.LogFolder, $"eeprom-backup-{oldSerial}-{DateTime.Now:yyyyMMdd-HHmmss}.bin");
            int index = found[chosen].Index;
            string serial = newSerial;
            string? error = null;
            try
            {
                await Task.Run(() => RtlSdr.ChangeSerial(index, serial, backupPath));
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            cancel.Enabled = true;
            if (form.IsDisposed)
            {
                return;
            }
            if (error != null)
            {
                label.Text = "✗ The serial number was not changed.\n\n" + error +
                             "\n\nCheck nothing else is using the dongle, then press Back to try again.";
                label.ForeColor = Color.OrangeRed;
                back.Visible = true;
                back.Tag = "retry";
                return;
            }
            done = true;
            DeviceCache.Clear();
            // This dongle's gain / PPM / Bias-T follow it to its new number.
            DongleSetting? s = _settings.Dongles.FirstOrDefault(x => x.Key == "sn:" + oldSerial)
                               ?? _settings.Dongles.FirstOrDefault(x => x.Key.StartsWith($"pos:{index}:", StringComparison.Ordinal));
            if (s != null)
            {
                s.Key = "sn:" + serial;
            }
            _settings.Save();
            Show(4);
        }

        // Step 5: unplug and replug, watched live.
        Label? live = null;

        void PageReplug()
        {
            heading.Text = "Step 5 of 5: Unplug the dongle and plug it back in";
            back.Visible = false;
            live = new Label { Dock = DockStyle.Top, AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Padding = new Padding(0, 10, 0, 10), UseMnemonic = false };
            body.Controls.Add(Text($"A copy of the old EEPROM is saved in:\n{backupPath}"));
            body.Controls.Add(live);
            body.Controls.Add(Text($"✓ Serial {newSerial} was written and checked.\n\n" +
                                   "Windows only reads the new number when the dongle is plugged in, so: unplug it now, wait a " +
                                   "second, and plug it back into the same USB port. PagerView will spot it by itself."));
            // "Next >", not "Skip" (MrBungle, 2026-12-12: Skip was confusing). The new number is already written.
            next.Text = "Next >";
            replugStage = 0;
            backWithOldNumber = 0;
            countBefore = RtlSdr.Devices().Count;
            live.Text = "Waiting for you to unplug the dongle...";
            replugTimer.Start();
        }

        replugTimer.Tick += (_, _) =>
        {
            if (live == null || form.IsDisposed)
            {
                return;
            }
            List<(int Index, string Label, string Serial, bool Ok)> now;
            try
            {
                now = RtlSdr.Devices();
            }
            catch (Exception)
            {
                return;
            }
            if (now.Any(d => d.Serial == newSerial))
            {
                replugTimer.Stop();
                live.Text = $"✓ Found it: the dongle now reports serial {newSerial}.";
                live.ForeColor = Color.FromArgb(40, 150, 70);
                next.Text = "Next >";
                return;
            }
            if (replugStage == 0 && now.Count < countBefore)
            {
                replugStage = 1;
                live.Text = "Unplugged. Now plug it back in...";
            }
            else if (replugStage == 1 && now.Count >= countBefore)
            {
                live.Text = "Plugged in, waiting for Windows to finish setting it up...";
                // Back, but still showing the old number after a few seconds: this dongle starts up with the
                // chip's built-in defaults (Realtek / RTL2838UHIDIR / 00000001) and never reads its EEPROM.
                if (now.Any(d => d.Serial == oldSerial) && ++backWithOldNumber >= 6)
                {
                    replugTimer.Stop();
                    ignoresEeprom = true;
                    live.ForeColor = Color.FromArgb(200, 120, 0);
                    live.Text = $"This dongle came back as {oldSerial}, not {newSerial}.";
                    body.Controls.Add(Text(
                        $"The new number IS saved in its memory chip (it was read back and checked), but this dongle starts up " +
                        "with the Realtek chip's built-in settings and never reads that memory. Some dongles do this, even genuine " +
                        "ones. First try a full power-off: unplug it for 10 seconds, or plug it into a different USB port. " +
                        "If it still shows the old number, no program can change it on this dongle.\n\n" +
                        "That's OK: as long as no other dongle uses the same number, PagerView tells them apart fine. If two " +
                        "do, PagerView tells them apart by USB port instead - keep each one in the same port."));
                    // Dock=Top: higher index sits higher, so 1 puts it just under the live line, above the backup path.
                    body.Controls.SetChildIndex(body.Controls[^1], 1);
                    _theme.Apply(form);
                    Fit();
                }
            }
        };

        // Done.
        CheckBox? restart = null;

        void PageDone()
        {
            if (ignoresEeprom)
            {
                done = false;
            }
            heading.Text = done ? "All done" : "Finished";
            restart = new CheckBox { Text = "Start listening again now", Checked = wasRunning, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 10, 0, 0) };
            body.Controls.Add(restart);
            body.Controls.Add(Text(done
                ? $"Dongle serial changed from {oldSerial} to {newSerial}. PagerView keeps its gain, PPM and Bias-T settings.\n\n" +
                  "Tip: write the new number on a label on the dongle. Other programs (SDR#, OnAir, rtl_tcp...) will see the new number too."
                : ignoresEeprom
                    ? $"This dongle keeps reporting {oldSerial}: it doesn't read its memory chip at start-up, so its number can't be changed."
                    : "Nothing was changed."));
            next.Text = "Finish";
            cancel.Visible = false;
        }

        next.Click += (_, _) =>
        {
            switch (page)
            {
                case 0:
                    Show(1);
                    break;
                case 1:
                    if (pick?.SelectedIndex is int i && i >= 0 && i < found.Count)
                    {
                        if (found[i].Serial.Length == 0)
                        {
                            MessageBox.Show(form, "PagerView can't read this dongle's serial number. Check nothing else is using it, then press Refresh list.", form.Text);
                            return;
                        }
                        chosen = i;
                        Show(2);
                    }
                    break;
                case 2:
                    newSerial = box!.Text.Trim();
                    if (MessageBox.Show(form, $"Write serial {newSerial} to dongle #{found[chosen].Index + 1} (now {oldSerial})?", form.Text,
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                    {
                        Show(3);
                    }
                    break;
                case 4:
                    Show(5);
                    break;
                case 5:
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                    break;
            }
        };
        back.Click += (_, _) =>
        {
            if (back.Tag as string == "retry")
            {
                back.Tag = null;
                Show(2);
                return;
            }
            Show(Math.Max(0, page - 1));
        };
        form.FormClosed += (_, _) => replugTimer.Dispose();

        Show(0);
        form.ShowDialog(this);
        DeviceCache.Clear();
        RefreshSdrDevices();
        BuildInputMenu();
        bool startAgain = restart?.Checked ?? false;
        if (!done && wasRunning)
        {
            // Cancelled part way: go back to listening, as before.
            startAgain = true;
        }
        if (startAgain && !_running)
        {
            ToggleRunning();
        }
    }
}
