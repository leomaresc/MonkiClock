namespace MonkiClock.Core;

/// <summary>
/// Single-instance guard plus a way for a second launch to wake up the first one.
/// Uses a named event (no COM, AOT-safe) instead of remoting or Win32 message broadcast.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\MonkiClock.SingleInstance.Mutex";
    private const string EventName = @"Local\MonkiClock.SingleInstance.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private CancellationTokenSource? _cts;

    /// <summary>True when this process is the one that owns the tray icon.</summary>
    public bool IsPrimary { get; private set; }

    public event Action? ShowRequested;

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
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var handle = _showEvent;

        var thread = new Thread(() =>
        {
            while (!token.IsCancellationRequested)
            {
                if (handle.WaitOne(500))
                {
                    if (token.IsCancellationRequested) break;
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
    public static void SignalPrimary()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(EventName, out var ev))
            {
                using (ev) ev.Set();
                Diag.Trace("SignalPrimary: event set");
            }
            else
            {
                Diag.Trace("SignalPrimary: primary not found");
            }
        }
        catch (Exception ex)
        {
            Diag.Trace($"SignalPrimary failed: {ex.GetType().Name}");
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _showEvent?.Set();
        _cts?.Dispose();
        _showEvent?.Dispose();

        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* not owned */ }
            _mutex.Dispose();
        }
    }
}
