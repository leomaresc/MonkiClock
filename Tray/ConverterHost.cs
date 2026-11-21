using MonkiClock.Core;
using MonkiClock.Interop;
using MonkiClock.UI;

namespace MonkiClock.Tray;

/// <summary>
/// Creates the converter on demand — as a tray popup or as a normal window — and lets it die when
/// it closes. Nothing of the UI is alive while the app idles in the background.
/// </summary>
internal sealed class ConverterHost : IDisposable
{
    private readonly AppSettings _settings;
    private readonly TrayIcon _tray;
    private ConverterForm? _form;
    private bool _hotkeyOn;

    public ConverterHost(AppSettings settings, TrayIcon tray)
    {
        _settings = settings;
        _tray = tray;
    }

    public void ApplyHotkey()
    {
        if (_settings.HotkeyEnabled)
        {
            _hotkeyOn = _tray.RegisterHotkey((uint)_settings.HotkeyModifiers, (uint)_settings.HotkeyKey);
        }
        else
        {
            _tray.UnregisterHotkey();
            _hotkeyOn = false;
        }
    }

    /// <summary>Left click / hotkey: open the popup, close it if already open, or focus the window.</summary>
    public void TogglePopup()
    {
        if (_form is { IsDisposed: false } open)
        {
            if (open.Mode == ConverterMode.Window)
            {
                FocusWindow(open);
                return;
            }

            open.Close();
            return;
        }

        ShowPopup();
    }

    public void ShowPopup() => Show(window: false);

    public void ShowWindow() => Show(window: true);

    private void Show(bool window)
    {
        Diag.Trace($"ConverterHost.Show: window={window}");

        if (_form is { IsDisposed: false } existing)
        {
            if (existing.Mode == ConverterMode.Window)
            {
                FocusWindow(existing);
                return;
            }

            existing.Close();
        }

        try
        {
            var form = new ConverterForm(_settings, ResolveCities(), isPopup: !window);
            form.FormClosed += (_, _) =>
            {
                _form = null;
                SettingsStore.Save(_settings);
                Diag.Trace("ConverterHost: form closed");
            };

            _form = form;

            // Force handle creation (builds the UI and final size) before we pick a location,
            // so the popup never visibly jumps.
            _ = form.Handle;
            Diag.Trace($"ConverterHost: handle created, size={form.Width}x{form.Height}");

            if (!window) Position(form);

            form.Show();

            if (!window)
            {
                // Form.TopMost alone proved unreliable here: the created window came out with
                // WS_EX_TOOLWINDOW but without WS_EX_TOPMOST, so the popup could sit behind a
                // maximized window. Pin it explicitly, then try to take focus.
                NativeMethods.SetWindowPos(
                    form.Handle,
                    NativeMethods.HWND_TOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

                NativeMethods.SetForegroundWindow(form.Handle);
            }

            Diag.Trace($"ConverterHost: shown, visible={form.Visible}, bounds={form.Bounds}");
        }
        catch (Exception ex)
        {
            _form = null;
            Diag.Log("ConverterHost.Show", ex);
        }
    }

    private static void FocusWindow(Form form)
    {
        if (form.WindowState == FormWindowState.Minimized)
            form.WindowState = FormWindowState.Normal;

        form.Activate();
    }

    private List<CityZone> ResolveCities()
    {
        var list = new List<CityZone>(_settings.Pinned.Count + 1);
        foreach (var tz in _settings.Pinned)
        {
            var city = ZoneCatalog.Get(tz);
            if (list.All(c => c.TzId != city.TzId)) list.Add(city);
        }

        if (list.Count == 0) list.Add(ZoneCatalog.Get(ZoneCatalog.Santiago));

        if (list.All(c => c.TzId != _settings.Origin))
            list.Insert(0, ZoneCatalog.Get(_settings.Origin));

        return list;
    }

    private void Position(Form form)
    {
        Rectangle anchor;
        var screen = Screen.PrimaryScreen;

        if (_tray.TryGetIconRect(out var iconRect))
        {
            anchor = iconRect;
            screen = Screen.FromRectangle(iconRect);
        }
        else
        {
            // Icon is in the hidden overflow flyout: fall back to the notification-area corner.
            var primary = Screen.PrimaryScreen!;
            anchor = new Rectangle(primary.WorkingArea.Right - 140, primary.WorkingArea.Bottom, 24, 24);
        }

        var work = (screen ?? Screen.PrimaryScreen!).WorkingArea;

        // The tail is part of the client area, so placing the form's bottom edge on the
        // work-area bottom leaves the tail tip resting on the taskbar, under the icon.
        int x = anchor.Left + (anchor.Width / 2) - (form.Width / 2);
        int y = work.Bottom - form.Height;

        x = Math.Max(work.Left + Theme.S(4), Math.Min(x, work.Right - form.Width - Theme.S(4)));
        y = Math.Max(work.Top + Theme.S(4), y);

        form.Location = new Point(x, y);
    }

    public void Dispose()
    {
        _form?.Close();
        _form = null;
    }
}
