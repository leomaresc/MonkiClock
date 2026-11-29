using System.Runtime.InteropServices;
using MonkiClock.Interop;
using MonkiClock.UI;
using NOTIFYICONDATA = MonkiClock.Interop.NativeMethods.NOTIFYICONDATA;
using NOTIFYICONIDENTIFIER = MonkiClock.Interop.NativeMethods.NOTIFYICONIDENTIFIER;

namespace MonkiClock.Tray;

/// <summary>
/// Owns the notification-area icon through raw <c>Shell_NotifyIcon</c>.
/// Doing it ourselves (instead of WinForms' <c>NotifyIcon</c>) is what lets us call
/// <c>Shell_NotifyIconGetRect</c> and anchor the flyout precisely on the icon.
/// </summary>
internal sealed class TrayIcon : NativeWindow, IDisposable
{
    private const uint CallbackMessage = 0x8000 + 42; // WM_APP + 42
    private const uint ShowRequestMessage = 0x8000 + 43;
    private const uint IconId = 1;
    private const int HotkeyId = 0x4D43;              // 'MC'

    private readonly uint _taskbarCreated;
    private OwnedIcon? _icon;
    private string _tooltip = "MonkiClock";
    private bool _added;
    private bool _hotkeyRegistered;

    /// <summary>Raised on left click / double click.</summary>
    public event Action? LeftClick;

    /// <summary>Raised on right click (context menu).</summary>
    public event Action? RightClick;

    /// <summary>Raised when the global hotkey fires.</summary>
    public event Action? HotkeyPressed;

    /// <summary>Raised when the user clicks a balloon we showed.</summary>
    public event Action? BalloonClicked;

    /// <summary>Raised on the UI thread when another process asks us to open the flyout.</summary>
    public event Action? ShowRequested;

    /// <summary>
    /// Callable from any thread: posts to this window, whose WndProc runs on the UI thread.
    /// This is the marshalling mechanism — no SynchronizationContext involved.
    /// </summary>
    public void PostShowRequest() => NativeMethods.PostMessage(Handle, ShowRequestMessage, IntPtr.Zero, IntPtr.Zero);

    public TrayIcon()
    {
        _taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");

        var cp = new CreateParams
        {
            Caption = "MonkiClock.TrayWindow",
            Parent = new IntPtr(NativeMethods.HWND_MESSAGE), // message-only: invisible, not in Alt+Tab
            Style = 0,
            ExStyle = 0,
        };
        CreateHandle(cp);
    }

    public void Show(string tooltip)
    {
        _tooltip = tooltip;
        _icon ??= AppIcons.CreateTrayIcon(32);
        Add();
    }

    private NOTIFYICONDATA BuildData() => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = Handle,
        uID = IconId,
        uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon?.Icon.Handle ?? IntPtr.Zero,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private void Add()
    {
        var data = BuildData();
        _added = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref data);
    }

    private void Remove()
    {
        if (!_added) return;
        var data = BuildData();
        NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref data);
        _added = false;
    }

    /// <summary>
    /// Notification balloon (used to announce a new release). UI thread only — the update check
    /// runs there, so nothing needs marshalling.
    /// </summary>
    public void ShowBalloon(string title, string text)
    {
        if (!_added) return;

        var data = BuildData();
        data.uFlags |= NativeMethods.NIF_INFO;
        data.szInfoTitle = Clip(title, 63);
        data.szInfo = Clip(text, 255);
        data.dwInfoFlags = NativeMethods.NIIF_INFO;
        data.uVersion = 12000; // milliseconds on screen (union with uVersion)
        NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_MODIFY, ref data);
    }

    private static string Clip(string text, int max)
        => text.Length <= max ? text : string.Concat(text.AsSpan(0, max - 1), "…");

    /// <summary>Screen-space bounds of our tray icon. False when it lives in the hidden overflow flyout.</summary>
    public bool TryGetIconRect(out Rectangle rect)
    {
        rect = Rectangle.Empty;
        var id = new NOTIFYICONIDENTIFIER
        {
            cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
            hWnd = Handle,
            uID = IconId,
        };

        if (NativeMethods.Shell_NotifyIconGetRect(ref id, out var r) == 0 && r.Width > 0)
        {
            rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return true;
        }

        return false;
    }

    public bool RegisterHotkey(uint modifiers, uint virtualKey)
    {
        if (_hotkeyRegistered) return true;
        _hotkeyRegistered = NativeMethods.RegisterHotKey(Handle, HotkeyId, modifiers | NativeMethods.MOD_NOREPEAT, virtualKey);
        return _hotkeyRegistered;
    }

    public void UnregisterHotkey()
    {
        if (!_hotkeyRegistered) return;
        NativeMethods.UnregisterHotKey(Handle, HotkeyId);
        _hotkeyRegistered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if ((uint)m.Msg == _taskbarCreated)
        {
            // Explorer restarted: our icon is gone, re-add it.
            _added = false;
            Add();
        }
        else if ((uint)m.Msg == CallbackMessage)
        {
            switch (m.LParam.ToInt32())
            {
                case NativeMethods.WM_LBUTTONUP:
                case NativeMethods.WM_LBUTTONDBLCLK:
                    LeftClick?.Invoke();
                    break;
                case NativeMethods.WM_RBUTTONUP:
                    RightClick?.Invoke();
                    break;
                case NativeMethods.NIN_BALLOONUSERCLICK:
                    BalloonClicked?.Invoke();
                    break;
            }
        }
        else if ((uint)m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
        }
        else if ((uint)m.Msg == ShowRequestMessage)
        {
            ShowRequested?.Invoke();
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterHotkey();
        Remove();
        _icon?.Dispose();
        _icon = null;
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
