using System.Diagnostics;
using System.Runtime.InteropServices;
using MonkiClock.Core;
using MonkiClock.Tray;
using MonkiClock.UI;

namespace MonkiClock;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Must happen before any window exists: WinForms' accessibility layer calls into UI Automation,
        // which is COM. Native AOT ships no built-in COM, so we install a ComWrappers implementation.
        // Without this the app throws on WM_GETOBJECT, on focusing the time box, and on caret moves.
        ComWrappers.RegisterForMarshalling(WinFormsComInterop.WinFormsComWrappers.Instance);

        Theme.Reapply();

        // Setup modes, invoked by Instalar.cmd / Desinstalar.cmd. These run before the single-instance
        // check on purpose: registering or removing autostart is not "a second copy opening the panel".
        if (args.Length > 0 && TryRunSetupCommand(args[0])) return;

        bool wantsWindow = args.Any(a => a.TrimStart('-', '/').Equals("window", StringComparison.OrdinalIgnoreCase));

        using var instance = new SingleInstance();
        if (!instance.TryAcquire())
        {
            // Another copy is already living in the tray: ask it to open, then get out of the way.
            if (wantsWindow) SingleInstance.SignalPrimaryWindow();
            else SingleInstance.SignalPrimary();
            return;
        }

        ApplicationConfiguration.Initialize();

        // A tray app has nowhere to show a crash, so route everything to a log file instead of
        // letting WinForms pop its default "unhandled exception" dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Diag.Log("ThreadException", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Diag.Log("UnhandledException", e.ExceptionObject as Exception);

        var settings = SettingsStore.Load();
        Theme.Apply(settings.Theme);

        // The registry is what actually starts the app, so treat it as the source of truth: a lost or
        // quarantined settings file must not silently disable the autostart Instalar.cmd set up.
        if (AutoStart.IsEnabled())
        {
            settings.StartWithWindows = true;
        }
        else if (settings.StartWithWindows)
        {
            AutoStart.Apply(true);
        }

        using var tray = new TrayIcon();
        using var host = new ConverterHost(settings, tray);

        var context = new ApplicationContext();
        using var menu = BuildMenu(settings, host, context);

        tray.LeftClick += host.TogglePopup;
        tray.RightClick += () => menu.Show(Cursor.Position);
        tray.HotkeyPressed += host.TogglePopup;

        host.ApplyHotkey();
        tray.Show("MonkiClock \u2014 Convertidor de hora");

        // A second launch (or an autostart entry firing) asks the primary instance to open.
        // Marshalling goes through the tray window's own message loop: safe from any thread.
        instance.ShowRequested += tray.PostShowRequest;
        instance.WindowRequested += host.ShowWindow;
        tray.ShowRequested += host.ShowPopup;

        Diag.Trace("startup complete, entering message loop");

        if (wantsWindow) host.ShowWindow();

        // Cold-start probe: the test harness passes the wall clock just before CreateProcess.
        if (long.TryParse(Environment.GetEnvironmentVariable("MONKICLOCK_START_TICKS"), out var startTicks))
        {
            var ms = (DateTime.UtcNow.Ticks - startTicks) / TimeSpan.TicksPerMillisecond;
            Diag.Trace($"cold start to message loop: {ms} ms");
        }

        Application.Run(context);
        Diag.Trace("message loop exited");
    }

    /// <summary>
    /// The only two things the portable folder needs, so nobody has to touch regedit. A non-zero exit
    /// code is what Instalar.cmd checks to decide whether to report success.
    /// </summary>
    private static bool TryRunSetupCommand(string arg)
    {
        switch (arg.TrimStart('-', '/').ToLowerInvariant())
        {
            case "install":
                Install();
                return true;
            case "uninstall":
                Uninstall();
                return true;
            default:
                return false;
        }
    }

    private static void Install()
    {
        var settings = SettingsStore.Load();
        settings.StartWithWindows = true;
        SettingsStore.Save(settings);

        bool ok = AutoStart.Apply(true);
        Diag.Trace($"install: autostart={ok} exe='{Environment.ProcessPath}'");

        if (!ok) Environment.Exit(1);
    }

    private static void Uninstall()
    {
        var settings = SettingsStore.Load();
        settings.StartWithWindows = false;
        SettingsStore.Save(settings);

        AutoStart.Apply(false);
        StopRunningInstances();
        Diag.Trace("uninstall: autostart removed");
    }

    /// <summary>Closes a copy already in the tray, so the folder can be moved or deleted afterwards.</summary>
    private static void StopRunningInstances()
    {
        try
        {
            foreach (var process in Process.GetProcessesByName("MonkiClock"))
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId) continue;
                    process.Kill();
                    process.WaitForExit(2000);
                }
            }
        }
        catch (Exception ex)
        {
            Diag.Log("StopRunningInstances", ex);
        }
    }

    private static ContextMenuStrip BuildMenu(AppSettings settings, ConverterHost host, ApplicationContext context)
    {
        var menu = new ContextMenuStrip();
        MenuTheme.Apply(menu, checkMargin: true);

        var open = new ToolStripMenuItem("Abrir");
        open.Click += (_, _) => host.ShowWindow();
        menu.Items.Add(open);

        var panel = new ToolStripMenuItem("Mostrar panel");
        panel.Click += (_, _) => host.ShowPopup();
        menu.Items.Add(panel);

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(ThemePicker.Submenu(settings));

        var startup = new ToolStripMenuItem("Iniciar con Windows") { CheckOnClick = true, Checked = settings.StartWithWindows };
        startup.CheckedChanged += (_, _) =>
        {
            settings.StartWithWindows = startup.Checked;
            AutoStart.Apply(settings.StartWithWindows);
            SettingsStore.Save(settings);
        };
        menu.Items.Add(startup);

        var hotkey = new ToolStripMenuItem("Atajo: Alt + Shift + T") { Enabled = false };
        menu.Items.Add(hotkey);

        menu.Items.Add(new ToolStripSeparator());

        var exit = new ToolStripMenuItem("Salir");
        exit.Click += (_, _) => context.ExitThread();
        menu.Items.Add(exit);

        return menu;
    }
}
