using System.Diagnostics;
using System.Runtime.InteropServices;
using MonkiClock.Core;
using MonkiClock.Interop;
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
        Diag.Trace($"MonkiClock {UpdateChecker.Current}");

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

        var applyItem = new ToolStripMenuItem("Actualizar…") { Visible = false };
        var checkItem = new ToolStripMenuItem("Buscar actualizaciones…");
        using var menu = BuildMenu(settings, host, context, applyItem, checkItem);

        UpdateInfo? pendingUpdate = null;
        var updating = false;

        // Checks: once shortly after start, then every 24 h. Offline or current = silence.
        async Task CheckForUpdatesAsync(bool manual)
        {
            var found = await UpdateChecker.CheckAsync();
            if (found is null)
            {
                if (manual) tray.ShowBalloon($"MonkiClock {UpdateChecker.Current}", "Estás al día.");
                return;
            }

            pendingUpdate = found;
            applyItem.Text = $"Actualizar a {found.Version}…";
            applyItem.Visible = true;

            var notes = string.IsNullOrWhiteSpace(found.Notes)
                ? "Haz clic en el aviso para instalarla."
                : $"{found.Notes}\nHaz clic en el aviso para instalarla.";

            tray.ShowBalloon($"MonkiClock {found.Version} disponible", notes);
        }

        // Downloads, verifies the hash and hands over to the installer, which replaces this copy
        // and starts the app again. Nothing runs unless the SHA-256 matches.
        async Task ApplyUpdateAsync()
        {
            var info = pendingUpdate;
            Diag.Trace($"update: aplicar solicitado pendiente={(info is null ? "no" : info.Version.ToString())} ocupado={updating}");
            if (info is null || updating) return;

            updating = true;
            applyItem.Enabled = false;

            var path = await UpdateChecker.DownloadAsync(info);
            if (path is null)
            {
                tray.ShowBalloon("No se pudo actualizar", "La descarga falló o el archivo no coincide. Inténtalo más tarde.");
                applyItem.Enabled = true;
                updating = false;
                return;
            }

            try
            {
                var start = new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    Arguments = $"/SILENT /CLOSEAPPLICATIONS /UPDATE /DIR=\"{AppContext.BaseDirectory.TrimEnd('\\')}\"",
                };

                Process.Start(start);
                Diag.Trace($"update: instalador lanzado ({info.Version})");
                context.ExitThread();
            }
            catch (Exception ex)
            {
                Diag.Log("ApplyUpdate", ex);
                tray.ShowBalloon("No se pudo actualizar", "No se pudo lanzar el instalador.");
                applyItem.Enabled = true;
                updating = false;
            }
        }

        tray.LeftClick += host.TogglePopup;
        tray.RightClick += () => menu.Show(Cursor.Position);
        tray.HotkeyPressed += host.TogglePopup;
        tray.BalloonClicked += () =>
        {
            Diag.Trace("update: aviso pulsado");
            _ = ApplyUpdateAsync();
        };
        checkItem.Click += async (_, _) => await CheckForUpdatesAsync(manual: true);
        applyItem.Click += async (_, _) => await ApplyUpdateAsync();

        host.ApplyHotkey();
        tray.Show("MonkiClock \u2014 Convertidor de hora");

        // First look 8 s after start (outside the cold-start budget), then once a day.
        using var updateTimer = new System.Windows.Forms.Timer { Interval = 8000 };
        updateTimer.Tick += async (_, _) =>
        {
            updateTimer.Interval = (int)TimeSpan.FromHours(24).TotalMilliseconds;
            await CheckForUpdatesAsync(manual: false);
        };
        updateTimer.Start();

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
            case "check-update":
                // Console-friendly probe: check and, if there is one, download and verify.
                // The result goes to trace.log (MONKICLOCK_TRACE=1), so it can be scripted.
                CheckUpdateCommand().GetAwaiter().GetResult();
                return true;
            default:
                return false;
        }
    }

    private static async Task CheckUpdateCommand()
    {
        // WinExe: no console of our own. Print only if we were started from one.
        NativeMethods.AttachConsole(-1);

        var found = await UpdateChecker.CheckAsync();
        if (found is null)
        {
            Diag.Trace($"check-update: sin actualizaciones (actual {UpdateChecker.Current})");
            Console.WriteLine($"MonkiClock {UpdateChecker.Current}: sin actualizaciones nuevas.");
            Environment.ExitCode = 1;
            return;
        }

        Diag.Trace($"check-update: disponible {found.Version} ({found.Notes})");
        Console.WriteLine($"MonkiClock {found.Version} disponible, descargando…");

        var path = await UpdateChecker.DownloadAsync(found);

        if (path is null)
        {
            Diag.Trace("check-update: descarga o hash fallido");
            Console.WriteLine("No se pudo descargar o la suma SHA-256 no coincide.");
            Environment.ExitCode = 2;
            return;
        }

        Diag.Trace($"check-update: OK {path}");
        Console.WriteLine($"Lista y verificada: {path}");
        Console.WriteLine($"Ejecútala para instalarla, o ábrelo en el menú de la bandeja con 'Actualizar a {found.Version}'.");
        Environment.ExitCode = 0;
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

    private static ContextMenuStrip BuildMenu(
        AppSettings settings,
        ConverterHost host,
        ApplicationContext context,
        ToolStripMenuItem applyItem,
        ToolStripMenuItem checkItem)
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
        startup.CheckedChanged += (_, _) => AutoStart.SetEnabled(settings, startup.Checked);
        menu.Items.Add(startup);

        // The panel's footer can toggle it too, so the tick must be read when the menu opens.
        menu.Opening += (_, _) => startup.Checked = settings.StartWithWindows;

        var hotkey = new ToolStripMenuItem("Atajo: Alt + Shift + T") { Enabled = false };
        menu.Items.Add(hotkey);

        menu.Items.Add(new ToolStripSeparator());

        // applyItem only shows up once a newer release is known.
        menu.Items.Add(applyItem);
        menu.Items.Add(checkItem);

        menu.Items.Add(new ToolStripSeparator());

        var exit = new ToolStripMenuItem("Salir");
        exit.Click += (_, _) => context.ExitThread();
        menu.Items.Add(exit);

        return menu;
    }
}
