// Produced by MrBungle
// 2026-12-10

namespace PagerScope.App;

internal static class Program
{
    public static bool JustUpdated { get; private set; }

    // Set after File > Restore from a backup... restarted PagerView: the zip's name, or the error.
    public static string? RestoredFrom { get; private set; }
    public static string? RestoreError { get; private set; }

    [STAThread]
    private static void Main(string[] args)
    {
        // After a self-update the new copy waits for the old one to close (it frees the dongle and saves settings).
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--wait-pid" && i + 1 < args.Length && int.TryParse(args[i + 1], out int pid))
            {
                try
                {
                    using var old = System.Diagnostics.Process.GetProcessById(pid);
                    old.WaitForExit(20000);
                }
                catch (Exception)
                {
                }
            }
            JustUpdated |= args[i] == "--updated";
        }
        // Restore a backup now, after the old copy has closed and before any settings are read.
        int restore = Array.IndexOf(args, "--restore");
        if (restore >= 0 && restore + 1 < args.Length)
        {
            try
            {
                Backup.Restore(args[restore + 1]);
                RestoredFrom = Path.GetFileName(args[restore + 1]);
            }
            catch (Exception ex)
            {
                RestoreError = ex.Message;
            }
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        // Developer check: open only the FCC Search window (no radio, no dongles), to look at its layout.
        if (args.Contains("--fcc-preview"))
        {
            AppSettings s = AppSettings.Load();
            Application.Run(new FccSearchForm(s, Theme.ByName(s.ThemeName.Length > 0 ? s.ThemeName : s.DarkTheme ? "Dark" : "Windows95"), (_, _) => { }));
            return;
        }
        if (args.Contains("--channels-preview"))
        {
            AppSettings s = AppSettings.Load();
            Application.Run(new ChannelsForm(s.SavedFrequencies, s.Channels, s.SdrSampleRate, 3, Theme.ByName(s.ThemeName.Length > 0 ? s.ThemeName : s.DarkTheme ? "Dark" : "Windows95")));
            return;
        }
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) => LogCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);

        // Show the splash straight away, then build the main window behind it.
        StartupLog.Begin();
        var splash = new SplashForm();
        splash.Show();
        splash.Log("PagerView " + Branding.Version + " starting...");
        Application.DoEvents();

        // Airspy/SDR#-style: list each DLL as it loads (MrBungle, 2026-12-12).
        // The runtime's own DLLs are already in memory by now, so they are listed from the process first.
        AssemblyLoadEventHandler onLoad = (_, e) =>
        {
            if (!e.LoadedAssembly.IsDynamic)
            {
                splash.Log("Loading " + e.LoadedAssembly.GetName().Name + ".dll");
            }
        };
        AppDomain.CurrentDomain.AssemblyLoad += onLoad;
        ListLoadedModules(splash);
        LoadDriver(splash, "rtlsdr.dll", "RTL-SDR driver");
        splash.Log("Loading settings and radios...");

        var main = new MainForm();
        splash.Log("Building the main window...");
        StartupLog.WatchWindow(main);
        main.Shown += (_, _) =>
        {
            AppDomain.CurrentDomain.AssemblyLoad -= onLoad;
            // Keep the splash up for 2 more seconds on top of the ready window, then hand over.
            splash.SetStatus("Ready.");
            StartupLog.Mark("Main window shown");
            var hold = new System.Windows.Forms.Timer { Interval = 2000 };
            hold.Tick += (_, _) =>
            {
                hold.Stop();
                hold.Dispose();
                splash.Close();
                splash.Dispose();
                main.Activate();
            };
            hold.Start();
        };
        Application.Run(main);
    }

    // Lists the DLLs from PagerView's own folder that Windows has already loaded (the .NET runtime itself).
    private static void ListLoadedModules(SplashForm splash)
    {
        try
        {
            string folder = AppContext.BaseDirectory;
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            foreach (System.Diagnostics.ProcessModule m in me.Modules)
            {
                string? file = m.FileName;
                if (file != null && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetDirectoryName(file)?.TrimEnd('\\', '/'), folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    splash.Log("Loaded " + Path.GetFileName(file));
                }
            }
        }
        catch (Exception)
        {
        }
    }

    // Loads a native DLL up front so it can be shown; the later calls into it reuse the same copy.
    private static void LoadDriver(SplashForm splash, string dll, string what)
    {
        string path = Path.Combine(AppContext.BaseDirectory, dll);
        if (!File.Exists(path))
        {
            splash.Log(dll + " not found (" + what + ")");
            return;
        }
        splash.Log("Loading " + dll + " (" + what + ")");
        System.Runtime.InteropServices.NativeLibrary.TryLoad(path, out _);
    }

    // Problems go to Documents\PagerView\errors.txt so they can be sent in.
    private static void LogCrash(Exception? ex)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "errors.txt");
            // Keep it small (0.10.9): past 1 MB the old file becomes errors-old.txt and a new one starts.
            var info = new FileInfo(file);
            if (info.Exists && info.Length > 1_000_000)
            {
                File.Move(file, Path.Combine(folder, "errors-old.txt"), true);
            }
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}\r\n\r\n");
        }
        catch (Exception)
        {
        }
    }
}
