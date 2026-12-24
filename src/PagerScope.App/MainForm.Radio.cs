// Produced by MrBungle
// 2026-12-10

using System.Collections.Concurrent;
using System.Globalization;
using PagerScope.Core;

namespace PagerScope.App;

// The RTL-SDR side of the main window: the radio strip (gain, Bias-T, PPM, waterfall floor and range),
// the waterfall, and running the dongle with one FLEX decoder per channel.
public sealed partial class MainForm
{
    private readonly List<string> _sdrNames = new();
    private double _snrHold;
    private DateTime _snrHoldAt;
    private readonly WaterfallControl _waterfall = new() { Dock = DockStyle.Fill, ShowSpectrum = false };
    private readonly WaterfallControl _spectrumView = new() { Dock = DockStyle.Top, ShowWaterfall = false, Height = 80 };
    private readonly Splitter _spectrumSplitter = new() { Dock = DockStyle.Top, Height = 5 };
    private readonly FrequencyDisplay _freqDisplay = new() { Margin = new Padding(3, 2, 3, 4) };
    private readonly ComboBox _savedFreqs = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 118, Margin = new Padding(3, 2, 2, 2) };

    private WaterfallControl[] Views => new[] { _spectrumView, _waterfall };
    private readonly Panel _radioPanel = new() { Dock = DockStyle.Top };
    private readonly Splitter _radioSplitter = new() { Dock = DockStyle.Top, Height = 5 };
    private readonly CheckBox _showRadio = new() { Text = "Show the waterfall" };
    private readonly CheckBox _showFrequency = new() { Text = "Show frequency column" };
    private readonly CheckBox _showFreqName = new() { Text = "Show frequency name instead of MHz" };
    private readonly TrackBar _gainBar = new() { Width = 84, Minimum = 0, Maximum = 28, TickStyle = TickStyle.None, AutoSize = false, Height = 22, Margin = new Padding(0, 2, 0, 0) };
    private readonly Label _gainText = new() { AutoSize = true, Text = "Auto", Padding = new Padding(0, 5, 0, 0), MinimumSize = new Size(40, 0) };
    private readonly LevelMeter _adc = new() { Width = 220, Height = 22, Margin = new Padding(12, 5, 3, 3), Caption = "ADC" };
    private readonly CheckBox _autoGain = new() { Text = "Auto gain", AutoSize = true, Padding = new Padding(0, 2, 0, 0), Margin = new Padding(3, 1, 0, 1) };
    private readonly CheckBox _biasTee = new() { Text = "Bias-T power (for LNAs / active antennas)", AutoSize = true, Padding = new Padding(0, 2, 0, 0), Margin = new Padding(4, 1, 0, 1) };
    private readonly NumericUpDown _ppm = new() { Width = 44, Minimum = -200, Maximum = 200, Margin = new Padding(2, 2, 2, 2) };
    private readonly TrackBar _floorBar = new() { Width = 120, Minimum = -140, Maximum = -20, TickStyle = TickStyle.None, AutoSize = false, Height = 22, Margin = new Padding(0, 2, 0, 0) };
    private readonly TrackBar _rangeBar = new() { Width = 120, Minimum = 10, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false, Height = 22, Margin = new Padding(0, 2, 0, 0) };
    private readonly ToolStripStatusLabel _radioInfo = new() { TextAlign = ContentAlignment.MiddleRight };
    private readonly TrackBar _zoomBar = new() { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None };
    private readonly Label _zoomText = new() { AutoSize = true };
    private bool _syncingZoom;
    private int[] _gains = Array.Empty<int>();

    private bool UsingSdr => _settings.Source == "sdr";

    // SDR#-style layout: a narrow control column on the left (Source, Frequency, Display), then the spectrum
    // and the waterfall on the right with a draggable divider between them.
    private void BuildRadioPanel()
    {
        // SDR#-style: the frequency readout sits in the strip along the top of the window (see BuildFrequencyStrip);
        // the radio panel is the spectrum + waterfall, with a slim column of vertical sliders on the right.
        var sliders = new TableLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = Math.Clamp(_settings.SliderWidth, 150, 500),
            ColumnCount = 4,
            RowCount = 4,
            Padding = new Padding(2, 2, 4, 2),
            Font = new Font("Segoe UI", 7.5f)
        };
        for (int i = 0; i < 4; i++)
        {
            sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        }
        sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        sliders.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 4));
        VistaStyle.RegisterBand(sliders, toolbar: false);
        var tips = Tips.Fast();
        (string name, TrackBar bar, string tip)[] cols =
        {
            ("Gain", _gainBar, "RF gain. Click the value below to switch Auto gain on or off."),
            ("Zoom", _zoomBar, "Zoom the spectrum and waterfall around the tuned frequency."),
            ("Floor", _floorBar, "Waterfall floor (dB): raise it to hide more of the noise."),
            ("Range", _rangeBar, "Waterfall range (dB): lower it for more contrast.")
        };
        for (int i = 0; i < cols.Length; i++)
        {
            var title = new Label { Text = cols[i].name, AutoSize = false, Dock = DockStyle.Fill, Height = 16, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = false, Margin = new Padding(0, 0, 0, 1) };
            TrackBar bar = cols[i].bar;
            bar.Orientation = Orientation.Vertical;
            bar.AutoSize = false;
            bar.Width = 28;
            bar.Dock = DockStyle.Fill;
            bar.Margin = new Padding(4, 0, 4, 0);
            tips.SetToolTip(title, cols[i].tip);
            tips.SetToolTip(bar, cols[i].tip);
            sliders.Controls.Add(title, i, 0);
            sliders.Controls.Add(bar, i, 1);
        }
        _gainText.AutoSize = false;
        _gainText.Dock = DockStyle.Fill;
        _gainText.TextAlign = ContentAlignment.MiddleCenter;
        _gainText.Margin = new Padding(0);
        _gainText.Cursor = Cursors.Hand;
        _gainText.Padding = new Padding(0);
        _gainText.MinimumSize = Size.Empty;
        _gainText.Click += (_, _) => _autoGain.Checked = !_autoGain.Checked;
        tips.SetToolTip(_gainText, "Click to switch Auto gain on or off");
        sliders.Controls.Add(_gainText, 0, 2);
        sliders.SetColumnSpan(_gainText, 1);
        _zoomText.AutoSize = false;
        _zoomText.Dock = DockStyle.Fill;
        _zoomText.TextAlign = ContentAlignment.MiddleCenter;
        _zoomText.Margin = new Padding(0);
        sliders.Controls.Add(_zoomText, 1, 2);
        // The ADC bar moved to the top strip, right of the signal bar (MrBungle, 2026-12-11).
        // ValueChanged (not Scroll) so dragging, clicking the track, arrow keys and the wheel all zoom both ways.
        _zoomBar.ValueChanged += (_, _) =>
        {
            if (!_settingZoomBar)
            {
                ApplyZoomBar();
            }
        };
        _waterfall.ViewChanged += (_, _) => SyncZoomBar();

        var display = new Panel { Dock = DockStyle.Fill };
        _spectrumView.Height = Math.Clamp(_settings.SpectrumHeight, 30, 400);
        display.Controls.Add(_waterfall);
        display.Controls.Add(_spectrumSplitter);
        display.Controls.Add(_spectrumView);
        _spectrumView.Resize += (_, _) => _settings.SpectrumHeight = _spectrumView.Height;
        _spectrumView.ViewChanged += _waterfall.FollowView;
        _waterfall.ViewChanged += _spectrumView.FollowView;

        _radioPanel.Height = Math.Clamp(_settings.RadioHeight, 120, 700);
        // Drag the divider to make the slider column wider or narrower.
        var sliderSplitter = new Splitter { Dock = DockStyle.Right, Width = 5, MinSize = 150, MinExtra = 200 };
        sliderSplitter.SplitterMoved += (_, _) => _settings.SliderWidth = sliders.Width;
        _radioPanel.Controls.Add(display);
        _radioPanel.Controls.Add(sliderSplitter);
        _radioPanel.Controls.Add(sliders);
        _radioPanel.Visible = _showRadio.Checked && UsingSdr;
        _radioSplitter.Visible = _radioPanel.Visible;
        _radioPanel.Resize += (_, _) =>
        {
            if (_radioPanel.Visible)
            {
                _settings.RadioHeight = _radioPanel.Height;
            }
        };
        RefreshSavedFrequencies();

        _autoGain.Checked = _settings.GainTenths < 0;
        _biasTee.Checked = _settings.BiasTee;
        _ppm.Value = Math.Clamp(_settings.Ppm, -200, 200);
        _floorBar.Value = (int)Math.Clamp(_settings.FloorDb, -140, -20);
        _rangeBar.Value = (int)Math.Clamp(_settings.RangeDb, 10, 100);
        foreach (WaterfallControl v in Views)
        {
            v.FloorDb = _floorBar.Value;
            v.RangeDb = _rangeBar.Value;
            v.SampleRate = _settings.SdrSampleRate;
            v.CenterHz = _settings.CenterHz;
            v.BandwidthHz = _settings.BandwidthHz;
        }
        _waterfall.ResetView();
        UpdateGainText();

        _gainBar.Scroll += (_, _) =>
        {
            _autoGain.Checked = false;
            ApplyGain();
        };
        _autoGain.CheckedChanged += (_, _) => ApplyGain();
        _biasTee.CheckedChanged += (_, _) =>
        {
            _settings.BiasTee = _biasTee.Checked;
            if (ViewSetting() is DongleSetting ds)
            {
                ds.BiasTee = _biasTee.Checked;
            }
            if (_sdr != null && !_sdr.SetBiasTee(_biasTee.Checked))
            {
                _statusText.Text = "This dongle did not accept the Bias-T setting.";
            }
        };
        _ppm.ValueChanged += (_, _) =>
        {
            _settings.Ppm = (int)_ppm.Value;
            if (ViewSetting() is DongleSetting ds)
            {
                ds.Ppm = _settings.Ppm;
            }
            _sdr?.SetPpm(_settings.Ppm);
        };
        _floorBar.Scroll += (_, _) =>
        {
            _settings.FloorDb = _floorBar.Value;
            foreach (WaterfallControl v in Views)
            {
                v.FloorDb = _floorBar.Value;
                v.RedrawAll();
            }
        };
        _rangeBar.Scroll += (_, _) =>
        {
            _settings.RangeDb = _rangeBar.Value;
            foreach (WaterfallControl v in Views)
            {
                v.RangeDb = _rangeBar.Value;
                v.RedrawAll();
            }
        };
        foreach (WaterfallControl v in Views)
        {
            v.ChannelAddRequested += AddChannel;
            v.CentreShiftRequested += delta =>
            {
                if (!Combined)
                {
                    SetCentre(_settings.CenterHz + delta);
                }
            };
            v.ChannelRemoveRequested += RemoveChannel;
            v.ChannelMonitorRequested += SetMonitor;
            v.TuneRequested += Tune;
        }
        _showRadio.CheckedChanged += (_, _) =>
        {
            UpdateRadioVisibility();
            if (_settings.ShowRadio != _showRadio.Checked)
            {
                _settings.ShowRadio = _showRadio.Checked;
                _settings.Save();
            }
        };
        UpdateMarkers();
    }

    private void ResetRadioView()
    {
        _floorBar.Value = -95;
        _rangeBar.Value = 50;
        _settings.FloorDb = -95;
        _settings.RangeDb = 50;
        foreach (WaterfallControl v in Views)
        {
            v.FloorDb = -95;
            v.RangeDb = 50;
        }
        _waterfall.ResetView();
    }

    private void GoToFrequency()
    {
        string? text = Prompt("Go to frequency", "Frequency in MHz, for example 929.6625:", (_freqDisplay.Hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture));
        if (text == null)
        {
            return;
        }
        text = text.Trim().Replace(',', '.');
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) || mhz < 24 || mhz > 1766)
        {
            MessageBox.Show(this, "Type a frequency in MHz, for example 929.6625 (RTL-SDR range 24-1766 MHz).", Text);
            return;
        }
        double hz = Math.Round(mhz * 1e6 / 100) * 100;
        Tune(hz);
        _waterfall.ShowAround(hz, 300_000);
    }

    private void SetPpm()
    {
        string? text = Prompt("Frequency correction", "PPM correction for this dongle (RTL-SDR V4 is usually 0):", _ppm.Value.ToString(CultureInfo.InvariantCulture));
        if (text != null && int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ppm))
        {
            _ppm.Value = Math.Clamp(ppm, -200, 200);
        }
    }

    // Zoom slider: bottom = whole band, top = 20 kHz, on a log scale, centred on the tuned frequency.
    private double ZoomSpan(int value) => _waterfall.SampleRate * Math.Pow(20_000 / _waterfall.SampleRate, value / 100.0);

    private void ApplyZoomBar()
    {
        double span = ZoomSpan(_zoomBar.Value);
        double centre = double.IsNaN(_waterfall.TunedHz) ? _waterfall.ViewCenterRealHz : _waterfall.TunedHz;
        _syncingZoom = true;
        try
        {
            _waterfall.ShowAround(centre, span);
        }
        finally
        {
            _syncingZoom = false;
        }
        UpdateZoomText();
    }

    private bool _settingZoomBar;

    private void SyncZoomBar()
    {
        if (!_syncingZoom)
        {
            double ratio = Math.Log(_waterfall.ViewSpanHz / _waterfall.SampleRate) / Math.Log(20_000 / _waterfall.SampleRate);
            int value = double.IsFinite(ratio) ? Math.Clamp((int)Math.Round(ratio * 100), 0, 100) : 0;
            _settingZoomBar = true;
            try
            {
                _zoomBar.Value = value;
            }
            finally
            {
                _settingZoomBar = false;
            }
        }
        UpdateZoomText();
    }

    private void UpdateZoomText()
    {
        double span = _waterfall.ViewSpanHz;
        _zoomText.Text = span >= 1e6 ? (span / 1e6).ToString("0.0", CultureInfo.CurrentCulture) + "M" : (span / 1e3).ToString("0", CultureInfo.CurrentCulture) + "k";
    }

    // The strip along the top of the window: big frequency readout and the saved frequencies, as in SDR#.
    private FlowLayoutPanel BuildFrequencyStrip()
    {
        var strip = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(0) };
        _freqDisplay.Margin = new Padding(0, 0, 4, 0);
        _freqDisplay.FrequencyEntered += hz => Tune(hz);
        strip.Controls.Add(_freqDisplay);
        var tips = Tips.Fast();
        tips.SetToolTip(_freqDisplay, "Mouse wheel over a digit to step it, or click and type a frequency then Enter");
        _savedFreqs.Margin = new Padding(2, 9, 0, 0);
        _savedFreqs.Width = 240;
        // The drop-down list is as wide as the longest saved name, so labels aren't cut off.
        _savedFreqs.DropDown += (_, _) =>
        {
            int widest = _savedFreqs.Width;
            foreach (object item in _savedFreqs.Items)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(item?.ToString() ?? "", _savedFreqs.Font).Width + SystemInformation.VerticalScrollBarWidth + 8);
            }
            _savedFreqs.DropDownWidth = Math.Min(widest, 600);
        };
        // MrBungle, 2026-12-23: the Saved frequencies box and its + / x buttons are gone from the strip.
        // Everything is decoded at once, so the Channels button is the main control; saving, renaming
        // and deleting frequencies happen in the Channels window. (The box still exists, unseen, for old code paths.)
        var channels = new Button { AutoSize = true, Height = 24, Margin = new Padding(8, 8, 0, 0), Font = new Font(Font, FontStyle.Bold), Padding = new Padding(6, 0, 6, 0) };
        void ShowCount()
        {
            int n = _settings.Channels.Count;
            string text = n == 0 ? "Channels: none ticked" : $"Channels: {n} decoding";
            if (channels.Text != text)
            {
                channels.Text = text;
            }
        }
        ShowCount();
        _channelsButtonRefresh = ShowCount;
        tips.SetToolTip(channels, "Pick which frequencies to decode, and add, rename or delete them (Ctrl+K)");
        channels.Click += (_, _) => PickChannels();
        strip.Controls.Add(channels);
        // MrBungle, 2026-12-23: FCC Search is a headline feature, so it gets its own button too.
        var fcc = new Button { Text = "FCC Search", AutoSize = true, Height = 24, Margin = new Padding(4, 8, 0, 0), Padding = new Padding(6, 0, 6, 0) };
        tips.SetToolTip(fcc, "Who owns a paging frequency, where it transmits from, and whether the license is still active (Ctrl+Shift+F)");
        fcc.Click += (_, _) => ShowFccSearch();
        strip.Controls.Add(fcc);
        // Shown when more than one dongle is running: picks the dongle the waterfall and meters show.
        tips.SetToolTip(_dongleView, "Which dongle the waterfall, gain slider and meters show");
        _dongleView.SelectedIndexChanged += (_, _) => OnDongleViewPicked();
        strip.Controls.Add(_dongleView);
        _freqStrip = strip;
        return strip;
    }

    private FlowLayoutPanel? _freqStrip;
    private Action? _channelsButtonRefresh;

    // Radio menu: the settings that used to crowd the left-hand box.
    private EventHandler? _autoGainMenuSync;
    private EventHandler? _biasTeeMenuSync;

    private ToolStripMenuItem BuildRadioMenu()
    {
        var radio = new ToolStripMenuItem("&Radio");
        radio.DropDownItems.Add(new ToolStripMenuItem("Channels to decode...", null, (_, _) => PickChannels(), Keys.Control | Keys.K) { Font = new Font(SystemFonts.MenuFont ?? Font, FontStyle.Bold) });
        var autoStart = new ToolStripMenuItem("Start decoding when PagerView opens")
        {
            CheckOnClick = true,
            Checked = _settings.AutoStart,
            AutoToolTip = false,
            ToolTipText = "Starts listening on your channels as soon as PagerView opens, as if you clicked Start.",
        };
        autoStart.CheckedChanged += (_, _) => { _settings.AutoStart = autoStart.Checked; _settings.Save(); };
        AddSetting("General", SettingToggle.From(autoStart), first: true);
        var pocsag = new ToolStripMenuItem("Also decode POCSAG")
        {
            CheckOnClick = true,
            Checked = _settings.DecodePocsag,
            AutoToolTip = false,
            ToolTipText = "Decodes POCSAG (512, 1200 and 2400 bit/s) on your channels as well as FLEX.\nLeave it off if your area only has FLEX: it saves a little CPU.",
        };
        pocsag.CheckedChanged += (_, _) =>
        {
            _settings.DecodePocsag = pocsag.Checked;
            _settings.Save();
            foreach (Radio r in _radios)
            {
                r.Engine.DecodePocsag = pocsag.Checked;
            }
            if (_hub is DecoderHub h)
            {
                h.DecodePocsag = pocsag.Checked;
            }
        };
        AddSetting("Radio", new SettingHeading("Decoding"));
        AddSetting("Radio", SettingToggle.From(pocsag));
        var scanAll = new ToolStripMenuItem("Decode everything in the window")
        {
            CheckOnClick = true,
            Checked = _settings.ScanAll,
            AutoToolTip = false,
            ToolTipText = "Also listens on every 12.5 kHz channel each dongle covers (about 150 per dongle) and shows pages\n" +
                          "from any that come alive, so you find paging channels you didn't know about.\n" +
                          "Every dongle ticked in Radio > Dongles... is used, each on its own stretch of band.",
        };
        scanAll.CheckedChanged += (_, _) =>
        {
            _settings.ScanAll = scanAll.Checked;
            _settings.Save();
            if (_radios.Count > 0)
            {
                SyncRadios();
            }
            _statusText.Text = scanAll.Checked ? "Decoding everything the dongles cover. Pages show their frequency; View > Statistics shows which are busiest." : "Decoding only your channels.";
        };
        AddSetting("Radio", SettingToggle.From(scanAll, "Also listens on every 12.5 kHz channel each dongle covers (about 150 per dongle) and shows pages from any that come alive. Uses a lot of CPU."));
        var shared = new ToolStripMenuItem("Shared front end (uses much less CPU)")
        {
            CheckOnClick = true,
            Checked = _settings.SharedFrontEnd,
            AutoToolTip = false,
            ToolTipText = "One step slices the whole band for all channels instead of every channel filtering it on its own.\n" +
                          "Same pages, far less CPU with many channels. Untick to go back to the old way and compare.\n" +
                          "Decode everything always uses it.",
        };
        shared.CheckedChanged += (_, _) =>
        {
            _settings.SharedFrontEnd = shared.Checked;
            _settings.Save();
            foreach (Radio r in _radios)
            {
                r.Engine.SharedFrontEnd = shared.Checked;
            }
            if (_radios.Count > 0)
            {
                if (_recorder.IsRecording)
                {
                    StopRecording();
                }
                _rate = (int)Math.Round(_radios[0].Engine.ChannelAudioRate);
                _scope.SampleRate = _rate;
            }
        };
        AddSetting("Radio", SettingToggle.From(shared));
        radio.DropDown.ShowItemToolTips = true;
        radio.DropDownItems.Add(new ToolStripSeparator());
        radio.DropDownItems.Add(new ToolStripMenuItem("Go to frequency...", null, (_, _) => GoToFrequency(), Keys.Control | Keys.G));
        radio.DropDownItems.Add("Save this frequency...", null, (_, _) => SaveFrequency());
        radio.DropDownItems.Add("Rename or delete saved frequencies...", null, (_, _) => PickChannels());
        radio.DropDownItems.Add(new ToolStripSeparator());
        AddSetting("Radio", new SettingHeading("Dongle"));
        AddSetting("Radio", new SettingToggle("Restart a dongle that stops sending data",
            "If a dongle goes quiet for 8 seconds (stuck USB, a power dip on a hub), PagerView restarts the radio by itself, like unplugging it and "
            + "plugging it back in, and keeps trying if it doesn't come back. Each restart is noted in Documents\\PagerView\\dongle-log.txt.",
            () => _settings.RecoverDongles, v => { _settings.RecoverDongles = v; _settings.Save(); }));
        AddSetting("Radio", SettingToggle.From(_autoGain, "The dongle's own gain control. Untick to set the gain with the Gain slider."));
        var digitalAgc = new ToolStripMenuItem("Extra digital gain (RTL AGC)")
        {
            CheckOnClick = true,
            Checked = _settings.DigitalAgc,
            AutoToolTip = false,
            ToolTipText = "Turns on the RTL chip's digital AGC on top of the Gain setting, for a weak antenna.\n" +
                          "It boosts the samples after the converter, so it can't add real sensitivity and easily overloads.\n" +
                          "Leave it off unless the ADC bar stays very low at full gain. Off by default, like SDR#.",
        };
        digitalAgc.CheckedChanged += (_, _) =>
        {
            _settings.DigitalAgc = digitalAgc.Checked;
            _settings.Save();
            foreach (Radio r in _radios)
            {
                r.Sdr.SetGain(r.Setting.GainTenths, _settings.DigitalAgc);
            }
        };
        AddSetting("Radio", SettingToggle.From(digitalAgc));
        AddSetting("Radio", SettingToggle.From(_biasTee, "Powers an LNA or active antenna through the coax. Leave off with a plain antenna."));
        // The dongle options are on the Radio menu as well as in Settings (MrBungle 2026-12-14: quicker to flip Bias-T).
        var autoGainItem = new ToolStripMenuItem(_autoGain.Text, null, (_, _) => _autoGain.Checked = !_autoGain.Checked)
        {
            ToolTipText = "The dongle's own gain control. Untick to set the gain with the Gain slider.",
        };
        var biasTeeItem = new ToolStripMenuItem(_biasTee.Text, null, (_, _) => _biasTee.Checked = !_biasTee.Checked)
        {
            ToolTipText = "Powers an LNA or active antenna through the coax. Leave off with a plain antenna.",
        };
        autoGainItem.Checked = _autoGain.Checked;
        biasTeeItem.Checked = _biasTee.Checked;
        // The menu can be built again (theme, touch mode): drop the old item's hook first.
        _autoGain.CheckedChanged -= _autoGainMenuSync;
        _biasTee.CheckedChanged -= _biasTeeMenuSync;
        _autoGainMenuSync = (_, _) => autoGainItem.Checked = _autoGain.Checked;
        _biasTeeMenuSync = (_, _) => biasTeeItem.Checked = _biasTee.Checked;
        _autoGain.CheckedChanged += _autoGainMenuSync;
        _biasTee.CheckedChanged += _biasTeeMenuSync;
        radio.DropDownItems.Add(autoGainItem);
        radio.DropDownItems.Add(digitalAgc);
        radio.DropDownItems.Add(biasTeeItem);
        radio.DropDownItems.Add(new ToolStripMenuItem("Frequency correction (PPM)...", null, (_, _) => SetPpm()));
        radio.DropDownItems.Add(new ToolStripSeparator());
        radio.DropDownItems.Add(new ToolStripMenuItem("Dongles...", null, (_, _) => ShowDongles()) { ToolTipText = "Use more than one RTL-SDR dongle to cover channels more than 2 MHz apart." });
        radio.DropDownItems.Add(new ToolStripMenuItem("Change a dongle's serial number...", null, (_, _) => RunSerialWizard()) { ToolTipText = "Step by step: give a dongle its own serial number so several dongles can be told apart." });
        AddSetting("Radio", new SettingButtons("Frequency correction", "Corrects a dongle whose frequency is a little off (parts per million).",
            new (Func<string>, Action)[] { (() => $"PPM: {_ppm.Value}...", SetPpm) }));
        return radio;
    }

    // View > Waterfall (moved from the Radio menu, MrBungle 2026-12-12).
    private ToolStripMenuItem BuildWaterfallMenu()
    {
        var waterfall = new ToolStripMenuItem("Waterfall");
        waterfall.DropDownItems.Add(new ToolStripMenuItem("Zoom in", null, (_, _) => _waterfall.Zoom(2), Keys.Control | Keys.Oemplus));
        waterfall.DropDownItems.Add(new ToolStripMenuItem("Zoom out", null, (_, _) => _waterfall.Zoom(0.5), Keys.Control | Keys.OemMinus));
        waterfall.DropDownItems.Add("Show the whole band", null, (_, _) => _waterfall.ResetView());
        waterfall.DropDownItems.Add("Reset waterfall view (whole band, default floor and range)", null, (_, _) => ResetRadioView());
        var combined = new ToolStripMenuItem("Combined waterfall (all dongles side by side)") { Checked = _settings.CombinedWaterfall, CheckOnClick = true, ToolTipText = "With more than one dongle, show everything they cover in one wide waterfall instead of one dongle at a time." };
        combined.CheckedChanged += (_, _) =>
        {
            _settings.CombinedWaterfall = combined.Checked;
            ApplyCombinedLayout(force: true);
        };
        waterfall.DropDownItems.Add(new ToolStripSeparator());
        waterfall.DropDownItems.Add(combined);
        AddSetting("Display", new SettingHeading("Waterfall"));
        AddSetting("Display", SettingToggle.From(combined, "With more than one dongle, show everything they cover in one wide waterfall. Also in View > Waterfall."));
        return waterfall;
    }

    private void RefreshSavedFrequencies()
    {
        _savedFreqs.SelectedIndexChanged -= OnSavedFrequencyPicked;
        _savedFreqs.Items.Clear();
        _savedFreqs.Items.Add("Saved frequencies...");
        foreach (SavedFrequency f in _settings.SavedFrequencies.OrderBy(f => f.Hz))
        {
            _savedFreqs.Items.Add(f);
        }
        _savedFreqs.SelectedIndex = 0;
        _savedFreqs.SelectedIndexChanged += OnSavedFrequencyPicked;
    }

    private void OnSavedFrequencyPicked(object? sender, EventArgs e)
    {
        if (_savedFreqs.SelectedItem is SavedFrequency f)
        {
            Tune(f.Hz);
            _waterfall.ShowAround(f.Hz, 300_000);
        }
    }

    private void SaveFrequency()
    {
        double hz = _settings.MonitorHz > 0 ? _settings.MonitorHz : Math.Round(_freqDisplay.Hz / 6250) * 6250;
        if (hz <= 0)
        {
            return;
        }
        string? name = Prompt("Save frequency", $"Name for {hz / 1e6:0.0000} MHz (optional):", _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1)?.Name ?? "");
        if (name == null)
        {
            return;
        }
        _settings.SavedFrequencies.RemoveAll(f => Math.Abs(f.Hz - hz) < 1);
        _settings.SavedFrequencies.Add(new SavedFrequency { Hz = hz, Name = name.Trim() });
        _settings.Save();
        RefreshSavedFrequencies();
        RefreshFreqCells();
        _statusText.Text = $"Saved {hz / 1e6:0.0000} MHz";
    }

    private void SetSavedName(double hz, string name)
    {
        SavedFrequency? f = _settings.SavedFrequencies.FirstOrDefault(x => Math.Abs(x.Hz - hz) < 1000);
        if (f != null)
        {
            f.Name = name;
        }
        else
        {
            _settings.SavedFrequencies.Add(new SavedFrequency { Hz = hz, Name = name });
        }
    }

    // Rename the frequency picked in the Saved frequencies box (or the tuned one if it is saved).
    private void RenameSavedFrequency()
    {
        SavedFrequency? f = _savedFreqs.SelectedItem as SavedFrequency
            ?? _settings.SavedFrequencies.FirstOrDefault(x => Math.Abs(x.Hz - (_settings.MonitorHz > 0 ? _settings.MonitorHz : _freqDisplay.Hz)) < 1000);
        if (f == null)
        {
            MessageBox.Show(this, "Pick a frequency in the Saved frequencies box first (or use Channels... > Rename).", Text);
            return;
        }
        string? name = ChannelsForm.AskName(f, this);
        if (name == null)
        {
            return;
        }
        SetSavedName(f.Hz, name);
        _settings.Save();
        RefreshSavedFrequencies();
        RefreshFreqCells();
        _statusText.Text = $"Renamed {f.Hz / 1e6:0.0000} MHz";
    }

    // Look up paging licenses by frequency, callsign or name in the FCC's own database (downloaded on request).
    private void ShowFccSearch()
    {
        using var form = new FccSearchForm(_settings, _theme, (hz, name) =>
        {
            SetSavedName(hz, name);
            _settings.Save();
            RefreshSavedFrequencies();
            RefreshFreqCells();
            _statusText.Text = $"Saved {hz / 1e6:0.0000} MHz as {name}";
        });
        form.ShowDialog(this);
    }

    private void DeleteSavedFrequency()
    {
        if (_savedFreqs.SelectedItem is SavedFrequency f)
        {
            _settings.SavedFrequencies.RemoveAll(x => Math.Abs(x.Hz - f.Hz) < 1);
            _settings.Save();
            RefreshSavedFrequencies();
        }
        else
        {
            _statusText.Text = "Pick a saved frequency first, then Delete.";
        }
    }

    // A one-line text question; null when cancelled.
    // A small question box that sizes itself to the text, so nothing is cut off at any Windows scaling.
    private string? Prompt(string title, string question, string initial)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10)
        };
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill };
        var label = new Label { Text = question, AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 3, 3, 6) };
        var box = new TextBox { Text = initial, Width = 360, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(3, 0, 3, 10) };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 80 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        layout.Controls.Add(label, 0, 0);
        layout.Controls.Add(box, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        _theme.Apply(form);
        return form.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }

    private void UpdateRadioVisibility()
    {
        _radioPanel.Visible = _showRadio.Checked && UsingSdr;
        _radioSplitter.Visible = _radioPanel.Visible;
        if (_freqStrip != null)
        {
            _freqStrip.Visible = UsingSdr;
        }
    }

    private bool _lookingForDongles;

    // Lists the dongles in the background and updates the Input menu when done.
    private async Task RefreshSdrDevicesAsync(bool recent = false)
    {
        _lookingForDongles = true;
        try
        {
            var list = await DongleListAsync(recent);
            _sdrNames.Clear();
            _sdrNames.AddRange(list.Select(d => d.Label));
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not list RTL-SDR dongles: " + ex.Message;
        }
        finally
        {
            _lookingForDongles = false;
        }
        if (!IsDisposed)
        {
            BuildInputMenu();
        }
    }

    private void RefreshSdrDevices(bool recent = false)
    {
        _sdrNames.Clear();
        try
        {
            _sdrNames.AddRange(DongleList(recent).Select(d => d.Label));
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not list RTL-SDR dongles: " + ex.Message;
        }
    }

    private void UpdateGainText()
    {
        if (_autoGain.Checked || _settings.GainTenths < 0)
        {
            _gainText.Text = "Auto";
        }
        else
        {
            _gainText.Text = (_settings.GainTenths / 10.0).ToString("0.0", CultureInfo.CurrentCulture) + " dB";
        }
    }

    private void ApplyGain()
    {
        if (_autoGain.Checked)
        {
            _settings.GainTenths = -1;
        }
        else if (_gains.Length > 0)
        {
            _settings.GainTenths = _gains[Math.Clamp(_gainBar.Value, 0, _gains.Length - 1)];
        }
        else
        {
            // Before the dongle has reported its gain steps: the R820T/R828D table runs 0..49.6 dB in 29 steps.
            _settings.GainTenths = (int)Math.Round(_gainBar.Value * 496.0 / 28);
        }
        if (ViewSetting() is DongleSetting ds)
        {
            ds.GainTenths = _settings.GainTenths;
        }
        _sdr?.SetGain(_settings.GainTenths, _settings.DigitalAgc);
        UpdateGainText();
    }

    private void AskForChannel()
    {
        string? answer = Prompt("Add a channel", "Frequency in MHz (for example 929.6625):", "");
        if (answer == null)
        {
            return;
        }
        string text = answer.Trim().Replace(',', '.');
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) || mhz < 24 || mhz > 1766)
        {
            MessageBox.Show(this, "That is not a frequency an RTL-SDR can receive (24-1766 MHz).", Text);
            return;
        }
        AddChannel(Math.Round(mhz * 1e6 / 100) * 100);
    }

}
