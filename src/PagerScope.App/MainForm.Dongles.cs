// Produced by MrBungle
// 2026-12-11

using System.Collections.Concurrent;
using PagerScope.Core;

namespace PagerScope.App;

// Running one or more RTL-SDR dongles (MrBungle, 2026-12-11: three dongles on a hub, channels 2.66 MHz apart).
// The channels are split into groups that each fit in one dongle (DonglePlan); every dongle gets its own
// decoder engine, and all pages land in the same lists. The waterfall, the gain slider and the meters show
// one dongle at a time: the one holding the tuned (monitored) channel, picked from the dongle box.
public sealed partial class MainForm
{
    private sealed class Radio
    {
        public required int Index { get; init; }
        public required string Label { get; init; }
        public required RtlSdr Sdr { get; init; }
        public required RadioEngine Engine { get; init; }
        public required DongleSetting Setting { get; init; }
        public double CenterHz { get; set; }
        public readonly ConcurrentQueue<float[]> Rows = new();
        public float[]? LastRow;
        public int Number;
        // "Pegged" check (0.10.8): a dongle stuck sending garbage paints its whole span red/white.
        public double MedianAvg = double.NaN;
        public double QuietMedian = double.NaN;
        public int PeggedRows;
        public int Rows0;
        public bool PeggedRestartTried;
        public int LoggedDrops;
    }

