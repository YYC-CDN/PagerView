namespace PagerScope.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) =>
        {
            LogCrash(e.Exception);
            OfferReport(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);

        // Show the splash straight away, then build the main window behind it.
        var splash = new SplashForm();
        splash.Show();
        splash.SetStatus("Loading settings and radios...");
        Application.DoEvents();

        var main = new MainForm();
        main.Shown += (_, _) =>
        {
            splash.Close();
            splash.Dispose();
            main.Activate();
        };
        Application.Run(main);
    }

    private static bool _reporting;

    // After a UI error, offer (once at a time) to send a report. The app keeps running.
    private static void OfferReport(Exception ex)
    {
        if (_reporting)
        {
            return;
        }
        _reporting = true;
        try
        {
            Theme theme = Application.OpenForms.OfType<MainForm>().FirstOrDefault()?.CurrentTheme ?? Theme.Dark;
            using var r = new ReportForm(theme, ex.ToString());
            r.ShowDialog();
        }
        catch (Exception)
        {
        }
        finally
        {
            _reporting = false;
        }
    }

    // Problems go to Documents\PagerView\errors.txt so they can be sent in.
    private static void LogCrash(Exception? ex)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "errors.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}\r\n\r\n");
        }
        catch (Exception)
        {
        }
    }
}
