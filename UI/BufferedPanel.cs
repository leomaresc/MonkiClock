namespace MonkiClock.UI;

/// <summary>
/// A panel that paints into a back buffer. Container children (the rows) are repositioned on every
/// scroll tick, so without this the list would flicker.
/// </summary>
internal sealed class BufferedPanel : Panel
{
    /// <summary>
    /// Runs right after the background is painted and before any child control paints, so it lands
    /// under the rows but still visible wherever a row does not cover it.
    /// </summary>
    public Action<Graphics>? UnderlayPaint;

    public BufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint,
            true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        UnderlayPaint?.Invoke(e.Graphics);
    }
}