    private readonly List<Radio> _radios = new();
    // Status bar load meter (0.10.0): PagerView's share of the CPU, and how close the busiest dongle is to
    // falling behind (pages are only lost when its processing can't keep up with real time).
    private readonly ToolStripStatusLabel _loadText = new() { AutoToolTip = false, Margin = new Padding(8, 3, 2, 2) };
    // CPU readout in the top strip next to ADC (0.10.8, MrBungle 2026-12-15): red text when it's a lot.
    private readonly Label _cpuLabel = new() { AutoSize = true, Text = "CPU --", Padding = new Padding(4, 4, 4, 4), Margin = new Padding(8, 4, 3, 3),
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), MinimumSize = new Size(76, 0), TextAlign = ContentAlignment.MiddleCenter };
    private readonly ToolTip _cpuTip = new();
    private DateTime _loadAt = DateTime.MinValue;
    private TimeSpan _loadCpu;
    private Radio? _viewRadio;
    private readonly ToolTip _tip = new();
    private readonly ComboBox _dongleView = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250, Margin = new Padding(8, 9, 0, 0), Visible = false };
    private bool _fillingDongleView;
    private bool _restartPending;

    // The dongle shown in the waterfall (kept as the old names, which the rest of the code uses).
    private RtlSdr? _sdr => _viewRadio?.Sdr;
    private RadioEngine? _engine => _viewRadio?.Engine;

    private IEnumerable<RadioEngine.Channel> AllRadioChannels => _radios.SelectMany(r => r.Engine.Channels);

    private bool RadioSynced => AllRadioChannels.Any(c => c.Synced);

    private Radio? RadioFor(double hz) => _radios.FirstOrDefault(r => r.Engine.Channels.Any(c => Math.Abs(c.FrequencyHz - hz) < 1000));

    // ---- Dongle list and settings -----------------------------------------------------------------

    // Serial numbers read while a dongle was free. A dongle that is open (ours while running, or SDR#'s)
    // can't report its USB strings, so the last good reading is used for it.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (string Label, string Serial)> DeviceCache = new();

    // Listing the dongles is slow on some PCs: every rtlsdr.dll call starts USB from scratch (about 1.3 s
    // each on one PC, so 7 s for two dongles), and Start used to list them three times (0.10.9, MrBungle
    // 2026-12-19). A listing less than 15 s old is reused when recent is true.
    private List<(int Index, string Label, string Key)>? _dongleListCache;
    private DateTime _dongleListUtc;

    private List<(int Index, string Label, string Key)> DongleList(bool recent = false)
    {
        if (recent && _dongleListCache != null && DateTime.UtcNow - _dongleListUtc < TimeSpan.FromSeconds(15))
        {
            return new List<(int, string, string)>(_dongleListCache);
        }
        var fresh = DongleListNow();
        _dongleListCache = fresh;
        _dongleListUtc = DateTime.UtcNow;
        return new List<(int, string, string)>(fresh);
    }

    // The listing done in the background, shared by everyone who asks while it runs.
    private Task<List<(int Index, string Label, string Key)>>? _listing;

    private async Task<List<(int Index, string Label, string Key)>> DongleListAsync(bool recent)
    {
        if (recent && _dongleListCache != null && DateTime.UtcNow - _dongleListUtc < TimeSpan.FromSeconds(15))
        {
            return new List<(int, string, string)>(_dongleListCache);
        }
        _listing ??= Task.Run(DongleListNow);
        try
        {
            var fresh = await _listing;
            _dongleListCache = fresh;
            _dongleListUtc = DateTime.UtcNow;
            return new List<(int, string, string)>(fresh);
        }
        finally
        {
            _listing = null;
        }
    }

    private static readonly object UsbGate = new();

    private List<(int Index, string Label, string Key)> DongleListNow()
    {
        lock (UsbGate)
        {
            return DongleListLocked();
        }
    }

    private static List<(int Index, string Label, string Key)> DongleListLocked()
    {
        var devices = new List<(int Index, string Label, string Serial)>();
        try
        {
            foreach (var d in RtlSdr.Devices())
            {
                if (d.Ok)
                {
                    DeviceCache[d.Index] = (d.Label, d.Serial);
                    devices.Add((d.Index, d.Label, d.Serial));
                }
                else if (DeviceCache.TryGetValue(d.Index, out var cached))
                {
                    devices.Add((d.Index, cached.Label, cached.Serial));
                }
                else
                {
                    devices.Add((d.Index, d.Label + " (in use)", ""));
                }
            }
        }
        catch (Exception)
        {
        }
        // Serial numbers identify a dongle across replugs, unless two share one (common: many leave the
        // factory as 00000001). Those are told apart by position instead.
        var counts = devices.GroupBy(d => d.Serial).ToDictionary(g => g.Key, g => g.Count());
        return devices.Select(d => (d.Index, d.Label,
            d.Serial.Length > 0 && counts[d.Serial] == 1 ? "sn:" + d.Serial : $"pos:{d.Index}:{d.Serial}")).ToList();
    }

    private DongleSetting SettingFor(string key, string label, bool main)
    {
        DongleSetting? s = _settings.Dongles.FirstOrDefault(d => d.Key == key);
        if (s == null)
        {
            // A new dongle starts from the current gain / PPM / Bias-T, so the first one behaves as before.
            s = new DongleSetting { Key = key, GainTenths = _settings.GainTenths, Ppm = _settings.Ppm, BiasTee = main && _settings.BiasTee };
            _settings.Dongles.Add(s);
        }
        s.Label = label;
        return s;
    }

    private DongleSetting? ViewSetting() => _viewRadio?.Setting;

    // The dongles to run, in order: the one picked in the Input menu first, then the extra ones ticked
    // in Radio > Dongles...
    private List<(int Index, string Label, DongleSetting Setting)> DonglesToUse()
    {
        var list = DongleList(recent: true);
        var result = new List<(int, string, DongleSetting)>();
        if (list.Count == 0)
        {
            return result;
        }
        int main = Math.Clamp(_settings.SdrIndex, 0, list.Count - 1);
        result.Add((list[main].Index, list[main].Label, SettingFor(list[main].Key, list[main].Label, true)));
        foreach (var d in list)
        {
            if (d.Index == list[main].Index)
            {
                continue;
            }
            DongleSetting s = SettingFor(d.Key, d.Label, false);
            if (s.Use)
            {
                result.Add((d.Index, d.Label, s));
            }
        }
        return result;
    }

    private int DongleCountForPlan()
    {
        try
        {
            return Math.Max(1, DonglesToUse().Count);
        }
        catch (Exception)
        {
            return 1;
        }
    }

    // ---- Start and stop ---------------------------------------------------------------------------

    // Starts the dongles without ever holding up the window (0.10.9, MrBungle 2026-12-19): listing and opening
    // dongles can take many seconds on some PCs and hubs (one took 7 s just to list two), so that USB work runs
    // in the background and the window keeps responding. Everything else stays on the window's thread.
    // Only one start at a time: a second one would try to open dongles the first already has, and the
    // driver can hang on that.
    private bool _sdrStartBusy;

    private async Task<bool> StartSdr()
    {
        if (_sdrStartBusy)
        {
            StartupLog.Mark("Start ignored: already starting");
            return false;
        }
        _sdrStartBusy = true;
        try
        {
            return await StartSdrCore();
        }
        finally
        {
            _sdrStartBusy = false;
        }
    }

    private Task _sdrClosing = Task.CompletedTask;

    private async Task<bool> StartSdrCore()
    {
        if (!_sdrClosing.IsCompleted)
        {
            SetStartStage("Closing dongles", "Closing", "Waiting for the dongles to close...",
                "Still waiting for the dongles to close. USB is answering slowly.");
            await Task.WhenAny(_sdrClosing, Task.Delay(TimeSpan.FromSeconds(20)));
        }
        StartupLog.Mark("Start pressed: listing dongles");
        SetStartStage("Finding dongles", "Finding dongles", "Looking for RTL-SDR dongles...",
            "Still looking for RTL-SDR dongles. USB is answering slowly: a faulty USB device, or a hub without enough power, can do this.");
        await RefreshSdrDevicesAsync(recent: !_recovering);
        // Stop pressed while a recovery was waiting on USB: don't start anything.
        if (_closing || IsDisposed || (_recovering && !_running))
        {
            return false;
        }
        StartupLog.Mark($"Found {_sdrNames.Count} dongle(s)");
        if (_sdrNames.Count == 0 && _recovering)
        {
            _statusText.Text = "No RTL-SDR dongle found. Trying again shortly...";
            return false;
        }
        if (_sdrNames.Count == 0)
        {
            MessageBox.Show(this,
                "PagerView can't find an RTL-SDR dongle.\n\nCheck that it's plugged in. If SDR# or another program is open, " +
                "close it, because only one program can use a dongle at a time.\n\n" +
                "If SDR# can use your dongle, PagerView can too. They use the same USB driver.",
                "No dongle found", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        var use = DonglesToUse();
        if (!_recovering && use.Count > 1 && use.Count(u => u.Setting.Key.StartsWith("pos:", StringComparison.Ordinal) && !u.Setting.Key.EndsWith(":", StringComparison.Ordinal)) > 1)
        {
            DialogResult fix = MessageBox.Show(this,
                "Two or more of your dongles have the same serial number, so after a replug PagerView may mix up which is which " +
                "(and their gain and PPM settings).\n\nGive them their own numbers now? PagerView walks you through it step by step.\n\n" +
                "Yes: fix it now.   No: start anyway.",
                "Dongles with the same serial number", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (fix == DialogResult.Yes)
            {
                BeginInvoke(() => RunSerialWizard());
                return false;
            }
            if (fix == DialogResult.Cancel)
            {
                return false;
            }
        }
        List<List<double>> groups = DonglePlan.Groups(_settings.Channels, _settings.SdrSampleRate);
        // With "Decode everything" on, every ticked dongle is used, each watching its own stretch of band.
        int wanted = _settings.ScanAll ? use.Count : Math.Max(1, Math.Min(groups.Count, use.Count));
        var problems = new List<string>();
        var targets = use.Take(wanted).ToList();
        uint rate = (uint)_settings.SdrSampleRate;
        bool digitalAgc = _settings.DigitalAgc;
        void Stage(int k)
        {
            string label = targets[k].Label;
            string of = targets.Count > 1 ? $" {k + 1} of {targets.Count}" : "";
            SetStartStage($"Opening dongle{of}", targets.Count > 1 ? $"Opening {k + 1}/{targets.Count}" : "Opening",
                $"Opening {label}...",
                $"Still opening {label}. USB is answering slowly: a faulty USB device, or a hub without enough power, can do this.");
        }
        Stage(0);
        Task<List<(RtlSdr Sdr, Exception? Error, bool BiasFailed)>> openTask = Task.Run(() =>
        {
            var list = new List<(RtlSdr, Exception?, bool)>();
            for (int k = 0; k < targets.Count; k++)
            {
                var (index, label, setting) = targets[k];
                if (k > 0)
                {
                    int step = k;
                    try
                    {
                        BeginInvoke(() => Stage(step));
                    }
                    catch (Exception)
                    {
                    }
                }
                var sdr = new RtlSdr { Label = label };
                try
                {
                    StartupLog.Mark($"Opening {label}");
                    sdr.Open(index, rate);
                    StartupLog.Mark($"Opened {label}");
                    sdr.SetPpm(setting.Ppm);
                    sdr.SetGain(setting.GainTenths, digitalAgc);
                    bool biasFailed = !sdr.SetBiasTee(setting.BiasTee) && setting.BiasTee;
                    StartupLog.Mark($"Gain/PPM/Bias-T set on {label}");
                    list.Add((sdr, null, biasFailed));
                }
                catch (Exception ex)
                {
                    list.Add((sdr, ex, false));
                }
            }
            return list;
        });
        // A dongle that never answers can hold the driver forever. Give up after 45 s and say so; whatever
        // was opened is closed if the driver ever lets go.
        if (await Task.WhenAny(openTask, Task.Delay(TimeSpan.FromSeconds(45))) != openTask)
        {
            StartupLog.Mark("Gave up: a dongle didn't answer within 45 s");
            _ = openTask.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion)
                {
                    foreach (var o in t.Result)
                    {
                        o.Sdr.Dispose();
                    }
                }
            }, TaskScheduler.Default);
            const string stuck = "A dongle didn't answer for 45 seconds, so PagerView stopped waiting.\n\n" +
                "Unplug the dongles, plug them back in, and press Start again. If you use a USB hub, try plugging " +
                "the dongles straight into the PC, or use a hub with its own power supply.";
            if (_recovering)
            {
                _statusText.Text = "A dongle didn't answer. Trying again shortly...";
            }
            else if (!_closing && !IsDisposed)
            {
                MessageBox.Show(this, stuck, "Dongle not answering", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return false;
        }
        var opened = openTask.Result;
        if (_closing || IsDisposed || (_recovering && !_running))
        {
            foreach (var o in opened)
            {
                o.Sdr.Dispose();
            }
            return false;
        }
        for (int k = 0; k < opened.Count; k++)
        {
            var (index, label, setting) = targets[k];
            var (sdr, error, biasFailed) = opened[k];
            if (biasFailed)
            {
                problems.Add($"{label} did not accept the Bias-T setting.");
            }
            if (error is Exception ex)
            {
                sdr.Dispose();
                if (k == 0)
                {
                    if (_recovering)
                    {
                        _statusText.Text = $"{label} won't open yet ({FirstLine(ex.Message)}). Trying again shortly...";
                    }
                    else
                    {
                        MessageBox.Show(this, ex.Message, $"Can't open {label}", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    for (int j = k + 1; j < opened.Count; j++)
                    {
                        opened[j].Sdr.Dispose();
                    }
                    StopSdr();
                    return false;
                }
                problems.Add($"{label}: {FirstLine(ex.Message)}");
                continue;
            }
            var engine = new RadioEngine(_settings.SdrSampleRate) { BandwidthHz = _settings.BandwidthHz, DecodePocsag = _settings.DecodePocsag,
                SharedFrontEnd = _settings.SharedFrontEnd };
            var radio = new Radio { Index = index, Label = label, Sdr = sdr, Engine = engine, Setting = setting, Number = _radios.Count + 1 };
            engine.MessageDecoded += m => _incoming.Enqueue(m);
            engine.SpectrumRow += row =>
            {
                if (radio.Rows.Count < 50)
                {
                    radio.Rows.Enqueue(row);
                }
            };
            engine.MonitorAudio += audio =>
            {
                _scope.Push(audio);
                _recorder.Write(audio);
            };
            sdr.DataAvailable += engine.Enqueue;
            sdr.Stopped += reason =>
            {
                if (reason.Length > 0 && IsHandleCreated && !IsDisposed)
                {
                    // A USB read error (unplugged, hub power dip): try to get the dongles back instead of stopping.
                    BeginInvoke(() =>
                    {
                        if (_settings.RecoverDongles && _running && UsingSdr)
                        {
                            RecoverDongles($"{label}: {reason}");
                        }
                        else
                        {
                            OnAudioStopped(reason);
                        }
                    });
                }
            };
            _radios.Add(radio);
        }

        // The first dongle starts where the window was showing; the others are placed by the plan.
        _radios[0].CenterHz = _settings.CenterHz;
        for (int k = 1; k < _radios.Count; k++)
        {
            _radios[k].CenterHz = _settings.CenterHz;
        }
        _viewRadio = _radios[0];
        LoadViewSettings();
        if (_gains.Length == 0 || _radios[0].Sdr.Gains.Length > 0)
        {
            _gains = _radios[0].Sdr.Gains;
        }
        if (!_settings.Channels.Any(c => Math.Abs(c - _settings.MonitorHz) < 1000) && _settings.Channels.Count > 0)
        {
            _settings.MonitorHz = _settings.Channels[0];
        }
        SetStartStage("Tuning", "Tuning", "Tuning the dongles...", "Tuning the dongles...");
        SyncRadios(allowRestart: false, forceTune: true);
        StartupLog.Mark("Dongles tuned");

        if (_settings.Channels.Count > 0 && _radios.Count > 0)
        {
            // The recorder and scope must use the rate the channels really put out (75 kHz with the shared
            // front end at 2.4 MS/s, 60 kHz the old way); 0.10.2's recordings were labelled 60 kHz by mistake.
            _rate = (int)Math.Round(_radios[0].Engine.ChannelAudioRate);
        }
        _scope.FromSdr = true;
        _scope.SampleRate = _rate;
        _scope.Clear();
        foreach (Radio r in _radios)
        {
            r.Sdr.Start();
        }
        StartupLog.Mark("Dongles streaming started");
        _sdrStartedUtc = DateTime.UtcNow;
        string what = _settings.DecodePocsag ? "FLEX/POCSAG" : "FLEX";
        _statusText.Text = _radios.Count == 1
            ? $"Listening on {_radios[0].Label}, {_settings.Channels.Count} {what} channel(s)"
            : $"Listening on {_radios.Count} dongles, {_settings.Channels.Count} {what} channels";
        if (problems.Count > 0)
        {
            _statusText.Text += ". " + string.Join(" ", problems);
        }
        FillDongleView();
        UpdateMarkers();
        return true;
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim().TrimEnd('.');

    private void StopSdr()
    {
        var radios = _radios.ToList();
        _radios.Clear();
        _loadText.Text = "";
        _cpuLabel.Text = "CPU --";
        _loadAt = DateTime.MinValue;
        _viewRadio = null;
        // Closing a dongle waits on USB, which can take a long time on a bad hub, so it happens in the
        // background; the next Start waits for it to finish (0.10.9).
        foreach (Radio r in radios)
        {
            r.Sdr.DataAvailable -= r.Engine.Enqueue;
        }
        var sdrs = radios.Select(r => r.Sdr).ToList();
        if (sdrs.Count > 0)
        {
            Task previous = _sdrClosing;
            _sdrClosing = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                foreach (RtlSdr sdr in sdrs)
                {
                    try
                    {
                        sdr.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }
            });
        }
        foreach (Radio r in radios)
        {
            r.Engine.Dispose();
            r.Engine.Flush();
        }
        FillDongleView();
        UpdateMarkers();
    }

    private void RestartSdrSoon()
    {
        if (_restartPending || !_running || !UsingSdr)
        {
            return;
        }
        _restartPending = true;
        BeginInvoke(async () =>
        {
            _restartPending = false;
            if (!_running || !UsingSdr || _starting)
            {
                return;
            }
            StopSdr();
            ShowStarting();
            bool ok;
            try
            {
                ok = await StartSdr();
            }
            finally
            {
                EndStarting();
            }
            if (!ok && _running)
            {
                ToggleRunning();
            }
        });
    }

    // ---- Receiver recovery (0.10.8, MrBungle 2026-12-15) --------------------------------------------
    // A dongle that stops sending real samples for StallSeconds (stuck USB, power dip on a hub, a flat line)
    // gets the radio side restarted, like replugging it. Retries keep going while decoding is on, slower
    // after a few failures. Settings > Radio > Restart a dongle that stops sending data.

    private const double StallSeconds = 8;
    private bool _recovering;
    private DateTime _lastRecoveryUtc = DateTime.MinValue;
    private DateTime _sdrStartedUtc = DateTime.MinValue;
    private int _recoveryFailures;
    private int _recoveryCount;

    // Called from the UI timer.
    private void CheckDongleStalls()
    {
        if (!_settings.RecoverDongles || !_running || !UsingSdr || _restartPending || _starting)
        {
            return;
        }
        DateTime now = DateTime.UtcNow;
        double wait = _recoveryFailures < 3 ? 15 : 60;
        if ((now - _lastRecoveryUtc).TotalSeconds < wait)
        {
            return;
        }
        if (_radios.Count == 0)
        {
            // An earlier recovery couldn't open the dongles: keep trying.
            if (_recoveryFailures > 0)
            {
                RecoverDongles("waiting for the dongle to come back");
            }
            return;
        }
        if ((now - _sdrStartedUtc).TotalSeconds < StallSeconds + 2)
        {
            return;
        }
        Radio? stuck = _radios.FirstOrDefault(r => (now - r.Sdr.LastLiveUtc).TotalSeconds > StallSeconds);
        if (stuck != null)
        {
            RecoverDongles($"{stuck.Label} stopped sending data");
        }
        else if (_recoveryFailures > 0)
        {
            _recoveryFailures = 0;
        }
    }

    private async void RecoverDongles(string why)
    {
        if (_recovering)
        {
            return;
        }
        _recovering = true;
        _lastRecoveryUtc = DateTime.UtcNow;
        try
        {
            LogRecovery("Restarting the radio: " + why);
            StopSdr();
            if (await StartSdr())
            {
                _recoveryCount++;
                _sdrStartedUtc = DateTime.UtcNow;
                // StartSdr has just put the live "Listening on ..." line in place. Don't repeat the retry
                // reason here: a retry succeeds while the reason is "waiting for the dongle to come back",
                // which made the bar claim it was still waiting after it had already reconnected
                // (MrBungle, 2026-12-27). The reason stays in dongle-log.txt.
                string back = _radios.Count == 1 ? "Dongle" : "Dongles";
                _statusText.Text = $"{back} back at {DateTime.Now:HH:mm:ss}. " + _statusText.Text;
                _recoveryFailures = 0;
            }
            else
            {
                _recoveryFailures++;
                LogRecovery($"Restart failed (try {_recoveryFailures}); trying again in {(_recoveryFailures < 3 ? 15 : 60)} s.");
            }
        }
        catch (Exception ex)
        {
            _recoveryFailures++;
            LogRecovery("Restart failed: " + ex.Message);
        }
        finally
        {
            _recovering = false;
        }
    }

    // A dongle that keeps streaming but sends garbage (seen on a V3C behind a hub): the whole span sits at the
    // top of the scale. Rows come about 20 a second. After ~10 s of it: one automatic restart; if it is still
    // pegged after that, tell the user to unplug and replug that dongle.
    private DateTime _lastPeggedNoticeUtc = DateTime.MinValue;
    private readonly Dictionary<string, double> _quietMedians = new();

    private void TrackPegged(Radio r, float[] row)
    {
        if (!_settings.RecoverDongles || row.Length < 64)
        {
            return;
        }
        int step = Math.Max(1, row.Length / 256);
        var sample = new List<float>(row.Length / step + 1);
        float top = _waterfall.FloorDb + _waterfall.RangeDb - 3;
        int high = 0;
        for (int i = 0; i < row.Length; i += step)
        {
            sample.Add(row[i]);
            if (row[i] >= top)
            {
                high++;
            }
        }
        sample.Sort();
        double median = sample[sample.Count / 2];
        r.MedianAvg = double.IsNaN(r.MedianAvg) ? median : r.MedianAvg * 0.9 + median * 0.1;
        r.Rows0++;
        if (r.Rows0 < 60)
        {
            return; // let the first few seconds settle
        }
        // The usual noise level: follows it down at once, up only slowly (a gain change takes a few minutes).
        // Kept per dongle across restarts, so a dongle that comes back still pegged is still recognised.
        if (double.IsNaN(r.QuietMedian) && _quietMedians.TryGetValue(r.Label, out double known))
        {
            r.QuietMedian = known;
        }
        r.QuietMedian = double.IsNaN(r.QuietMedian) || r.MedianAvg < r.QuietMedian ? r.MedianAvg : r.QuietMedian + 0.005;
        _quietMedians[r.Label] = r.QuietMedian;
        bool pegged = high > sample.Count * 0.8 && r.MedianAvg > r.QuietMedian + 12;
        r.PeggedRows = pegged ? r.PeggedRows + 1 : 0;
        if (r.PeggedRows < 200)
        {
            return;
        }
        r.PeggedRows = 0;
        if (!r.PeggedRestartTried)
        {
            string label = r.Label;
            BeginInvoke(() =>
            {
                RecoverDongles($"{label} looks stuck (the whole span pegged at the top)");
                foreach (Radio x in _radios.Where(x => x.Label == label))
                {
                    x.PeggedRestartTried = true;
                }
            });
            return;
        }
        if ((DateTime.UtcNow - _lastPeggedNoticeUtc).TotalMinutes < 10)
        {
            return;
        }
        _lastPeggedNoticeUtc = DateTime.UtcNow;
        string name = r.Label;
        LogRecovery($"{name} still pegged after a restart: asked to unplug and replug it.");
        _statusText.Text = $"{name} looks stuck. Unplug it and plug it back in.";
        BeginInvoke(() => MessageBox.Show(this,
            $"{name} looks stuck: its whole part of the waterfall is pegged at the top, and restarting it didn't help.\n\n"
            + "Unplug that dongle, wait a few seconds and plug it back in. PagerView picks it up again by itself.\n\n"
            + "If it keeps happening, try it on its own USB port (not through a hub or adapter), or lower its gain.",
            "Dongle looks stuck", MessageBoxButtons.OK, MessageBoxIcon.Warning));
    }

    // Documents\PagerView\dongle-log.txt: when and why a dongle was restarted.
    private void LogRecovery(string text)
    {
        try
        {
            Directory.CreateDirectory(_log.Folder);
            File.AppendAllText(Path.Combine(_log.Folder, "dongle-log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\r\n");
        }
        catch (Exception)
        {
        }
    }

    // ---- Planning: which dongle decodes which channels ---------------------------------------------

    // Puts every channel on a dongle, retunes dongles whose channels moved out of their band, and warns
    // about channels no dongle can reach. Starts another dongle (by restarting) when one is needed.
    private void SyncRadios(bool allowRestart = true, bool forceTune = false)
    {
        List<List<double>> groups = DonglePlan.Groups(_settings.Channels, _settings.SdrSampleRate);
        if (_radios.Count == 0)
        {
            // Not running: just keep the waterfall's centre on the (first group of) channels.
            if (groups.Count > 0 && !DonglePlan.Covers(_settings.CenterHz, groups[0], _settings.SdrSampleRate))
            {
                SetViewCentre(DonglePlan.CentreFor(groups[0]));
            }
            WarnIfShort(groups);
            return;
        }
        if (allowRestart && (groups.Count > _radios.Count || _settings.ScanAll) && DongleCountForPlan() > _radios.Count)
        {
            RestartSdrSoon();
            return;
        }
        // And the other way: with Decode everything switched off (or channels removed), stop the dongles that
        // are no longer needed, so the waterfall shrinks back like it grew (MrBungle 2026-12-15).
        if (allowRestart && !_settings.ScanAll && _radios.Count > Math.Max(1, Math.Min(groups.Count, DongleCountForPlan())))
        {
            RestartSdrSoon();
            return;
        }

        // Match groups to dongles, keeping each dongle on the channels it already has where possible.
        var free = _radios.ToList();
        var assignment = new Dictionary<Radio, List<double>>();
        foreach (List<double> g in groups.OrderByDescending(g => g.Count))
        {
            if (free.Count == 0)
            {
                break;
            }
            Radio best = free.OrderByDescending(r => g.Count(hz => r.Engine.Channels.Any(c => Math.Abs(c.FrequencyHz - hz) < 1000)))
                .ThenBy(r => DonglePlan.Covers(r.CenterHz, g, _settings.SdrSampleRate) ? 0 : 1)
                .ThenBy(r => r.Number)
                .First();
            assignment[best] = g;
            free.Remove(best);
        }
        // Spare dongles with "Decode everything" on: line them up above the busy ones so the windows join up.
        var spareCentres = new Dictionary<Radio, double>();
        if (_settings.ScanAll)
        {
            var busy = _radios.Where(r => assignment.ContainsKey(r)).ToList();
            double step = 2 * (DonglePlan.HalfSpan(_settings.SdrSampleRate) - 8_000) - RadioEngine.ScanStepHz;
            double next = (busy.Count > 0 ? busy.Max(r => r.CenterHz) : _settings.CenterHz - step) + step;
            foreach (Radio r in _radios.Where(r => !assignment.ContainsKey(r)).OrderBy(r => r.Number))
            {
                spareCentres[r] = Math.Round(next / 100) * 100;
                next += step;
            }
        }
        foreach (Radio r in _radios)
        {
            r.Engine.ScanAll = _settings.ScanAll;
            List<double> target = assignment.TryGetValue(r, out var g) ? g : new List<double>();
            if (spareCentres.TryGetValue(r, out double spare) && Math.Abs(spare - r.CenterHz) > 1)
            {
                TuneRadio(r, spare);
            }
            else if (target.Count == 0 && forceTune)
            {
                TuneRadio(r, r.CenterHz);
            }
            if (target.Count > 0 && (forceTune || !DonglePlan.Covers(r.CenterHz, target, _settings.SdrSampleRate)))
            {
                double centre = forceTune && DonglePlan.Covers(r.CenterHz, target, _settings.SdrSampleRate) ? r.CenterHz : DonglePlan.CentreFor(target);
                TuneRadio(r, centre);
            }
            foreach (RadioEngine.Channel c in r.Engine.Channels.ToList())
            {
                if (!target.Any(hz => Math.Abs(hz - c.FrequencyHz) < 1000))
                {
                    r.Engine.RemoveChannel(c.FrequencyHz);
                }
            }
            foreach (double hz in target)
            {
                if (!r.Engine.Channels.Any(c => Math.Abs(c.FrequencyHz - hz) < 1000))
                {
                    r.Engine.AddChannel(hz);
                }
            }
        }
        ApplyMonitor();
        WarnIfShort(groups);
        FillDongleView();
    }

    private void WarnIfShort(List<List<double>> groups)
    {
        int have = _radios.Count > 0 ? _radios.Count : DongleCountForPlan();
        if (groups.Count > have)
        {
            int missing = groups.Skip(have).Sum(g => g.Count);
            _statusText.Text = $"Your channels need {groups.Count} dongles but {have} {(have == 1 ? "is" : "are")} in use: " +
                               $"{missing} channel(s) will not decode. Tick more dongles in Radio > Dongles...";
        }
    }

    private void TuneRadio(Radio r, double centre)
    {
        r.CenterHz = centre;
        r.Engine.CenterHz = centre;
        try
        {
            r.Sdr.SetFrequency(centre);
        }
        catch (Exception ex)
        {
            _statusText.Text = ex.Message;
        }
        while (r.Rows.TryDequeue(out _))
        {
        }
        if (r == _viewRadio)
        {
            SetViewCentre(centre);
        }
    }

    private void SetViewCentre(double hz)
    {
        _settings.CenterHz = hz;
        if (Combined)
        {
            ApplyCombinedLayout(force: false);
            return;
        }
        foreach (WaterfallControl v in Views)
        {
            v.CenterHz = hz;
            v.Clear();
        }
    }

    // The monitored channel's dongle feeds the signal monitor and becomes the one shown.
    private void ApplyMonitor()
    {
        Radio? holder = RadioFor(_settings.MonitorHz);
        foreach (Radio r in _radios)
        {
            r.Engine.MonitorFrequencyHz = r == holder ? _settings.MonitorHz : 0;
        }
        if (holder != null && holder != _viewRadio)
        {
            ShowRadio(holder);
        }
    }

    private void ShowRadio(Radio r)
    {
        _viewRadio = r;
        foreach (Radio other in _radios)
        {
            while (other.Rows.TryDequeue(out _))
            {
            }
        }
        _gains = r.Sdr.Gains.Length > 0 ? r.Sdr.Gains : _gains;
        SetViewCentre(r.CenterHz);
        LoadViewSettings();
        FillDongleView();
        UpdateMarkers();
    }

    // Puts the shown dongle's gain / PPM / Bias-T on the controls.
    private bool _loadingView;

    private void LoadViewSettings()
    {
        DongleSetting? s = ViewSetting();
        if (s == null || _loadingView)
        {
            return;
        }
        _loadingView = true;
        try
        {
            _settings.GainTenths = s.GainTenths;
            _settings.Ppm = s.Ppm;
            _settings.BiasTee = s.BiasTee;
            Gains = _viewRadio!.Sdr.Gains;
            if (s.GainTenths >= 0 && _gains.Length > 0)
            {
                int nearest = Array.IndexOf(_gains, _gains.OrderBy(g => Math.Abs(g - s.GainTenths)).First());
                _gainBar.Maximum = _gains.Length - 1;
                _gainBar.Value = Math.Max(0, nearest);
            }
            _autoGain.Checked = s.GainTenths < 0;
            _ppm.Value = Math.Clamp(s.Ppm, -200, 200);
            _biasTee.Checked = s.BiasTee;
            UpdateGainText();
        }
        finally
        {
            _loadingView = false;
        }
    }

    private int[] Gains
    {
        set
        {
            if (value.Length > 0)
            {
                _gains = value;
                _gainBar.Maximum = value.Length - 1;
            }
        }
    }

    // ---- The dongle box beside Channels... --------------------------------------------------------

    private void FillDongleView()
    {
        _fillingDongleView = true;
        try
        {
            _dongleView.Items.Clear();
            int widest = _dongleView.Width;
            foreach (Radio r in _radios)
            {
                int n = r.Engine.Channels.Count;
                // Serial number first, so it's clear which stick is which (MrBungle, 2026-12-12: "is it 0222 or 0333?").
                string who = DongleName(r);
                string text = $"{who}: {r.CenterHz / 1e6:0.000} MHz, {n} ch";
                _dongleView.Items.Add(text);
                widest = Math.Max(widest, TextRenderer.MeasureText(text, _dongleView.Font).Width + 24);
            }
            _dongleView.DropDownWidth = Math.Min(widest, 500);
            if (_viewRadio != null)
            {
                _tip.SetToolTip(_dongleView, "Which dongle the waterfall, gain slider and meters show.\nShowing: " + _viewRadio.Label);
            }
            // Always show which dongle the waterfall, gain slider and meters belong to. A single-item
            // list is still useful (MrBungle, 2026-12-27: with the 4 channels on one dongle the selector
            // disappeared). The waterfall labels the single dongle itself too.
            _dongleView.Visible = _radios.Count > 0;
            if (_viewRadio != null)
            {
                _dongleView.SelectedIndex = _radios.IndexOf(_viewRadio);
            }
        }
        finally
        {
            _fillingDongleView = false;
        }
        ArrangeTopStrip();
    }

    private void OnDongleViewPicked()
    {
        if (_fillingDongleView || _dongleView.SelectedIndex < 0 || _dongleView.SelectedIndex >= _radios.Count)
        {
            return;
        }
        Radio r = _radios[_dongleView.SelectedIndex];
        RadioEngine.Channel? first = r.Engine.Channels.FirstOrDefault();
        if (first != null)
        {
            SetMonitor(first.FrequencyHz);
        }
        else
        {
            ShowRadio(r);
        }
    }

    // ---- Channel changes ----------------------------------------------------------------------------

    // Moves the tuning line: the tuned channel follows it; extra channels stay where they are.
    private void Tune(double hz)
    {
        double old = _settings.MonitorHz;
        if (Math.Abs(old - hz) < 1 && _settings.Channels.Any(c => Math.Abs(c - hz) < 1))
        {
            return;
        }
        // A channel within 1 kHz is the same channel: replace it with the exact frequency asked for, so typing
        // 931.2125 over a channel a double-click put at 931.2120 really moves it there.
        // MrBungle, 2026-12-24: a click on the waterfall (or a scroll on the frequency digits) used to drop the channel
        // that was shown before, so one stray click swapped 929.9375 for 929.9500. A saved frequency is never dropped
        // now: only a channel that was just tuned to and never saved gives way.
        bool oldIsSaved = _settings.SavedFrequencies.Any(f => Math.Abs(f.Hz - old) < 1000);
        _settings.Channels.RemoveAll(c => (!oldIsSaved && Math.Abs(c - old) < 1000) || Math.Abs(c - hz) < 1000);
        _settings.Channels.Add(hz);
        _settings.Channels.Sort();
        _settings.MonitorHz = hz;
        SyncRadios();
        SetMonitor(hz);
        _statusText.Text = oldIsSaved && Math.Abs(old - hz) >= 1000
            ? $"Tuned to {hz / 1e6:0.0000} MHz ({ChannelName(old)} keeps decoding; remove channels in Channels)"
            : $"Tuned to {hz / 1e6:0.0000} MHz";
    }

    // Channels window > right-click > Center the waterfall on this frequency. Unlike Tune, this never drops
    // the channel that was shown before; it only adds this one if it isn't decoded yet.
    private void CentreOnChannel(double hz)
    {
        if (!_settings.Channels.Any(c => Math.Abs(c - hz) < 1000))
        {
            AddChannel(hz);
        }
        double exact = _settings.Channels.OrderBy(c => Math.Abs(c - hz)).First();
        SetMonitor(exact);
        _freqDisplay.Hz = exact;
        _waterfall.ShowAround(exact, 300_000);
        _statusText.Text = $"Waterfall centred on {ChannelName(exact)}";
    }

    private void SetMonitor(double hz)
    {
        _settings.MonitorHz = hz;
        ApplyMonitor();
        _scope.Clear();
        UpdateMarkers();
    }

    private void AddChannel(double hz)
    {
        if (_settings.Channels.Any(c => Math.Abs(c - hz) < 1000))
        {
            return;
        }
        _settings.Channels.Add(hz);
        _settings.Channels.Sort();
        if (_settings.Channels.Count == 1)
        {
            _settings.MonitorHz = hz;
        }
        SyncRadios();
        UpdateMarkers();
        _statusText.Text = $"Decoding {(_settings.DecodePocsag ? "FLEX + POCSAG" : "FLEX")} on {hz / 1e6:0.0000} MHz ({_settings.Channels.Count} channels)";
    }

    private void RemoveChannel(double hz)
    {
        _settings.Channels.RemoveAll(c => Math.Abs(c - hz) < 1000);
        if (Math.Abs(_settings.MonitorHz - hz) < 1000 && _settings.Channels.Count > 0)
        {
            _settings.MonitorHz = _settings.Channels[0];
        }
        SyncRadios(allowRestart: false);
        UpdateMarkers();
    }

    private void SetBandwidth(double hz)
    {
        _settings.BandwidthHz = hz;
        foreach (WaterfallControl v in Views)
        {
            v.BandwidthHz = hz;
            v.Invalidate();
        }
        foreach (Radio r in _radios)
        {
            // Rebuild the channels with the new filter.
            r.Engine.BandwidthHz = hz;
            foreach (RadioEngine.Channel c in r.Engine.Channels.ToList())
            {
                r.Engine.RemoveChannel(c.FrequencyHz);
                r.Engine.AddChannel(c.FrequencyHz);
            }
        }
        ApplyMonitor();
        _statusText.Text = $"Channel bandwidth {hz / 1000:0.#} kHz";
    }

    // Tick saved frequencies to decode them all at once; wide sets are split across the dongles.
    private void PickChannels()
    {
        try
        {
            PickChannelsCore();
        }
        finally
        {
            _channelsButtonRefresh?.Invoke();
        }
    }

    private void PickChannelsCore()
    {
        using var form = new ChannelsForm(_settings.SavedFrequencies, _settings.Channels, _settings.SdrSampleRate, DongleCountForPlan(), _theme);
        form.FccSearchFactory = save => new FccSearchForm(_settings, _theme, save);
        form.CentreOn = CentreOnChannel;
        form.SaveToSettings = (hz, name) =>
        {
            SetSavedName(hz, name);
            _settings.Save();
            RefreshSavedFrequencies();
            RefreshFreqCells();
        };
        DialogResult answer = form.ShowDialog(this);
        if (form.Deleted.Count > 0)
        {
            foreach (double hz in form.Deleted)
            {
                _settings.SavedFrequencies.RemoveAll(x => Math.Abs(x.Hz - hz) < 1000);
                _settings.Channels.RemoveAll(c => Math.Abs(c - hz) < 1000);
            }
            _settings.Save();
            RefreshSavedFrequencies();
            if (answer != DialogResult.OK)
            {
                SyncRadios();
                UpdateMarkers();
            }
        }
        if (form.Renamed.Count > 0)
        {
            foreach (var (hz, name) in form.Renamed)
            {
                SetSavedName(hz, name);
            }
            _settings.Save();
            RefreshSavedFrequencies();
            RefreshFreqCells();
        }
        if (answer != DialogResult.OK)
        {
            return;
        }
        foreach (SavedFrequency f in form.Added)
        {
            _settings.SavedFrequencies.RemoveAll(x => Math.Abs(x.Hz - f.Hz) < 1);
            _settings.SavedFrequencies.Add(f);
        }
        if (form.Added.Count > 0)
        {
            RefreshSavedFrequencies();
        }
        _settings.Channels = form.Selected.Distinct().OrderBy(h => h).ToList();
        if (_settings.Channels.Count > 0 && !_settings.Channels.Any(c => Math.Abs(c - _settings.MonitorHz) < 1000))
        {
            _settings.MonitorHz = _settings.Channels[0];
        }
        SyncRadios();
        UpdateMarkers();
        // Just the count: a list of 20+ names across the status bar was unreadable (MrBungle, 2026-12-22).
        int count = _settings.Channels.Count;
        _statusText.Text = count == 0 ? "No channels ticked." : count == 1 ? $"Decoding 1 channel: {ChannelName(_settings.Channels[0])}" : $"Decoding {count} channels";
        WarnIfShort(DonglePlan.Groups(_settings.Channels, _settings.SdrSampleRate));
    }

    // Keeps every channel inside a dongle's band, away from the centre spike the RTL-SDR has at 0 Hz.
    private void EnsureCoverage() => SyncRadios();

    // Dragging the waterfall past its edge moves the shown dongle.
    private void SetCentre(double hz)
    {
        if (_viewRadio != null)
        {
            TuneRadio(_viewRadio, hz);
        }
        else
        {
            SetViewCentre(hz);
        }
        FillDongleView();
    }

    private static string DongleName(Radio r) =>
        DeviceCache.TryGetValue(r.Index, out var d) && d.Serial.Length > 0 ? "SN " + d.Serial : $"Dongle {r.Number}";

    // Labels each dongle's stretch of the waterfall with its serial number (split halfway between centres).
    private void UpdateSections()
    {
        var sections = new List<WaterfallControl.Section>();
        if (Combined)
        {
            List<Radio> sorted = _radios.OrderBy(r => r.CenterHz).ToList();
            for (int i = 0; i < sorted.Count; i++)
            {
                Radio r = sorted[i];
                double low = i == 0 ? r.CenterHz - r.Engine.SampleRate / 2 : (sorted[i - 1].CenterHz + r.CenterHz) / 2;
                double high = i == sorted.Count - 1 ? r.CenterHz + r.Engine.SampleRate / 2 : (r.CenterHz + sorted[i + 1].CenterHz) / 2;
                sections.Add(new WaterfallControl.Section(low, high, DongleName(r)));
            }
        }
        else if (_viewRadio != null)
        {
            Radio r = _viewRadio;
            sections.Add(new WaterfallControl.Section(r.CenterHz - r.Engine.SampleRate / 2, r.CenterHz + r.Engine.SampleRate / 2, DongleName(r)));
        }
        _waterfall.Sections = sections;
    }

    private void UpdateMarkers()
    {
        UpdateSections();
        var synced = new HashSet<double>();
        foreach (RadioEngine.Channel c in AllRadioChannels)
        {
            if (c.Synced)
            {
                synced.Add(c.FrequencyHz);
            }
        }
        double tuned = _settings.Channels.Any(c => Math.Abs(c - _settings.MonitorHz) < 1000) ? _settings.MonitorHz : double.NaN;
        var markers = _settings.Channels
            .Select(c => new WaterfallControl.Marker(c, synced.Contains(c), Math.Abs(c - _settings.MonitorHz) < 1000, ChannelName(c)))
            .ToList();
        foreach (WaterfallControl v in Views)
        {
            v.TunedHz = tuned;
            v.Markers = markers;
            v.Invalidate();
        }
        if (!double.IsNaN(tuned) && !_freqDisplay.Focused)
        {
            _freqDisplay.Hz = tuned;
        }
        _radioInfo.Text = _settings.Channels.Count == 0
            ? "Click the waterfall on a FLEX signal to tune and decode it"
            : $"{_settings.Channels.Count} channel{(_settings.Channels.Count == 1 ? "" : "s")} decoding.";
    }

    // ---- Combined waterfall (0.10.4) ---------------------------------------------------------------------
    // With several dongles the waterfall can show all of them side by side: one wide row is stitched from each
    // dongle's latest row. Where two dongles overlap, the one whose centre is nearer wins, and each dongle's
    // own centre spike is covered by a neighbour when one sees that spot.

    private bool Combined => _settings.CombinedWaterfall && _radios.Count > 1;
    private double _combLow, _combHigh;
    private int[]? _combRadio;
    private int[]? _combBin;
    private int _combRowLength;
    private bool _combShown;
    private string _combKey = "";

    private void ApplyCombinedLayout(bool force)
    {
        if (!Combined)
        {
            if (_combShown || force)
            {
                _combShown = false;
                _combRadio = null;
                double centre = _viewRadio?.CenterHz ?? _settings.CenterHz;
                foreach (WaterfallControl v in Views)
                {
                    v.Segments = Array.Empty<(double, double)>();
                    v.SampleRate = _settings.SdrSampleRate;
                    v.CenterHz = centre;
                    v.Clear();
                    v.ResetView();
                }
                SyncZoomBar();
            }
            return;
        }
        if (_radios.Any(r => r.Engine.SampleRate <= 0 || r.CenterHz <= 0))
        {
            return;
        }
        // 0.10.6: dongles that don't touch leave black gaps; squeeze them out by only showing the frequencies
        // some dongle actually sees (Segments), drawn back to back with a break mark on the axis.
        var spans = _radios.Select(r => (Low: r.CenterHz - r.Engine.SampleRate / 2, High: r.CenterHz + r.Engine.SampleRate / 2))
            .OrderBy(x => x.Low).ToList();
        var segments = new List<(double Low, double High)>();
        foreach (var sp in spans)
        {
            if (segments.Count > 0 && sp.Low <= segments[^1].High)
            {
                segments[^1] = (segments[^1].Low, Math.Max(segments[^1].High, sp.High));
            }
            else
            {
                segments.Add(sp);
            }
        }
        double total = segments.Sum(x => x.High - x.Low);
        double low = segments[0].Low;
        double high = low + total;
        string key = string.Join(",", _radios.Select(r => r.CenterHz.ToString("0") + "/" + r.Engine.SampleRate.ToString("0")));
        if (!force && _combShown && key == _combKey)
        {
            return;
        }
        _combKey = key;
        _combShown = true;
        _combLow = low;
        _combHigh = high;
        _combRadio = null;
        foreach (WaterfallControl v in Views)
        {
            v.Segments = segments;
            v.SampleRate = high - low;
            v.CenterHz = (low + high) / 2;
            v.Clear();
            v.ResetView();
        }
        SyncZoomBar();
    }

    private void BuildCombinedMap(int rowLength)
    {
        double rate = _radios[0].Engine.SampleRate;
        double binHz = rate / rowLength;
        int n = (int)Math.Ceiling((_combHigh - _combLow) / binHz);
        _combRadio = new int[n];
        _combBin = new int[n];
        _combRowLength = rowLength;
        for (int i = 0; i < n; i++)
        {
            double hz = _waterfall.Real(_combLow + (i + 0.5) * binHz);
            int best = -1;
            int bin = 0;
            double bestScore = double.MaxValue;
            for (int k = 0; k < _radios.Count; k++)
            {
                Radio r = _radios[k];
                double half = r.Engine.SampleRate / 2;
                double off = hz - r.CenterHz;
                if (Math.Abs(off) >= half)
                {
                    continue;
                }
                double score = Math.Abs(off) + (Math.Abs(off) < 20_000 ? 10e6 : 0) + (Math.Abs(off) > half * 0.9 ? 5e6 : 0);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = k;
                    bin = (int)((off + half) / r.Engine.SampleRate * rowLength);
                }
            }
            _combRadio[i] = best;
            _combBin[i] = Math.Clamp(bin, 0, rowLength - 1);
        }
    }

    private float[]? ComposeCombinedRow()
    {
        float[]? first = _radios[0].LastRow ?? _viewRadio?.LastRow;
        if (first == null)
        {
            return null;
        }
        if (_combRadio == null || _combRowLength != first.Length)
        {
            BuildCombinedMap(first.Length);
        }
        var row = new float[_combRadio!.Length];
        float floor = -200;
        for (int i = 0; i < row.Length; i++)
        {
            int k = _combRadio[i];
            float[]? src = k >= 0 ? _radios[k].LastRow : null;
            row[i] = src != null && src.Length == _combRowLength ? src[_combBin![i]] : floor;
        }
        return row;
    }

    // ---- 100 ms UI timer ------------------------------------------------------------------------------

    private void RadioTick()
    {
        Radio? view = _viewRadio;
        bool any = false;
        bool combined = Combined;
        if (combined)
        {
            ApplyCombinedLayout(force: false);
        }
        foreach (Radio r in _radios)
        {
            while (r.Rows.TryDequeue(out float[]? row))
            {
                r.LastRow = row;
                TrackPegged(r, row);
                if (r == view)
                {
                    float[] shown = combined ? ComposeCombinedRow() ?? row : row;
                    _waterfall.AddRow(shown);
                    _spectrumView.AddRow(shown);
                    any = true;
                }
            }
        }
        if (view == null)
        {
            return;
        }
        RadioEngine engine = view.Engine;
        if (any)
        {
            UpdateMarkers();
        }
        // ADC bar: RMS level of the raw samples; red with "overload" when samples hit the ends of the range.
        _adc.Value = (float)Math.Min(1, engine.AdcRms * 2.5);
        bool overload = engine.AdcClipped > 0.0005;
        _adc.Caption = overload ? "ADC overload" : $"ADC {engine.AdcPeak * 100:0}%";
        _adc.Alert = overload;

        // Signal bar: the monitored channel's signal-to-noise ratio, 0-40 dB across the bar. Uses the strongest
        // ~5 ms of each reading (pages are bursts) and holds the peak for about a second, then falls back.
        Radio? holder = RadioFor(_settings.MonitorHz);
        RadioEngine.Channel? monitored = holder?.Engine.Channels.FirstOrDefault(c => Math.Abs(c.FrequencyHz - _settings.MonitorHz) < 1000);
        if (holder != null && monitored != null && holder.LastRow != null)
        {
            double noise = SignalMeter.NoiseInChannelDb(holder.LastRow, holder.Engine.SampleRate, monitored.NoiseBandwidthHz, holder.Engine.SpectrumBlocksPerRow);
            double snr = SignalMeter.SnrDb(monitored.PeakPowerDb, noise);
            DateTime now = DateTime.Now;
            if (snr >= _snrHold || (now - _snrHoldAt).TotalSeconds > 1.0)
            {
                _snrHold = (now - _snrHoldAt).TotalSeconds > 1.0 && snr < _snrHold ? Math.Max(snr, _snrHold - 3) : snr;
                _snrHoldAt = snr >= _snrHold ? now : _snrHoldAt;
            }
            _level.Value = (float)(_snrHold / 40);
            _level.Caption = $"{_snrHold:0} dB  {monitored.FrequencyHz / 1e6:0.0000}";
        }
        else
        {
            _level.Value = 0;
            _level.Caption = "no channel";
        }
        UpdateLoadText();
        LogNewDrops();
        int dropped = _radios.Sum(r => r.Engine.Dropped);
        if (dropped > 0)
        {
            _statusText.Text = $"Fell behind: {dropped} radio blocks skipped";
            _statusText.ToolTipText = "The computer couldn't keep up for a moment and skipped some radio data. Fewer channels or dongles will help.";
        }
    }

    // ---- Radio > Dongles... ------------------------------------------------------------------------------

    private bool _openingDongles;

    private async void ShowDongles()
    {
        if (_openingDongles)
        {
            return;
        }
        _openingDongles = true;
        List<(int Index, string Label, string Key)> list;
        try
        {
            string before = _statusText.Text;
            _statusText.Text = "Looking for dongles...";
            list = await DongleListAsync(recent: true);
            _statusText.Text = before;
        }
        finally
        {
            _openingDongles = false;
        }
        if (IsDisposed)
        {
            return;
        }
        Action<string>? biasNote = null;
        using var form = new Form
        {
            Text = "Dongles",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            Size = new Size(640, 400),
            MinimumSize = new Size(480, 300),
            Font = new Font("Segoe UI", 9f),
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        WindowMemory.Attach(form, "Dongles");
        var help = new Label
        {
            Dock = DockStyle.Top,
            Height = 64,
            Padding = new Padding(10, 8, 10, 0),
            UseMnemonic = false,
            Text = "The dongle picked in the Input menu is always used. Tick more to cover channels that are more than " +
                   $"{DonglePlan.GroupSpan(_settings.SdrSampleRate) / 1e6:0.0} MHz apart: PagerView splits your channels across them " +
                   "and only starts the ones it needs. Each dongle keeps its own gain, PPM and Bias-T (Bias-T switches the moment you tick it)."
        };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Use", FillWeight = 12 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dongle", ReadOnly = true, FillWeight = 58 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PPM", FillWeight = 12 });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Bias-T", FillWeight = 14 });
        int main = list.Count == 0 ? -1 : Math.Clamp(_settings.SdrIndex, 0, list.Count - 1);
        var settings = new List<DongleSetting>();
        for (int i = 0; i < list.Count; i++)
        {
            DongleSetting s = SettingFor(list[i].Key, list[i].Label, i == main);
            settings.Add(s);
            int row = grid.Rows.Add(i == main || s.Use, list[i].Label + (i == main ? "  (Input menu, always used)" : ""), s.Ppm.ToString(), s.BiasTee);
            if (i == main)
            {
                grid.Rows[row].Cells[0].ReadOnly = true;
            }
        }
        // Bias-T switches the moment the box is ticked, like SDR# (MrBungle 2026-12-14): a running dongle gets it
        // straight away; one that isn't running is opened for a moment just to set it.
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell?.ColumnIndex == 3)
            {
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        grid.CellValueChanged += (_, e) =>
        {
            if (e.ColumnIndex != 3 || e.RowIndex < 0 || e.RowIndex >= settings.Count)
            {
                return;
            }
            bool on = grid.Rows[e.RowIndex].Cells[3].Value is true;
            settings[e.RowIndex].BiasTee = on;
            _settings.Save();
            string result = SetBiasTeeNow(list[e.RowIndex].Index, list[e.RowIndex].Label, settings[e.RowIndex], on);
            _statusText.Text = result;
            biasNote?.Invoke(result);
        };
        // Only real duplicates count (a dongle whose serial couldn't be read is not a duplicate).
        var dupes = list.Where(d => d.Key.StartsWith("pos:", StringComparison.Ordinal) && !d.Key.EndsWith(":", StringComparison.Ordinal)).ToList();
        var note = new Label
        {
            Dock = DockStyle.Bottom,
            Height = dupes.Count > 1 ? 58 : 24,
            Padding = new Padding(10, 4, 10, 0),
            UseMnemonic = false,
            ForeColor = dupes.Count > 1 ? Color.OrangeRed : _theme.DimText,
            Text = list.Count == 0 ? "No RTL-SDR dongle found. Plug them in and close SDR#."
                : dupes.Count > 1 ? $"{dupes.Count} dongles share the same serial number, so after a replug they may swap places. " +
                                    "Select one and press Change serial... to give it its own."
                : $"{list.Count} dongle(s) found." + (_running ? " PagerView restarts the radio by itself when you press OK." : "")
        };
        biasNote = text => { note.ForeColor = _theme.DimText; note.Text = text; };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(6) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 80 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
        var serial = new Button { Text = "Change serial...", AutoSize = true, Margin = new Padding(3, 3, 24, 3) };
        Tips.Fast().SetToolTip(serial, "Give the selected dongle its own serial number (written to its EEPROM, like rtl_eeprom -s)");
        serial.Click += (_, _) =>
        {
            if (grid.CurrentRow == null || grid.CurrentRow.Index >= list.Count)
            {
                form.DialogResult = DialogResult.Cancel;
                BeginInvoke(() => RunSerialWizard());
                return;
            }
            int pick = grid.CurrentRow.Index;
            form.DialogResult = DialogResult.Cancel;
            BeginInvoke(() => RunSerialWizard(pick));
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(serial);
        form.Controls.Add(grid);
        form.Controls.Add(note);
        form.Controls.Add(buttons);
        form.Controls.Add(help);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        _theme.Apply(form);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        grid.EndEdit();
        for (int i = 0; i < settings.Count; i++)
        {
            DongleSetting s = settings[i];
            if (i != main)
            {
                s.Use = grid.Rows[i].Cells[0].Value is true;
            }
            if (int.TryParse(grid.Rows[i].Cells[2].Value?.ToString(), out int ppm))
            {
                s.Ppm = Math.Clamp(ppm, -200, 200);
            }
            s.BiasTee = grid.Rows[i].Cells[3].Value is true;
        }
        _settings.Save();
        if (_viewRadio != null)
        {
            LoadViewSettings();
        }
        int use = settings.Count(s => s.Use);
        _statusText.Text = $"{use} dongle{(use == 1 ? "" : "s")} set up.";
        if (_running && UsingSdr)
        {
            // Apply the change straight away: restart the radio side with the new set of dongles.
            _statusText.Text += " Restarting the radio to use the change...";
            RestartSdrSoon();
        }
    }

    // Radio > Dongles: the Bias-T tick takes effect at once.
    private string SetBiasTeeNow(int index, string label, DongleSetting setting, bool on)
    {
        string what = on ? "on" : "off";
        Radio? running = _radios.FirstOrDefault(r => r.Index == index);
        if (running != null)
        {
            running.Setting.BiasTee = on;
            if (running == _viewRadio)
            {
                _loadingView = true;
                try
                {
                    _biasTee.Checked = on;
                    _settings.BiasTee = on;
                }
                finally
                {
                    _loadingView = false;
                }
            }
            return running.Sdr.SetBiasTee(on) ? $"Bias-T {what}: {label}." : $"{label} did not accept the Bias-T setting.";
        }
        try
        {
            using var sdr = new RtlSdr();
            sdr.Open(index, (uint)_settings.SdrSampleRate);
            return sdr.SetBiasTee(on) ? $"Bias-T {what}: {label}." : $"{label} did not accept the Bias-T setting.";
        }
        catch (Exception ex)
        {
            return $"Couldn't switch Bias-T on {label} now ({FirstLine(ex.Message)}). It's saved and takes effect when the dongle starts.";
        }
    }

    private void UpdateLoadText()
    {
        DateTime now = DateTime.UtcNow;
        if ((now - _loadAt).TotalSeconds < 1)
        {
            return;
        }
        TimeSpan cpu;
        using (var me = System.Diagnostics.Process.GetCurrentProcess())
        {
            cpu = me.TotalProcessorTime;
        }
        if (_loadAt != DateTime.MinValue && _radios.Count > 0)
        {
            double wall = (now - _loadAt).TotalSeconds;
            double percent = (cpu - _loadCpu).TotalSeconds / wall / Environment.ProcessorCount * 100;
            Radio busiest = _radios.OrderByDescending(r => r.Engine.Load).First();
            double load = busiest.Engine.Load * 100;
            _loadText.Text = $"CPU {percent:0}%";
            _loadText.ForeColor = load > 90 ? Color.OrangeRed : load > 70 ? Color.DarkOrange : _theme.Text;
            // Red when the busiest dongle needs over 90% of real time or the whole PC is over 80% busy.
            bool hot = load > 90 || percent > 80, warm = load > 70 || percent > 60;
            _cpuLabel.Text = $"CPU {percent:0}%";
            _cpuLabel.ForeColor = hot ? Color.FromArgb(235, 40, 40) : warm ? Color.DarkOrange : _theme.Text;
            int channels = _settings.Channels.Count;
            _loadText.ToolTipText =
                $"PagerView is using {percent:0}% of this computer's processor ({Environment.ProcessorCount} cores).\n" +
                (_radios.Count > 1 ? $"Busiest dongle ({busiest.Label}) " : "The radio ") +
                $"needs {load:0}% of real time to process its {busiest.Engine.Channels.Count} channel(s).\n" +
                (load > 90 ? "That's close to the limit: pages may be lost. Remove a channel or two." :
                 load > 70 ? "Getting busy, but still keeping up." :
                 $"Plenty of room for more channels (you have {channels}).");
            _cpuTip.SetToolTip(_cpuLabel, _loadText.ToolTipText);
        }
        else if (_radios.Count == 0)
        {
            _loadText.Text = "";
            _cpuLabel.Text = "CPU --";
            _cpuLabel.ForeColor = _theme.DimText;
        }
        _loadAt = now;
        _loadCpu = cpu;
    }
}
