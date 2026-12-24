// Produced by MrBungle
// 2026-12-24

namespace PagerScope.App;

// Overload backoff (0.10.12): next to strong transmitters the ADC goes into the red even with the LNA off, and an
// overloaded dongle garbles pages. When a dongle's samples keep hitting the ends of the range for 3 seconds, its gain
// is lowered one step (Auto gain is switched to a fixed gain first), until it's out of the red. Each step is noted in
// dongle-log.txt. Settings > Radio can turn it off.
public sealed partial class MainForm
{
    private const double OverloadClip = 0.0005;    // same line as the red "ADC overload" on the bar
    private const int OverloadSeconds = 3;
    private const int StartTenthsFromAuto = 297;   // leaving Auto gain: start a little under the top of the table
    private DateTime _overloadCheckUtc = DateTime.UtcNow;
    private readonly Dictionary<Radio, int> _overloadSeconds = new();

    private void CheckOverload()
    {
        DateTime now = DateTime.UtcNow;
        if ((now - _overloadCheckUtc).TotalSeconds < 1)
        {
            return;
        }
        _overloadCheckUtc = now;
        if (!_settings.OverloadBackoff || !_running)
        {
            _overloadSeconds.Clear();
            return;
        }
        foreach (Radio r in _radios.ToList())
        {
            int secs = r.Engine.AdcClipped > OverloadClip ? _overloadSeconds.GetValueOrDefault(r) + 1 : 0;
            _overloadSeconds[r] = secs;
            if (secs >= OverloadSeconds)
            {
                _overloadSeconds[r] = 0;
                StepGainDown(r);
            }
        }
        foreach (Radio gone in _overloadSeconds.Keys.Where(k => !_radios.Contains(k)).ToList())
        {
            _overloadSeconds.Remove(gone);
        }
    }

    private void StepGainDown(Radio r)
    {
        int[] table = r.Sdr.Gains.Length > 0 ? r.Sdr.Gains : _gains;
        if (table.Length == 0)
        {
            return;
        }
        int current = r.Setting.GainTenths;
        int next;
        if (current < 0)
        {
            // Auto gain (the tuner's own AGC) is still overloading: switch to a fixed gain just under the top.
            next = table.Where(g => g <= StartTenthsFromAuto).DefaultIfEmpty(table[0]).Max();
        }
        else
        {
            int lower = table.Where(g => g < current).DefaultIfEmpty(-1).Max();
            if (lower < 0)
            {
                _statusText.Text = $"Dongle {r.Label} is still overloaded at the lowest gain: the signal is very strong. Try a smaller antenna or an attenuator.";
                return;
            }
            next = lower;
        }
        r.Setting.GainTenths = next;
        r.Sdr.SetGain(next, _settings.DigitalAgc);
        string was = current < 0 ? "Auto" : $"{current / 10.0:0.0} dB";
        string text = $"Dongle {r.Label} was overloaded: gain lowered from {was} to {next / 10.0:0.0} dB";
        LogRecovery(text);
        _statusText.Text = text;
        if (r == _viewRadio || _radios.Count == 1)
        {
            // Show it on the Gain slider. LoadViewSettings sets the slider before Auto, so ApplyGain keeps this value.
            LoadViewSettings();
        }
        _settings.Save();
    }
}
