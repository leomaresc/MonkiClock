using System.Drawing.Drawing2D;
using System.Globalization;
using MonkiClock.Core;

namespace MonkiClock.UI;

/// <summary>
/// One city line: offset, city + abbreviation, local time, and a 24-hour timeline strip.
/// Hand-painted (no child controls) so a row costs one handle and one paint pass.
/// </summary>
internal sealed class CityRow : Control
{
    private const int CellCount = 24;      // hour cells baked into the strip
    internal const int SlotCount = 48;     // half-hour slots the pointer can pick

    // Logical x positions. Fixed columns keep every row aligned like a table.
    private const int OffsetX = 42;
    private const int OffsetW = 42;
    private const int CityX = 92;
    private const int CityW = 170;
    private const int TimeX = 270;
    private const int TimeW = 90;
    /// <summary>Logical x where every timeline starts; shared with <see cref="TimeBarOverlay"/>.</summary>
    public const int TimelineX = 368;

    private readonly int[] _cellHours = new int[CellCount];
    private readonly bool[] _cellNewDay = new bool[CellCount];
    private readonly string[] _cellDayLabels = new string[CellCount];

    private DateTimeOffset _windowStart = DateTimeOffset.MinValue;

    // Rendered strip: rebuilt only when the window, size, theme or row background changes.
    private Bitmap? _timeline;
    private int _timelineW;
    private int _timelineH;
    private long _timelineWindow;
    private int _timelineTheme = -1;
    private Color _timelineBg;

    // Measured once per abbreviation instead of on every paint.
    private string _abbrMeasured = "";
    private int _abbrPillW;
    private bool _hover;
    private bool _hoverHandle;
    private bool _hoverClose;
    private bool _draggingTime;
    private bool _draggingHandle;
    private int _cursorKind = -1;

    public CityZone City { get; }

    public string TimeText { get; set; } = "";
    public string DateText { get; set; } = "";
    public string OffsetText { get; set; } = "";
    public string OffsetFullText { get; set; } = "";
    public string AbbrText { get; set; } = "";

    public bool IsOrigin { get; set; }

    /// <summary>
    /// Half-hour slot that is lit up, 0..47 (slot 28 = 14:00, slot 29 = 14:30). Set by the view
    /// from the instant — never from the glide. The strip still bakes 24 hour cells: a number only
    /// fits in a whole hour cell, so the hour lights up and the capsule below marks the half.
    /// </summary>
    public int SelectedIndex { get; set; }

    public event Action<CityRow>? RemoveRequested;

    /// <summary>(row, hour index, x of the pointer inside the row) while the button is down.</summary>
    public event Action<CityRow, int, int>? TimePicked;

    /// <summary>Raised when the button comes up after a timeline drag.</summary>
    public event Action<CityRow>? TimeDragEnded;
    public event Action<CityRow>? ReorderStarted;
    public event Action<CityRow, int>? ReorderMoved;
    public event Action<CityRow>? ReorderEnded;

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

    // ---------------------------------------------------------------- geometry

    private Rectangle HandleRect =>
        new(Theme.S(8), (Height - Theme.S(18)) / 2, Theme.S(12), Theme.S(18));

    private Rectangle CloseRect =>
        new(Theme.S(26), (Height - Theme.S(12)) / 2, Theme.S(12), Theme.S(12));

    private Rectangle TimelineRect =>
        new(Theme.S(TimelineX), Theme.S(18), Math.Max(Theme.S(120), Width - Theme.S(TimelineX) - Theme.S(14)), Theme.S(32));

    /// <summary>Height of the list viewport, so the row knows where the frame has to stop.</summary>
    public int ViewportHeight { get; set; }

    /// <summary>True while this row is being dragged: its slice would follow the cursor.</summary>
    public bool TimeFrameHidden { get; set; }

    /// <summary>Left edge of the frame in list coordinates. The view animates it; rows only draw it.</summary>
    public float FrameX { get; set; }

