namespace MonkiClock.UI;

/// <summary>
/// A panel that paints into a back buffer. Container children (the rows) are repositioned on every
/// scroll tick, so without this the list would flicker.
/// </summary>
internal sealed class BufferedPanel : Panel
{
    public BufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint,
            true);
    }
}
