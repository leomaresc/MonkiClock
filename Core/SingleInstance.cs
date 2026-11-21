namespace MonkiClock.Core;

/// <summary>
/// Single-instance guard plus a way for a second launch to wake up the first one.
/// Uses a named event (no COM, AOT-safe) instead of remoting or Win32 message broadcast.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\MonkiClock.SingleInstance.Mutex";
    private const string EventName = @"Local\MonkiClock.SingleInstance.Show";
    private const string WindowEventName = @"Local\MonkiClock.SingleInstance.Window";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private EventWaitHandle? _windowEvent;
    private CancellationTokenSource? _cts;

    /// <summary>True when this process is the one that owns the tray icon.</summary>
    public bool IsPrimary { get; private set; }

    public event Action? ShowRequested;

    /// <summary>Raised when a second launch asked for the normal window (--window).</summary>
    public event Action? WindowRequested;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool created);
        IsPrimary = created;
        if (IsPrimary) StartListening();
        return IsPrimary;
    }

    private void StartListening()
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        _windowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WindowEventName);
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var handles = new WaitHandle[] { _showEvent, _windowEvent };

        var thread = new Thread(() =>
        {
            while (!token.IsCancellationRequested)
            {
                int signalled = WaitHandle.WaitAny(handles, 500);
                if (signalled == WaitHandle.WaitTimeout) continue;
                if (token.IsCancellationRequested) break;

                if (signalled == 1)
                {
                    Diag.Trace("SingleInstance: window signal received");
                    WindowRequested?.Invoke();
                }
                else
                {
                    Diag.Trace("SingleInstance: show signal received");
                    ShowRequested?.Invoke();
                }
            }
        })
        {
            IsBackground = true,
            Name = "MonkiClock.SingleInstance",
        };
        thread.Start();
    }

    /// <summary>Called by a secondary process to ask the primary one to open the flyout.</summary>
    public static void SignalPrimary() => Signal(EventName);

    /// <summary>Called by a secondary process to ask the primary one to open the normal window.</summary>
    public static void SignalPrimaryWindow() => Signal(WindowEventName);

    private static void Signal(string eventName)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(eventName, out var ev))
            {
                using (ev) ev.Set();
                Diag.Trace($"Signal({eventName}): event set");
            }
            else
            {
                Diag.Trace($"Signal({eventName}): primary not found");
            }
        }
        catch (Exception ex)
        {
            Diag.Trace($"Signal failed: {ex.GetType().Name}");
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _showEvent?.Set();
        _windowEvent?.Set();
        _cts?.Dispose();
        _showEvent?.Dispose();
        _windowEvent?.Dispose();

        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* not owned */ }
            _mutex.Dispose();
        }
    }
}