    /// <summary>Width in logical px of one hour cell of the timeline.</summary>
    public static float TimelineCellWidth(int containerWidth)
    {
        int left = Theme.S(TimelineX);
        int timelineW = Math.Max(Theme.S(120), containerWidth - left - Theme.S(14));
        return timelineW / (float)CellCount;
    }

    /// <summary>Breathing room between the frame and the hour cell it wraps.</summary>
    public static float FrameInset => Theme.SF(4f);

    /// <summary>
    /// Where the frame rests when showing the given half-hour slot — the animation's target. The
    /// frame wraps a whole hour cell (it is the hour you are looking at); which half of that hour
    /// is selected is the capsule painted inside the lit cell.
    /// </summary>
    public static float FrameLeft(int containerWidth, int selectedIndex)
        => Theme.S(TimelineX)
           + ((Math.Clamp(selectedIndex, 0, SlotCount - 1) / 2) * TimelineCellWidth(containerWidth))
           - FrameInset;

    public static float FrameWidth(int containerWidth) => TimelineCellWidth(containerWidth) + (FrameInset * 2f);

    /// <summary>
    /// The frame's rectangle for a given left edge. <paramref name="top"/>/<paramref name="height"/>
    /// are the vertical slice this piece covers; a 1 px inset keeps the 2 px stroke from being
    /// clipped at the viewport edges.
    /// </summary>
    public static RectangleF FrameRectAt(float left, int containerWidth, float top, float height)
        => new(left, top + 1f, FrameWidth(containerWidth), MathF.Max(0f, height - 2f));

    /// <summary>
    /// Frame outline cut into slices: the top and/or bottom end gets the rounded cap, and the
    /// ends left open stay open — a slice that continues into the next row draws only its two
    /// vertical edges, so the slices join into a single rectangle.
    /// </summary>
    public static GraphicsPath FramePath(RectangleF r, float corner, bool roundTop, bool roundBottom)
    {
        var path = new GraphicsPath();
        if (r.Width <= 0f || r.Height <= 0f) return path;

        float radius = MathF.Min(corner, MathF.Min(r.Width, r.Height) / 2f);
        float d = radius * 2f;
        float top = roundTop ? r.Y + radius : r.Y;
        float bottom = roundBottom ? r.Bottom - radius : r.Bottom;

        // Right side, plus whichever caps it participates in.
        if (roundTop)
        {
            path.AddArc(r.X, r.Y, d, d, 180, 90);          // top-left corner
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);  // top-right corner
        }

        path.AddLine(r.Right, top, r.Right, bottom);

