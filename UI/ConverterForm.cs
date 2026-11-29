using MonkiClock.Core;
using MonkiClock.Interop;

namespace MonkiClock.UI;

internal enum ConverterMode
{
    Popup,
    Window,
}

/// <summary>
/// Hosts <see cref="ConverterView"/> in one of two shapes:
/// a frameless tray popup (default) or a normal resizable window opened from the tray menu.
/// </summary>
internal sealed class ConverterForm : Form, IMessageFilter
{
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_SETTINGCHANGE = 0x001A;

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_THICKFRAME = 0x00040000;

    private readonly AppSettings _settings;
    private readonly List<CityZone> _cities;
    private readonly bool _isPopup;

    private ConverterView? _view;
    private OwnedIcon? _windowIcon;
    private bool _themeHooked;

    public ConverterMode Mode => _isPopup ? ConverterMode.Popup : ConverterMode.Window;

    public ConverterForm(AppSettings settings, List<CityZone> cities, bool isPopup)
    {
        _settings = settings;
        _cities = cities;
        _isPopup = isPopup;

        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        DoubleBuffered = true;

        if (isPopup)
        {
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            Text = string.Empty;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            ControlBox = true;
            MinimizeBox = true;
            MaximizeBox = false;
            ShowIcon = true;
            ShowInTaskbar = true;
            Text = "MonkiClock \u2014 Convertidor de hora";
            StartPosition = FormStartPosition.CenterScreen;
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;

            if (_isPopup)
            {
                // Belt and braces alongside FormBorderStyle.None: strip every non-client style so the
                // OS cannot draw caption buttons even if a style slips through.
                cp.Style &= ~(WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_THICKFRAME);
                cp.Style |= WS_POPUP;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;   // never in Alt+Tab
                cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;   // subtle popup shadow
            }

            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Re-read DPI and the system theme per open: the panel may appear on a different monitor,
        // or the user may have picked another theme since last time.
        Theme.Scale = DeviceDpi / 96f;
        if (!_themeHooked)
        {
            _themeHooked = true;
            Theme.Changed += OnThemeChanged;

            // Covers both paths: a normal close and a bare Dispose() never raise the same event.
            Disposed += (_, _) =>
            {
                if (!_themeHooked) return;
                _themeHooked = false;
                Theme.Changed -= OnThemeChanged;
            };
        }

        Theme.Reapply();

        if (_view is not null) return;

        _view = new ConverterView(_settings, _cities, _isPopup) { Dock = DockStyle.Fill };
        _view.CloseRequested += () => { if (_isPopup) Close(); };
        _view.LayoutChanged += OnViewLayoutChanged;
        Controls.Add(_view);

        if (_isPopup)
        {
            ClientSize = new Size(PopupWidth(), _view.PreferredPopupHeight);
            ApplyRegion();
        }
        else
        {
            _windowIcon = new OwnedIcon(AppIcons.ClockColor(32));
            Icon = _windowIcon.Icon;
            ClientSize = new Size(Theme.S(Theme.WideWidth), Theme.S(600));
            MinimumSize = new Size(Theme.S(Theme.MinWidth), Theme.S(430));

            // StartPosition was resolved while the form still had its default 300x300 size,
            // so re-centre now that the real size is known.
            CenterToScreen();
            ApplyTitleBarTheme();
        }
    }

    /// <summary>Matches the OS title bar to the app theme (dark caption in dark mode).</summary>
    private void ApplyTitleBarTheme()
    {
        if (_isPopup) return;

        int dark = Theme.IsDark ? 1 : 0;
        int hr = NativeMethods.DwmSetWindowAttribute(
            Handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        if (hr != 0)
        {
            NativeMethods.DwmSetWindowAttribute(
                Handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY, ref dark, sizeof(int));
        }
    }

    /// <summary>Theme picked in the menu (or by Windows): repaint everything in place.</summary>
    private void OnThemeChanged() => Restyle();

    private void Restyle()
    {
        if (IsDisposed || !IsHandleCreated) return;

        BackColor = Theme.Surface;
        _view?.ReloadTheme();

        _windowIcon?.Dispose();
        _windowIcon = null;
        if (!_isPopup)
        {
            _windowIcon = new OwnedIcon(AppIcons.ClockColor(32));
            Icon = _windowIcon.Icon;
            ApplyTitleBarTheme();
        }

        Invalidate(true);
    }

    private static int PopupWidth()
    {
        int logical = (int)(Screen.PrimaryScreen!.WorkingArea.Width / Theme.Scale) - 16;
        int clamped = Math.Clamp(logical, Theme.MinWidth, Theme.WideWidth);
        return Theme.S(clamped);
    }

    private void OnViewLayoutChanged()
    {
        if (!_isPopup || _view is null || IsDisposed) return;
        ClientSize = new Size(ClientSize.Width, _view.PreferredPopupHeight);
        ApplyRegion();
    }

    private void ApplyRegion()
    {
        if (!_isPopup) return;

        using var path = Theme.FlyoutPath(
            ClientSize,
            Theme.SF(Theme.CornerRadius),
            Theme.S(Theme.TailWidth),
            Theme.S(Theme.TailHeight));

        Region?.Dispose();
        Region = new Region(path);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_isPopup) ApplyRegion();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_SETTINGCHANGE)
        {
            // System theme switched while we are open: re-resolve and restyle in place.
            Theme.Reapply();
            Restyle();
        }

        base.WndProc(ref m);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Diag.Trace("ConverterForm.OnActivated");
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);

        // The popup is a light dismiss surface. The window stays put.
        if (_isPopup)
        {
            Diag.Trace("ConverterForm.OnDeactivate: closing popup");
            Close();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _isPopup)
        {
            Close();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible || _view is null) return false;

        int delta = (short)((long)m.WParam >> 16);
        if (delta == 0) return false;

        return _view.HandleWheel(delta);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // Both shapes need it: WinForms routes the wheel to the focused control, not to the row
        // under the cursor, so the list would never scroll without this. HandleWheel only claims
        // the message while the pointer is over the list.
        Application.AddMessageFilter(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Application.RemoveMessageFilter(this);
        _windowIcon?.Dispose();
        _windowIcon = null;
        base.OnFormClosed(e);
    }
}
