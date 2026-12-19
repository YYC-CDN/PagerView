// Produced by MrBungle
// 2026-12-10

using System.Runtime.InteropServices;
using System.Text;

namespace PagerScope.App;

// Thin wrapper over rtlsdr.dll (the RTL-SDR Blog build, which supports the V4's R828D tuner as well as
// older dongles). Uses the same WinUSB driver that SDR# uses (installed with Zadig).
public sealed class RtlSdr : IDisposable
{
    private const string Dll = "rtlsdr.dll";

    [DllImport(Dll)] private static extern uint rtlsdr_get_device_count();
    [DllImport(Dll)] private static extern IntPtr rtlsdr_get_device_name(uint index);
    [DllImport(Dll)] private static extern int rtlsdr_get_device_usb_strings(uint index, byte[] manufact, byte[] product, byte[] serial);
    [DllImport(Dll)] private static extern int rtlsdr_open(out IntPtr dev, uint index);
    [DllImport(Dll)] private static extern int rtlsdr_close(IntPtr dev);
    [DllImport(Dll)] private static extern int rtlsdr_set_center_freq(IntPtr dev, uint freq);
    [DllImport(Dll)] private static extern int rtlsdr_set_freq_correction(IntPtr dev, int ppm);
    [DllImport(Dll)] private static extern int rtlsdr_set_sample_rate(IntPtr dev, uint rate);
    [DllImport(Dll)] private static extern int rtlsdr_get_tuner_gains(IntPtr dev, [Out] int[]? gains);
    [DllImport(Dll)] private static extern int rtlsdr_set_tuner_gain_mode(IntPtr dev, int manual);
    [DllImport(Dll)] private static extern int rtlsdr_set_tuner_gain(IntPtr dev, int gain);
    [DllImport(Dll)] private static extern int rtlsdr_set_agc_mode(IntPtr dev, int on);
    [DllImport(Dll)] private static extern int rtlsdr_set_bias_tee(IntPtr dev, int on);
    [DllImport(Dll)] private static extern int rtlsdr_reset_buffer(IntPtr dev);
    [DllImport(Dll)] private static extern int rtlsdr_read_sync(IntPtr dev, byte[] buf, int len, out int nRead);
    [DllImport(Dll)] private static extern int rtlsdr_read_eeprom(IntPtr dev, byte[] data, byte offset, ushort len);
    [DllImport(Dll)] private static extern int rtlsdr_write_eeprom(IntPtr dev, byte[] data, byte offset, ushort len);

    private IntPtr _dev;
    private Thread? _thread;
    private volatile bool _running;

    public static List<string> DeviceNames()
    {
        var names = new List<string>();
        uint count;
        try
        {
            count = rtlsdr_get_device_count();
        }
        catch (DllNotFoundException)
        {
            return names;
        }
        for (uint i = 0; i < count; i++)
        {
            string name = Marshal.PtrToStringAnsi(rtlsdr_get_device_name(i)) ?? "RTL-SDR";
            var m = new byte[256];
            var p = new byte[256];
            var s = new byte[256];
            string label = name;
            if (rtlsdr_get_device_usb_strings(i, m, p, s) == 0)
            {
                string product = CString(p);
                string serial = CString(s);
                label = (product.Length > 0 ? product : name) + (serial.Length > 0 ? " SN " + serial : "");
            }
            names.Add($"{label} (#{i + 1})");
        }
        return names;
    }

    // Every dongle plugged in: its index, label for menus and USB serial number ("" if it has none).
    // Ok is false when the USB strings could not be read (the dongle is open in this or another program).
    public static List<(int Index, string Label, string Serial, bool Ok)> Devices()
    {
        var list = new List<(int, string, string, bool)>();
        uint count;
        try
        {
            count = rtlsdr_get_device_count();
        }
        catch (DllNotFoundException)
        {
            return list;
        }
        for (uint i = 0; i < count; i++)
        {
            // Every rtlsdr.dll call starts USB from scratch, which is slow when a faulty device sits on the
            // bus, so the chip name is only asked for when the USB strings don't give a product name.
            var m = new byte[256];
            var p = new byte[256];
            var s = new byte[256];
            string serial = "";
            bool ok = rtlsdr_get_device_usb_strings(i, m, p, s) == 0;
            string product = ok ? CString(p) : "";
            string name = product.Length > 0 ? product : Marshal.PtrToStringAnsi(rtlsdr_get_device_name(i)) ?? "RTL-SDR";
            string label = name;
            if (ok)
            {
                serial = CString(s);
                label = name + (serial.Length > 0 ? " SN " + serial : "");
            }
            list.Add(((int)i, $"{label} (#{i + 1})", serial, ok));
        }
        return list;
    }

