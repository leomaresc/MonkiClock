using MonkiClock.Core;

namespace MonkiClock.UI;

/// <summary>
/// One city line: radio + flag + name/zone + converted time/date.
/// Hand-painted (no child controls) so a row costs one control handle and one paint pass.
/// </summary>
internal sealed class CityRow : Control
{
    private bool _hover;

    public CityZone City { get; }

    public string TimeText { get; set; } = "";

    public string DateText { get; set; } = "";

    public bool IsOrigin { get; set; }

    public event Action<CityZone>? Chosen;

    public CityRow(CityZone city)
    {
        City = city;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        Cursor = Cursors.Hand;
        TabStop = false;
        Height = Theme.S(Theme.RowHeight);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Chosen?.Invoke(City);
        base.OnMouseUp(e);
    }

    public void SetOrigin(bool value)
    {
        if (IsOrigin == value) return;
        IsOrigin = value;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);

        int pad = Theme.S(8);
        var body = new Rectangle(pad, Theme.S(2), Width - (pad * 2), Height - Theme.S(4));

        if (IsOrigin || _hover)
        {
            using var path = Theme.RoundedRect(body, Theme.SF(6));
            using var fill = new SolidBrush(IsOrigin ? Theme.RowSelected : Theme.SurfaceHover);
            g.FillPath(fill, path);
            if (IsOrigin)
            {
                using var pen = new Pen(Theme.RowSelectedBorder, 1f);
                g.DrawPath(pen, path);
            }
        }

        int cy = Height / 2;

        // --- Radio ---
        int radioD = Theme.S(15);
        int radioX = body.Left + Theme.S(12);
        var radioRect = new Rectangle(radioX, cy - (radioD / 2), radioD, radioD);
        using (var ring = new Pen(IsOrigin ? Theme.Accent : Theme.MutedRing, Theme.SF(1.4f)))
            g.DrawEllipse(ring, radioRect);
        if (IsOrigin)
        {
            int dot = Theme.S(7);
            using var dotBrush = new SolidBrush(Theme.Accent);
            g.FillEllipse(dotBrush, radioRect.X + ((radioRect.Width - dot) / 2f), radioRect.Y + ((radioRect.Height - dot) / 2f), dot, dot);
        }

        // --- Flag ---
        int flagD = Theme.S(28);
        int flagX = radioX + radioD + Theme.S(12);
        FlagPainter.Draw(g, new Rectangle(flagX, cy - (flagD / 2), flagD, flagD), City.CountryCode);

        // --- Names ---
        int textX = flagX + flagD + Theme.S(14);
        int rightBlock = Theme.S(84);
        int nameW = Width - textX - rightBlock;
        if (nameW < Theme.S(40)) nameW = Theme.S(40);

        var nameRect = new Rectangle(textX, cy - Theme.S(20), nameW, Theme.S(20));
        TextRenderer.DrawText(g, City.City, Theme.RowNameFont, nameRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var metaRect = new Rectangle(textX, cy + Theme.S(1), nameW, Theme.S(18));
        TextRenderer.DrawText(g, MetaText(), Theme.RowMetaFont, metaRect, Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // --- Time / date (right aligned, leaving room for the scroll indicator) ---
        var timeRect = new Rectangle(Width - rightBlock - Theme.S(16), cy - Theme.S(21), rightBlock, Theme.S(24));
        TextRenderer.DrawText(g, TimeText, RowTimeFontFor(), timeRect, Theme.TextPrimary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var dateRect = new Rectangle(Width - rightBlock - Theme.S(16), cy + Theme.S(2), rightBlock, Theme.S(18));
        TextRenderer.DrawText(g, DateText, Theme.RowMetaFont, dateRect, Theme.TextTertiary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private Font RowTimeFontFor() => Theme.RowTimeFont;

    private string MetaText()
    {
        var now = DateTimeOffset.Now;
        var offset = TimeConverter.OffsetLabel(TimeConverter.InZone(now, City.TzId));
        var abbr = TimeConverter.Abbreviation(City.TzId, now);

        // "(EDT, UTC−4)"; UTC is its own abbreviation, so it would read "(UTC, UTC)".
        if (abbr.Length == 0 || abbr == offset) return $"({offset})";
        return $"({abbr}, {offset})";
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }
}
