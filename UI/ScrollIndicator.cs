using System.Drawing.Drawing2D;

namespace MonkiClock.UI;

/// <summary>
/// Slim Win11-style scroll indicator: a rounded thumb that only appears when the list overflows.
/// Passive (wheel drives the scroll) — it is a position cue, not an interactive scrollbar.
/// </summary>
internal sealed class ScrollIndicator : Control
{
    private float _start;   // 0..1
    private float _ratio = 1f;

    public ScrollIndicator()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        TabStop = false;
        Width = 8;
    }

    /// <summary>Updates the thumb geometry. ratio is the visible fraction of the content.</summary>
    public void Set(float start, float ratio)
    {
        if (Math.Abs(_start - start) < 0.001f && Math.Abs(_ratio - ratio) < 0.001f) return;
        _start = Math.Clamp(start, 0f, 1f);
        _ratio = Math.Clamp(ratio, 0.05f, 1f);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // Nothing to show when everything fits.
        if (_ratio >= 0.999f) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);

        int thumbW = Theme.S(4);
        int x = (Width - thumbW) / 2;
        int trackH = Height;
        int thumbH = Math.Max(Theme.S(24), (int)(trackH * _ratio));
        int maxTop = trackH - thumbH;
        int top = (int)(maxTop * _start);

        var rect = new RectangleF(x, top, thumbW, thumbH);
        using var path = Theme.RoundedRect(rect, thumbW / 2f);
        using var brush = new SolidBrush(Theme.ScrollThumb);
        g.FillPath(brush, path);
    }
}