    // Changes a dongle's USB serial number in its EEPROM, like rtl_eeprom -s (MrBungle, 2026-12-11), so
    // several dongles can be told apart. The dongle must not be in use. Only the serial's characters are
    // rewritten, and only to a serial of the same length, so the rest of the EEPROM layout is untouched;
    // librtlsdr writes only the bytes that differ. A copy of the old EEPROM is saved to backupPath first.
    // Returns the old serial. The new one shows after the dongle is unplugged and plugged back in.
    public static string ChangeSerial(int index, string newSerial, string backupPath)
    {
        int r = rtlsdr_open(out IntPtr dev, (uint)index);
        if (r < 0 || dev == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Could not open dongle #{index + 1} (error {r}). Press Stop and close SDR# or any other program using it.");
        }
        try
        {
            var data = new byte[256];
            if (rtlsdr_read_eeprom(dev, data, 0, (ushort)data.Length) < 0)
            {
                throw new InvalidOperationException("Could not read the dongle's EEPROM.");
            }
            if (data[0] != 0x28 || data[1] != 0x32)
            {
                throw new InvalidOperationException("This dongle's EEPROM is not in the usual RTL-SDR layout, so PagerView will not change it.");
            }
            // Header is 9 bytes, then three USB string descriptors: manufacturer, product, serial.
            int pos = 9;
            for (int k = 0; k < 2; k++)
            {
                if (pos + 1 >= data.Length || data[pos + 1] != 0x03 || data[pos] < 2)
                {
                    throw new InvalidOperationException("Could not find the serial number in the EEPROM.");
                }
                pos += data[pos];
            }
            int len = data[pos];
            if (pos + len > data.Length || data[pos + 1] != 0x03 || len < 4 || len % 2 != 0)
            {
                throw new InvalidOperationException("Could not find the serial number in the EEPROM.");
            }
            int chars = (len - 2) / 2;
            string old = Encoding.Unicode.GetString(data, pos + 2, len - 2);
            if (newSerial.Length != chars)
            {
                throw new ArgumentException($"The new serial must be {chars} characters long, like the old one ({old}).");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            File.WriteAllBytes(backupPath, data);
            byte[] bytes = Encoding.Unicode.GetBytes(newSerial);
            Array.Copy(bytes, 0, data, pos + 2, bytes.Length);
            if (rtlsdr_write_eeprom(dev, data, 0, (ushort)data.Length) < 0)
            {
                throw new InvalidOperationException("Writing the EEPROM failed. The old contents are saved in " + backupPath);
            }
            // Read it back to be sure the new number is really there.
            var check = new byte[256];
            if (rtlsdr_read_eeprom(dev, check, 0, (ushort)check.Length) < 0 || !check.AsSpan(0, pos + len).SequenceEqual(data.AsSpan(0, pos + len)))
            {
                throw new InvalidOperationException("The new serial did not read back correctly. The old contents are saved in " + backupPath);
            }
            return old;
        }
        finally
        {
            rtlsdr_close(dev);
        }
    }

    private static string CString(byte[] b)
    {
        int n = Array.IndexOf(b, (byte)0);
        return Encoding.ASCII.GetString(b, 0, n < 0 ? b.Length : n).Trim();
    }

    // Raw unsigned 8-bit I/Q blocks, on the USB reader thread.
    public event Action<byte[], int>? DataAvailable;

    public event Action<string>? Stopped;

    public bool IsOpen => _dev != IntPtr.Zero;

    // Name for the start-up log.
    public string Label { get; set; } = "dongle";

    // Available gains in tenths of a dB.
    public int[] Gains { get; private set; } = Array.Empty<int>();

    public void Open(int index, uint sampleRate)
    {
        Close();
        int r = rtlsdr_open(out _dev, (uint)index);
        if (r < 0 || _dev == IntPtr.Zero)
        {
            _dev = IntPtr.Zero;
            throw new InvalidOperationException(
                $"PagerView couldn't open this dongle (error {r}).\n\n" +
                "Most of the time that means another program already has it, like SDR# or a second copy of PagerView. " +
                "Close that program and press Start again.\n\n" +
                "If it was working a minute ago, unplug it, plug it back in, and try again.\n\n" +
                "If this dongle has never worked on this PC, Windows needs the WinUSB driver for it. " +
                "Run Zadig, pick the dongle and install WinUSB. It's the same one-time step SDR# needs.");
        }
        Check(rtlsdr_set_sample_rate(_dev, sampleRate), "set the sample rate");
        int n = rtlsdr_get_tuner_gains(_dev, null);
        if (n > 0)
        {
            var g = new int[n];
            rtlsdr_get_tuner_gains(_dev, g);
            Gains = g;
        }
    }

    public void SetFrequency(double hz) => Check(rtlsdr_set_center_freq(_dev, (uint)Math.Round(hz)), "tune");

    public void SetPpm(int ppm)
    {
        // The driver returns an error when the value does not change; that is harmless.
        rtlsdr_set_freq_correction(_dev, ppm);
    }

    // gainTenths < 0 = the tuner's own automatic gain. The RTL2832's digital AGC is a separate
    // "extra boost" (off by default, like SDR#): it multiplies the samples after the converter, so
    // it often pushes them into overload; 0.9.6 and older always switched it on with Auto gain.
    public void SetGain(int gainTenths, bool digitalAgc = false)
    {
        if (gainTenths < 0)
        {
            rtlsdr_set_tuner_gain_mode(_dev, 0);
        }
        else
        {
            rtlsdr_set_tuner_gain_mode(_dev, 1);
            rtlsdr_set_tuner_gain(_dev, gainTenths);
        }
        rtlsdr_set_agc_mode(_dev, digitalAgc ? 1 : 0);
    }

    public bool SetBiasTee(bool on)
    {
        try
        {
            return rtlsdr_set_bias_tee(_dev, on ? 1 : 0) == 0;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    // Last time real samples arrived (not silence, not a stuck flat line). Watched by the main window's
    // receiver recovery (0.10.8, MrBungle 2026-12-15): a dongle that browns out on a hub can stay listed by
    // Windows but stop streaming, or stream a flat line.
    public DateTime LastLiveUtc { get; private set; } = DateTime.UtcNow;

    public void Start()
    {
        if (_dev == IntPtr.Zero || _running)
        {
            return;
        }
        rtlsdr_reset_buffer(_dev);
        LastLiveUtc = DateTime.UtcNow;
        _running = true;
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = "RTL-SDR reader", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void ReadLoop()
    {
        // 256 KiB = about 55 ms at 2.4 Msps.
        const int Length = 256 * 1024;
        string reason = "";
        bool gotData = false, gotLive = false;
        while (_running)
        {
            var buffer = new byte[Length];
            int r = rtlsdr_read_sync(_dev, buffer, Length, out int read);
            if (r < 0)
            {
                reason = $"USB read failed (error {r}). Was the dongle unplugged?";
                break;
            }
            if (read > 0 && !gotData)
            {
                gotData = true;
                StartupLog.Mark($"First samples from {Label}");
            }
            if (read > 0)
            {
                // Any spread in the 8-bit samples means the tuner is alive (noise alone gives several counts).
                int lo = 255, hi = 0;
                for (int i = 0; i < read; i += 97)
                {
                    int b = buffer[i];
                    if (b < lo) { lo = b; }
                    if (b > hi) { hi = b; }
                }
                if (hi - lo > 3)
                {
                    LastLiveUtc = DateTime.UtcNow;
                    if (!gotLive)
                    {
                        gotLive = true;
                        StartupLog.Mark($"Live signal from {Label}");
                    }
                }
                DataAvailable?.Invoke(buffer, read);
            }
        }
        _running = false;
        Stopped?.Invoke(reason);
    }

    public void Close()
    {
        _running = false;
        _thread?.Join(2000);
        _thread = null;
        if (_dev != IntPtr.Zero)
        {
            rtlsdr_close(_dev);
            _dev = IntPtr.Zero;
        }
    }

    private static void Check(int result, string what)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"The dongle opened, but it wouldn't {what} (error {result}).\n\n" +
                "Unplug it, plug it back in, and press Start again. If it keeps happening, try another USB port.");
        }
    }

    public void Dispose() => Close();
}