        if (roundBottom)
        {
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);    // bottom-right corner
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);           // bottom-left corner
        }

        // Left side on its own, so it never gets closed off with a horizontal edge.
        path.StartFigure();
        path.AddLine(r.X, top, r.X, bottom);
        return path;
    }

    private bool InHandle(Point p) => HandleRect.Contains(p);
    private bool InClose(Point p) => CloseRect.Contains(p);
    private bool InTimeline(Point p) => TimelineRect.Contains(p);

    // ---------------------------------------------------------------- data

    /// <summary>
    /// Recomputes the 24 cells for a shared absolute window. Called only when the anchor changes,
    /// not once per second: the hour labels depend on the window, not on the current time.
    /// </summary>
    public void SetWindow(DateTimeOffset start)
    {
        if (start == _windowStart) return;
        _windowStart = start;

        var tz = TimeConverter.Zone(City.TzId);
        DateOnly? last = null;

        for (int i = 0; i < CellCount; i++)
        {
            var local = TimeZoneInfo.ConvertTime(start.AddHours(i), tz);
            _cellHours[i] = local.Hour;

            var date = DateOnly.FromDateTime(local.DateTime);
            bool newDay = last is null || date != last.Value;
            _cellNewDay[i] = newDay;
            _cellDayLabels[i] = newDay ? TimeConverter.FormatDayChip(date) : "";
            last = date;
        }

        Invalidate();
    }

    // ---------------------------------------------------------------- input

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (!_draggingTime && !_draggingHandle)
        {
            _hover = false;
            _hoverHandle = false;
            _hoverClose = false;
            _cursorKind = -1;
            Cursor = Cursors.Hand;
            Invalidate();
        }

        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Diag.Trace($"CityRow.OnMouseDown: {City.TzId} at {e.Location} handle={InHandle(e.Location)} close={InClose(e.Location)} timeline={InTimeline(e.Location)}");
        if (e.Button == MouseButtons.Left)
        {
            if (InHandle(e.Location))
            {
                _draggingHandle = true;
                Capture = true;
                ReorderStarted?.Invoke(this);
                return;
            }

            if (InClose(e.Location))
            {
                RemoveRequested?.Invoke(this);
                return;
            }

            if (InTimeline(e.Location))
            {
                _draggingTime = true;
                Capture = true;
                PickAt(e.X);
                return;
            }
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hh = InHandle(e.Location);
        bool hc = InClose(e.Location);
        if (hh != _hoverHandle || hc != _hoverClose)
        {
            _hoverHandle = hh;
            _hoverClose = hc;
            Invalidate();
        }

        UpdateCursor(e.Location);

        if (_draggingHandle)
            ReorderMoved?.Invoke(this, Cursor.Position.Y);
        else if (_draggingTime)
            PickAt(e.X);

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_draggingHandle)
        {
            _draggingHandle = false;
            Capture = false;
            ReorderEnded?.Invoke(this);
            return;
        }

        if (_draggingTime)
        {
            _draggingTime = false;
            Capture = false;
            TimeDragEnded?.Invoke(this);
            return;
        }

        base.OnMouseUp(e);
    }

    private void UpdateCursor(Point p)
    {
        int kind = InHandle(p) ? 1 : InClose(p) ? 2 : InTimeline(p) ? 3 : 4;
        if (kind == _cursorKind) return;
        _cursorKind = kind;
        Cursor = kind switch
        {
            1 => Cursors.SizeAll,
            2 => Cursors.Hand,
            3 => Cursors.SizeWE,
            _ => Cursors.Hand,
        };
    }

    /// <summary>Half-hour slots: each hour cell is split in two, so 14:00 and 14:30 are both hit-able.</summary>
    private void PickAt(int x)
    {
        var area = TimelineRect;
        float slotW = area.Width / (float)SlotCount;
        int slot = (int)Math.Floor((x - area.Left) / slotW);
        slot = Math.Clamp(slot, 0, SlotCount - 1);
        TimePicked?.Invoke(this, slot, x);
    }

    // ---------------------------------------------------------------- paint

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);

        var clip = e.ClipRectangle;

        int pad = Theme.S(6);
        var body = new Rectangle(pad, Theme.S(3), Width - (pad * 2), Height - Theme.S(6));
        if ((IsOrigin || _hover) && body.IntersectsWith(clip))
        {
            using var path = Theme.RoundedRect(body, Theme.SF(7));
            using var fill = new SolidBrush(IsOrigin ? Theme.RowSelected : Theme.SurfaceHover);
            g.FillPath(fill, path);
            if (IsOrigin)
            {
                using var pen = new Pen(Theme.RowSelectedBorder, 1f);
                g.DrawPath(pen, path);
            }
        }

        // Clip-aware from here on: a frame tick only repaints the strip it moved across, so the
        // text columns, the handle and the cells that did not move must not be drawn at all.
        if (clip.IntersectsWith(HandleRect)) PaintHandle(g);
        if (clip.IntersectsWith(CloseRect)) PaintClose(g);
        if (clip.Left <= Theme.S(TimelineX)) PaintText(g);
        PaintTimeline(g, clip);
        PaintTimeFrame(g, clip);
    }

    /// <summary>
    /// Rounded frame around the hour being viewed, painted over the cells. Only the slice of the
    /// rectangle that falls inside this row is drawn, and the caps are rounded exactly where the
    /// frame really starts and ends — the viewport edges — so segments join into one rectangle.
    /// </summary>
    private void PaintTimeFrame(Graphics g, Rectangle clip)
    {
        if (TimeFrameHidden) return;

        int top = Math.Max(0, -Bounds.Y);
        int bottom = Math.Min(Height, ViewportHeight - Bounds.Y);
        if (bottom <= top) return;

        var rect = FrameRectAt(FrameX, Width, top, bottom - top);
        if (!Rectangle.Round(rect).IntersectsWith(clip)) return;

        bool roundTop = Bounds.Y <= 0;
        bool roundBottom = Bounds.Y + Height >= ViewportHeight;

        using var path = FramePath(rect, Theme.SF(8f), roundTop, roundBottom);
        using var pen = new Pen(Theme.Accent, Theme.SF(2f));
        g.DrawPath(pen, path);
    }

    private void PaintHandle(Graphics g)
    {
        var r = HandleRect;
        using var brush = new SolidBrush(_hoverHandle ? Theme.HandleHover : Theme.Handle);

        float dot = MathF.Max(1.6f, Theme.SF(2.2f));
        float gapX = Theme.SF(4f);
        float gapY = Theme.SF(5f);
        float cx = r.Left + (r.Width / 2f);
        float cy = r.Top + (r.Height / 2f);

        for (int col = -1; col <= 0; col++)
        {
            for (int row = -1; row <= 1; row++)
            {
                g.FillEllipse(
                    brush,
                    cx + (col * gapX) - (dot / 2f),
                    cy + (row * gapY) - (dot / 2f),
                    dot,
                    dot);
            }
        }
    }

    private void PaintClose(Graphics g)
    {
        if (!_hover && !_hoverClose) return;

        var r = CloseRect;
        using var pen = new Pen(_hoverClose ? Theme.TextPrimary : Theme.Glyph, Theme.SF(1.4f))
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
        };
        g.DrawLine(pen, r.Left, r.Top, r.Right, r.Bottom);
        g.DrawLine(pen, r.Left, r.Bottom, r.Right, r.Top);
    }

    private void PaintText(Graphics g)
    {
        // Offset, compact ("−3"), like the reference table's left column.
        var offsetRect = new Rectangle(Theme.S(OffsetX), 0, Theme.S(OffsetW), Height);
        TextRenderer.DrawText(g, OffsetText, Theme.OffsetFont, offsetRect, Theme.TextSecondary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // City + abbreviation pill, right-aligned in a fixed column so rows line up.
        int cityX = Theme.S(CityX);
        int cityW = Theme.S(CityW);
        int nameTop = Theme.S(9);
        int nameH = Theme.S(21);
        int pillW = 0;

        if (AbbrText.Length > 0)
        {
            // Measuring text is one of the pricier calls in a paint and the pill only changes
            // when the abbreviation does — so remember the width instead of measuring 60×/s.
            if (!string.Equals(_abbrMeasured, AbbrText, StringComparison.Ordinal))
            {
                _abbrMeasured = AbbrText;
                _abbrPillW = TextRenderer.MeasureText(AbbrText, Theme.AbbrFont).Width + Theme.S(10);
            }

            pillW = _abbrPillW;
            int pillH = Theme.S(16);
            var pill = new Rectangle(cityX + cityW - pillW, nameTop + ((nameH - pillH) / 2), pillW, pillH);

            using var path = Theme.RoundedRect(pill, Theme.SF(4));
            using var fill = new SolidBrush(Theme.AccentSoft);
            g.FillPath(fill, path);

            TextRenderer.DrawText(g, AbbrText, Theme.AbbrFont, pill, Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        int nameW = cityW - pillW - (pillW > 0 ? Theme.S(6) : 0);
        var nameRect = new Rectangle(cityX, nameTop, nameW, nameH);
        TextRenderer.DrawText(g, City.City, Theme.RowNameFont, nameRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Just the offset: cities carry no country label anywhere in the app any more.
        var metaRect = new Rectangle(cityX, Theme.S(31), cityW, Theme.S(17));
        TextRenderer.DrawText(g, OffsetFullText, Theme.RowMetaFont, metaRect, Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Local time + date.
        var timeRect = new Rectangle(Theme.S(TimeX), Theme.S(6), Theme.S(TimeW), Theme.S(26));
        TextRenderer.DrawText(g, TimeText, Theme.RowTimeFont, timeRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var dateRect = new Rectangle(Theme.S(TimeX), Theme.S(32), Theme.S(TimeW), Theme.S(17));
        TextRenderer.DrawText(g, DateText, Theme.RowMetaFont, dateRect, Theme.TextTertiary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    /// <summary>
    /// The strip's cells, baked once. Two things keep the text looking exactly as it does when
    /// drawn straight onto the screen: the bitmap is <b>opaque</b> and painted with the row's own
    /// background (ClearType computes its sub-pixel fringes against the colour underneath, so an
    /// alpha bitmap composites them dark and the digits read bold), and the day labels — which sit
    /// above the cells — are drawn live on the screen DC instead of being blitted.
    /// </summary>
    private void PaintTimeline(Graphics g, Rectangle clip)
    {
        var area = CacheRect;
        if (!area.IntersectsWith(clip)) return;

        EnsureTimelineCache();
        if (_timeline is null) return;

        // Blit only the part that is actually dirty: GDI+ walks the whole source otherwise, which
        // is what made a 40 px frame tick cost as much as a full row repaint.
        var src = Rectangle.Intersect(area, clip);
        if (!src.IsEmpty)
        {
            g.DrawImage(
                _timeline,
                new Rectangle(src.X, src.Y, src.Width, src.Height),
                src.X - area.X,
                src.Y - area.Y,
                src.Width,
                src.Height,
                System.Drawing.GraphicsUnit.Pixel);
        }

        PaintDayLabels(g, area, clip);
        PaintLitCell(g, area, clip);
    }

    /// <summary>Background the strip sits on — the same fill OnPaint puts behind it.</summary>
    private Color StripBackground => IsOrigin ? Theme.RowSelected : _hover ? Theme.SurfaceHover : Theme.Surface;

    /// <summary>Day labels go above the cells (row y 3..17), so they never fit in the cache.</summary>
    private void PaintDayLabels(Graphics g, Rectangle area, Rectangle clip)
    {
        int firstMidnight = -1;
        for (int i = 1; i < CellCount; i++)
        {
            if (_cellNewDay[i]) { firstMidnight = i; break; }
        }

        bool drawStart = firstMidnight < 0 || firstMidnight >= 3;
        float cellW = area.Width / (float)CellCount;

        for (int i = 0; i < CellCount; i++)
        {
            if (!_cellNewDay[i] || (i == 0 && !drawStart)) continue;

            var labelRect = new Rectangle(area.X + (int)(i * cellW), Theme.S(3), Theme.S(74), Theme.S(14));
            if (!labelRect.IntersectsWith(clip)) continue;

            TextRenderer.DrawText(g, _cellDayLabels[i], Theme.CellFont, labelRect, Theme.TextTertiary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>The one cell that reads as "now": drawn live, on top of the baked strip.</summary>
    private void PaintLitCell(Graphics g, Rectangle area, Rectangle clip)
    {
        int slot = Math.Clamp(SelectedIndex, 0, SlotCount - 1);
        int hour = slot / 2;
        float cellW = area.Width / (float)CellCount;
        var cell = new RectangleF(area.X + (hour * cellW) + 1f, Theme.S(18), cellW - 2f, Theme.S(32));
        if (!Rectangle.Round(cell).IntersectsWith(clip)) return;

        using (var path = Theme.RoundedRect(cell, Theme.SF(4)))
        using (var brush = new SolidBrush(Theme.CellSelected))
        {
            g.FillPath(brush, path);
        }

        TextRenderer.DrawText(
            g,
            _cellHours[hour].ToString(CultureInfo.InvariantCulture),
            Theme.CellFontBold,
            Rectangle.Round(cell),
            Theme.CellSelectedText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        // Half-hour capsule: a white pill on the half of the cell being read. The lit cell stays a
        // whole hour because that is the only width a two-digit hour fits in at 820 px; the pill is
        // what makes 14:00 and 14:30 look different, and it slides across when you step half an hour.
        float half = cell.Width / 2f;
        float capX = cell.Left + ((slot & 1) == 1 ? half : 0f) + Theme.SF(1.5f);
        var cap = new RectangleF(capX, cell.Bottom - Theme.SF(8f), half - Theme.SF(3f), Theme.SF(4f));

        if (cap.Width > 1f)
        {
            using var capPath = Theme.RoundedRect(cap, cap.Height / 2f);
            using var capBrush = new SolidBrush(Theme.TextOnAccent);
            g.FillPath(capBrush, capPath);
        }
    }

    private Rectangle CacheRect => new(
        Theme.S(TimelineX),
        Theme.S(18),
        Math.Max(Theme.S(120), Width - Theme.S(TimelineX) - Theme.S(14)),
        Theme.S(32));

    private void EnsureTimelineCache()
    {
        var area = CacheRect;
        if (area.Width <= 0 || area.Height <= 0) return;

        if (_timeline is not null &&
            _timelineW == area.Width && _timelineH == area.Height &&
            _timelineWindow == _windowStart.Ticks &&
            _timelineTheme == Theme.Version &&
            _timelineBg == StripBackground)
        {
            return;
        }

        Color background = StripBackground;
        _timeline?.Dispose();

        // Opaque on purpose: ClearType needs the real colour underneath to compute its fringes,
        // and an alpha bitmap would composite them dark (digits reading bold).
        var bmp = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var cg = Graphics.FromImage(bmp))
        {
            cg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            cg.Clear(background);
            RenderTimeline(cg, area.Width);
        }

        _timeline = bmp;
        _timelineW = area.Width;
        _timelineH = area.Height;
        _timelineWindow = _windowStart.Ticks;
        _timelineTheme = Theme.Version;
        _timelineBg = background;
    }

    /// <summary>Draws the 24 cell tones and their numbers into the cache bitmap (its own coords).</summary>
    private void RenderTimeline(Graphics g, int width)
    {
        float cellW = width / (float)CellCount;
        float height = Theme.S(32);

        // GDI+ with grid-fit ClearType: TextRenderer (pure GDI) comes out unantialiased when the
        // destination is this off-screen bitmap, which read as bold and ragged on screen.
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        using var ink = new SolidBrush(Theme.TimelineText);

        for (int i = 0; i < CellCount; i++)
        {
            float x = i * cellW;
            var cell = new RectangleF(x + 1f, 0f, cellW - 2f, height);

            using (var path = Theme.RoundedRect(cell, Theme.SF(4)))
            using (var brush = new SolidBrush(Tone(_cellHours[i])))
            {
                g.FillPath(brush, path);
            }

            g.DrawString(
                _cellHours[i].ToString(CultureInfo.InvariantCulture),
                Theme.CellFont,
                ink,
                cell,
                format);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timeline?.Dispose();
            _timeline = null;
        }

        base.Dispose(disposing);
    }

    /// <summary>Night / twilight / day tones. Three steps are enough to read the day at a glance.</summary>
    private static Color Tone(int hour) => hour switch
    {
        >= 7 and <= 17 => Theme.TimelineDay,
        >= 5 and <= 6 => Theme.TimelineTwilight,
        >= 18 and <= 20 => Theme.TimelineTwilight,
        _ => Theme.TimelineNight,
    };

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }
}
