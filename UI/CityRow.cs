using System.Globalization;
using MonkiClock.Core;

namespace MonkiClock.UI;

/// <summary>
/// One city line: offset, city + abbreviation, local time, and a 24-hour timeline strip.
/// Hand-painted (no child controls) so a row costs one handle and one paint pass.
/// </summary>
internal sealed class CityRow : Control
{
    private const int CellCount = 24;

    // Logical x positions. Fixed columns keep every row aligned like a table.
    private const int OffsetX = 42;
    private const int OffsetW = 42;
    private const int CityX = 92;
    private const int CityW = 170;
    private const int TimeX = 270;
    private const int TimeW = 90;
    private const int TimelineX = 368;

    private readonly int[] _cellHours = new int[CellCount];
    private readonly bool[] _cellNewDay = new bool[CellCount];
    private readonly string[] _cellDayLabels = new string[CellCount];

    private DateTimeOffset _windowStart = DateTimeOffset.MinValue;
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
    public int SelectedIndex { get; set; }

    public event Action<CityRow>? RemoveRequested;
    public event Action<CityRow, int>? TimePicked;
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

    /// <summary>
    /// Bar marking the viewed hour, running the full height of its container. Every row and the
    /// list itself use this same maths, so the segments line up into one continuous vertical line
    /// no matter where the rows are scrolled.
    /// </summary>
    public static RectangleF TimeBarRect(int containerWidth, int selectedIndex, float height)
    {
        int left = Theme.S(TimelineX);
        int timelineW = Math.Max(Theme.S(120), containerWidth - left - Theme.S(14));
        float cellW = timelineW / 24f;

        // Sit in the gap just left of the selected cell: the cell itself covers the right half,
        // and the day labels (which start on the cell) stay legible.
        float x = left + (Math.Clamp(selectedIndex, 0, 23) * cellW) - Theme.SF(1f);
        float w = Theme.SF(3f);
        return new RectangleF(x - (w / 2f), 0f, w, height);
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

    private void PickAt(int x)
    {
        var area = TimelineRect;
        float cellW = area.Width / (float)CellCount;
        int index = (int)Math.Floor((x - area.Left) / cellW);
        index = Math.Clamp(index, 0, CellCount - 1);
        TimePicked?.Invoke(this, index);
    }

    // ---------------------------------------------------------------- paint

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);

        int pad = Theme.S(6);
        var body = new Rectangle(pad, Theme.S(3), Width - (pad * 2), Height - Theme.S(6));
        if (IsOrigin || _hover)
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

        PaintHandle(g);
        PaintClose(g);
        PaintText(g);
        PaintTimeBar(g);
        PaintTimeline(g);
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
            var size = TextRenderer.MeasureText(AbbrText, Theme.AbbrFont);
            pillW = size.Width + Theme.S(10);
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

        var countryRect = new Rectangle(cityX, Theme.S(31), cityW, Theme.S(17));
        TextRenderer.DrawText(g, CountryText(), Theme.RowMetaFont, countryRect, Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Local time + date.
        var timeRect = new Rectangle(Theme.S(TimeX), Theme.S(6), Theme.S(TimeW), Theme.S(26));
        TextRenderer.DrawText(g, TimeText, Theme.RowTimeFont, timeRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var dateRect = new Rectangle(Theme.S(TimeX), Theme.S(32), Theme.S(TimeW), Theme.S(17));
        TextRenderer.DrawText(g, DateText, Theme.RowMetaFont, dateRect, Theme.TextTertiary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private string CountryText()
    {
        var country = ZoneCatalog.CountryName(City.CountryCode);
        if (City.CountryCode == "XX" || country == OffsetFullText) return country;
        return $"{country} \u00b7 {OffsetFullText}";
    }

    /// <summary>The vertical marker for the viewed hour; painted before the cells so they sit on it.</summary>
    private void PaintTimeBar(Graphics g)
    {
        var bar = TimeBarRect(Width, SelectedIndex, Height);
        using var path = Theme.RoundedRect(bar, Theme.SF(1.5f));
        using var brush = new SolidBrush(Theme.Accent);
        g.FillPath(brush, path);
    }

    private void PaintTimeline(Graphics g)
    {
        var area = TimelineRect;
        float cellW = area.Width / (float)CellCount;

        // Only label the first cell if the next midnight is not immediately on top of it.
        int firstMidnight = -1;
        for (int i = 1; i < CellCount; i++)
        {
            if (_cellNewDay[i]) { firstMidnight = i; break; }
        }
        bool drawStart = firstMidnight < 0 || firstMidnight >= 3;

        for (int i = 0; i < CellCount; i++)
        {
            float x = area.Left + (i * cellW);
            var cell = new RectangleF(x + 1f, area.Top, cellW - 2f, area.Height);
            bool selected = i == SelectedIndex;

            using (var path = Theme.RoundedRect(cell, Theme.SF(4)))
            using (var brush = new SolidBrush(selected ? Theme.CellSelected : Tone(_cellHours[i])))
            {
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(
                g,
                _cellHours[i].ToString(CultureInfo.InvariantCulture),
                selected ? Theme.CellFontBold : Theme.CellFont,
                Rectangle.Round(cell),
                selected ? Theme.CellSelectedText : Theme.TimelineText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            if (_cellNewDay[i] && (i > 0 || drawStart))
            {
                var labelRect = new Rectangle((int)x, Theme.S(3), Theme.S(74), Theme.S(14));
                TextRenderer.DrawText(g, _cellDayLabels[i], Theme.CellFont, labelRect, Theme.TextTertiary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }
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
