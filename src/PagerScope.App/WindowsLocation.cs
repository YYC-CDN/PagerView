// Produced by MrBungle
// 2026-12-21

using System.Diagnostics;
using System.Globalization;

namespace PagerScope.App;

// Asks Windows' own location service where this PC is (Wi-Fi based on most desktops and laptops). PagerView has no
// Windows SDK reference, so it asks through Windows PowerShell, which can reach the location API on every Windows
// 10 and 11 PC. Nothing goes to any server from PagerView; Windows answers from its own location service.
public static class WindowsLocation
{
    private const string Script =
        "$ErrorActionPreference='Stop';" +
        "Add-Type -AssemblyName System.Runtime.WindowsRuntime;" +
        "$null=[Windows.Devices.Geolocation.Geolocator,Windows.Devices.Geolocation,ContentType=WindowsRuntime];" +
        "$g=New-Object Windows.Devices.Geolocation.Geolocator;" +
        "$m=([System.WindowsRuntimeSystemExtensions].GetMethods()|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0].MakeGenericMethod([Windows.Devices.Geolocation.Geoposition]);" +
        "$t=$m.Invoke($null,@($g.GetGeopositionAsync()));" +
        "if($t.Wait(15000)){$c=$t.Result.Coordinate;$p=$c.Point.Position;" +
        "[Console]::Out.WriteLine(('OK {0} {1} {2}' -f $p.Latitude.ToString([Globalization.CultureInfo]::InvariantCulture),$p.Longitude.ToString([Globalization.CultureInfo]::InvariantCulture),[int]$c.Accuracy))}" +
        "else{[Console]::Out.WriteLine('TIMEOUT')}";

    public static async Task<(double Lat, double Lon, double Accuracy)?> GetAsync()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (string a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", Script })
            {
                psi.ArgumentList.Add(a);
            }
            using Process? p = Process.Start(psi);
            if (p == null)
            {
                return null;
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            string output = await p.StandardOutput.ReadToEndAsync(timeout.Token);
            await p.WaitForExitAsync(timeout.Token);
            foreach (string line in output.Split('\n'))
            {
                string[] f = line.Trim().Split(' ');
                if (f.Length == 4 && f[0] == "OK"
                    && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
                    && double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)
                    && double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double acc))
                {
                    return (lat, lon, acc);
                }
            }
            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OperationCanceledException or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
