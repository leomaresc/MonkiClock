using MonkiClock.Core;
using MonkiClock.Interop;
using MonkiClock.UI;

namespace MonkiClock.Tray;

/// <summary>
/// Creates the flyout on demand, anchors it over the tray icon, and lets it die when it closes.
/// Nothing of the UI is alive while the app idles in the background.
/// </summary>
internal sealed class FlyoutHost : IDisposable
{
    private readonly AppSettings _settings;
    private readonly TrayIcon _tray;
    private FlyoutForm? _form;
    private bool _hotkeyOn;

    public FlyoutHost(AppSettings settings, TrayIcon tray)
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

    public void Toggle()
    {
        if (_form is { IsDisposed: false } open)
        {
            open.Close();
            return;
        }

        Show();
    }

    public void Show()
    {
        Diag.Trace($"FlyoutHost.Show: enter (form={( _form is null ? "null" : "exists")})");
        if (_form is { IsDisposed: false }) return;

        try
        {
            var form = new FlyoutForm(_settings, ResolveCities());
            form.FormClosed += (_, _) =>
            {
                _form = null;
                SettingsStore.Save(_settings);
                Diag.Trace("FlyoutHost: form closed");
            };

            _form = form;

            // Force handle creation (builds the UI and final size) before we pick a location,
            // so the flyout never visibly jumps.
            _ = form.Handle;
            Diag.Trace($"FlyoutHost: handle created, size={form.Width}x{form.Height}");
            Position(form);
            Diag.Trace($"FlyoutHost: positioned at {form.Location}");

            form.Show();

            // Form.TopMost alone proved unreliable here: the created window came out with
            // WS_EX_TOOLWINDOW but without WS_EX_TOPMOST, so the flyout could sit behind a
            // maximized window. Pin it explicitly, then try to take focus.
            NativeMethods.SetWindowPos(
                form.Handle,
                NativeMethods.HWND_TOPMOST,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            NativeMethods.SetForegroundWindow(form.Handle);
            Diag.Trace($"FlyoutHost: shown, visible={form.Visible}, bounds={form.Bounds}");
        }
        catch (Exception ex)
        {
            _form = null;
            Diag.Log("FlyoutHost.Show", ex);
        }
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
