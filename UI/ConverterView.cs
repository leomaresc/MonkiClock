using MonkiClock.Core;

namespace MonkiClock.UI;

/// <summary>
/// The whole converter surface: origin picker, time field, day chips, city timelines and footer.
/// Shared by the tray popup and the normal window, so both always behave identically.
/// </summary>
internal sealed class ConverterView : UserControl
{
    private const int Pad = 14;
    private const int OriginW = 300;
    private const int TimeW = 130;
    private const int NowW = 66;
    private const int ThemeBtnW = 68;
    private const int DateW = 170;

    private enum Hot { None, Origin, Time, Now, Theme, PrevDay, NextDay, Add, Chip }

    private readonly AppSettings _settings;
    private readonly List<CityZone> _cities;
    private readonly List<CityRow> _rows = new();
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };

    private BufferedPanel _listPanel = null!;
    private ScrollIndicator _scrollBar = null!;
    private TextBox _timeBox = null!;

    private string _originTz;
    private bool _live;
    private TimeSpan _fixedTime;
    private DateOnly _selectedDate;
    private DateOnly _dayWindowStart;
    private bool _editing;
    private bool _updatingText;
    private bool _built;
    private string _timeText = "";
    private string _dateText = "";
    private int _scrollOffset;
    private Bitmap? _headerIcon;

    private Rectangle _originRect;
    private Rectangle _timeRect;
    private Rectangle _nowRect;
    private Rectangle _themeRect;
    private Rectangle _prevDayRect;
    private Rectangle _nextDayRect;
    private Rectangle _dateLabelRect;
    private int _selectedIndex;
    private readonly List<(Rectangle Rect, DateOnly Date)> _dayChips = new();

    private Hot _hot;
    private int _hotChip = -1;

    private int _dragFromIndex = -1;
    private int _dragTargetIndex = -1;
    private CityRow? _draggedRow;

    public bool ShowTail { get; set; } = true;

    /// <summary>Raised when the user asks to close (ESC). The host decides whether to honour it.</summary>
    public event Action? CloseRequested;

    /// <summary>Raised when rows are added/removed, so a popup can resize itself.</summary>
    public event Action? LayoutChanged;

    public ConverterView(AppSettings settings, List<CityZone> cities, bool isPopup)
    {
        _settings = settings;
        _cities = cities;
        _originTz = settings.Origin;
        _live = settings.LiveByDefault;
        _fixedTime = DateTime.Now.TimeOfDay;
        ShowTail = isPopup;

        DoubleBuffered = true;
        BackColor = Theme.Surface;
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        var today = TimeConverter.LocalDate(DateTimeOffset.Now, _originTz);
        _selectedDate = today;
        _dayWindowStart = today;

        _tick.Tick += (_, _) => RefreshData();
        BuildUi();
    }

    /// <summary>Height a popup needs for its current rows. The window mode ignores it.</summary>
    public int PreferredPopupHeight =>
        Theme.S(Theme.HeaderHeight + Theme.DayStripHeight
                + (Math.Min(_rows.Count, Theme.MaxVisibleRows) * Theme.RowHeight)
                + Theme.FooterHeight + (ShowTail ? Theme.TailHeight : 0));

    public int RowCount => _rows.Count;

    // ---------------------------------------------------------------- build

    private void BuildUi()
    {
        _originTz = _cities.Any(c => c.TzId == _originTz) ? _originTz : _cities.First().TzId;

        Diag.Trace($"ConverterView: live={_live} origin={_originTz} cities={_cities.Count} dark={Theme.IsDark}");

        _listPanel = new BufferedPanel
        {
            BackColor = Theme.Surface,
            TabStop = false,
        };
        Controls.Add(_listPanel);

        // The frame is drawn by the rows themselves (so it sits above their cells); this paints
        // the slice that falls on empty list space, under them.
        _listPanel.UnderlayPaint = PaintFrameBackdrop;

        _scrollBar = new ScrollIndicator();
        _listPanel.Controls.Add(_scrollBar);

        _timeBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.InputSurface,
            ForeColor = Theme.TextPrimary,
            Font = Theme.BigTimeFont,
            TextAlign = HorizontalAlignment.Right,
            TabStop = false,
            Visible = false,
        };
        _timeBox.TextChanged += OnTimeTextChanged;
        _timeBox.KeyDown += OnTimeKeyDown;
        ApplyInputTheme();
        Controls.Add(_timeBox);

        foreach (var city in _cities) AddRowControl(city);

        _built = true;
        LayoutUi();
        RefreshData();

        if (_live) _tick.Start();
    }

    private void AddRowControl(CityZone city)
    {
        var row = new CityRow(city);
        row.RemoveRequested += r => RemoveCity(r.City);
        row.TimePicked += (_, index) => OnTimePicked(index);
        row.ReorderStarted += OnReorderStarted;
        row.ReorderMoved += OnReorderMoved;
        row.ReorderEnded += _ => OnReorderEnded();
        row.MouseUp += OnRowMouseUp;
        _rows.Add(row);
        _listPanel.Controls.Add(row);
    }

    private void OnRowMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || sender is not CityRow row) return;

        var menu = new ContextMenuStrip();
        MenuTheme.Apply(menu);

        var use = new ToolStripMenuItem("Usar como origen") { Enabled = row.City.TzId != _originTz };
        use.Click += (_, _) => OnCityChosen(row.City);
        menu.Items.Add(use);

        var remove = new ToolStripMenuItem("Quitar de la lista") { Enabled = _rows.Count > 1 };
        var captured = row.City;
        remove.Click += (_, _) => RemoveCity(captured);
        menu.Items.Add(remove);

        menu.Show(row, new Point(row.Width / 2, row.Height / 2));
    }

    private void RemoveCity(CityZone city)
    {
        if (_rows.Count <= 1) return;

        var row = _rows.Find(r => r.City.TzId == city.TzId);
        if (row is null) return;

        _rows.Remove(row);
        _listPanel.Controls.Remove(row);
        row.Dispose();

        _settings.Pinned.Remove(city.TzId);
        if (_originTz == city.TzId)
        {
            _originTz = _rows[0].City.TzId;
            _settings.Origin = _originTz;
        }

        SettingsStore.Save(_settings);

        LayoutUi();
        RefreshData();
        LayoutChanged?.Invoke();
    }

    private void AddCity(CityZone city)
    {
        if (_rows.Any(r => r.City.TzId == city.TzId)) return;

        _settings.Pinned.Add(city.TzId);
        SettingsStore.Save(_settings);

        AddRowControl(city);
        LayoutUi();
        RefreshData();

        _scrollOffset = MaxScroll;
        ApplyScroll();
        LayoutChanged?.Invoke();
    }

    // ---------------------------------------------------------------- layout

    private int HeaderH => Theme.S(Theme.HeaderHeight);
    private int DayStripH => Theme.S(Theme.DayStripHeight);
    private int FooterH => Theme.S(Theme.FooterHeight);
    private int TailH => ShowTail ? Theme.S(Theme.TailHeight) : 0;
    private int RowH => Theme.S(Theme.RowHeight);
    private int ListTop => HeaderH + DayStripH;
    private int BodyBottom => Height - TailH;
    private int FooterTop => BodyBottom - FooterH;
    private int ViewportH => Math.Max(RowH, FooterTop - ListTop);
    private int ContentH => _rows.Count * RowH;
    private int MaxScroll => Math.Max(0, ContentH - ViewportH);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_built) LayoutUi();
    }

    private void LayoutUi()
    {
        if (!_built) return;

        int w = Width;
        int pad = Theme.S(Pad);

        int fieldH = Theme.S(34);
        int fieldTop = (HeaderH - fieldH) / 2;

        _originRect = new Rectangle(pad, fieldTop, Theme.S(OriginW), fieldH);
        _timeRect = new Rectangle(_originRect.Right + Theme.S(10), fieldTop, Theme.S(TimeW), fieldH);
        _nowRect = new Rectangle(_timeRect.Right + Theme.S(8), fieldTop + Theme.S(4), Theme.S(NowW), fieldH - Theme.S(8));
        _themeRect = new Rectangle(
            w - pad - Theme.S(DateW) - Theme.S(8) - Theme.S(ThemeBtnW),
            (HeaderH - Theme.S(26)) / 2,
            Theme.S(ThemeBtnW),
            Theme.S(26));
        _dateLabelRect = new Rectangle(_themeRect.Right + Theme.S(8), 0, Theme.S(DateW), HeaderH);

        int chipH = Theme.S(26);
        int chipTop = HeaderH + ((DayStripH - chipH) / 2);
        int arrowW = Theme.S(28);
        int gap = Theme.S(6);
        int avail = w - (pad * 2) - (arrowW * 2) - (Theme.S(10) * 2);
        int chipW = Math.Max(Theme.S(54), Math.Min(Theme.S(96), (avail - (gap * 6)) / 7));
        int groupW = (chipW * 7) + (gap * 6);
        int groupX = (w - groupW) / 2;

        _prevDayRect = new Rectangle(groupX - arrowW - Theme.S(10), chipTop, arrowW, chipH);
        _nextDayRect = new Rectangle(groupX + groupW + Theme.S(10), chipTop, arrowW, chipH);

        _dayChips.Clear();
        for (int i = 0; i < 7; i++)
        {
            var rect = new Rectangle(groupX + (i * (chipW + gap)), chipTop, chipW, chipH);
            _dayChips.Add((rect, _dayWindowStart.AddDays(i)));
        }

        _timeBox.Bounds = new Rectangle(
            _timeRect.X + Theme.S(12),
            _timeRect.Y + ((_timeRect.Height - _timeBox.PreferredHeight) / 2),
            _timeRect.Width - Theme.S(24),
            _timeBox.PreferredHeight);

        _listPanel.Bounds = new Rectangle(0, ListTop, w, ViewportH);

        int barW = Theme.S(8);
        _scrollBar.Bounds = new Rectangle(w - barW - Theme.S(2), 0, barW, ViewportH);

        ApplyScroll();
        Invalidate();
    }

    private void ApplyScroll()
    {
        int total = ContentH;
        int view = ViewportH;
        _scrollOffset = Math.Clamp(_scrollOffset, 0, Math.Max(0, total - view));

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].ViewportHeight = view;
            if (_rows[i] == _draggedRow) continue;
            _rows[i].Bounds = new Rectangle(0, (i * RowH) - _scrollOffset, _listPanel.Width, RowH);
        }

        if (total <= view)
        {
            _scrollBar.Visible = false;
        }
        else
        {
            _scrollBar.Visible = true;
            _scrollBar.BringToFront();
            float ratio = (float)view / total;
            float start = (float)_scrollOffset / Math.Max(1, total - view);
            _scrollBar.Set(start, ratio);
        }

        _listPanel.Invalidate();
    }

    public void ScrollBy(int pixels)
    {
        if (MaxScroll <= 0) return;
        _scrollOffset = Math.Clamp(_scrollOffset + pixels, 0, MaxScroll);
        ApplyScroll();
    }

    /// <summary>Wheel routing: child rows would otherwise swallow it.</summary>
    public bool HandleWheel(int delta)
    {
        if (!_built || IsDisposed) return false;
        if (!_listPanel.Bounds.Contains(PointToClient(Cursor.Position))) return false;
        if (MaxScroll <= 0) return false;
        ScrollBy(-Math.Sign(delta) * RowH);
        return true;
    }

    // ---------------------------------------------------------------- theme

    private void ApplyInputTheme()
    {
        _timeBox.BackColor = Theme.InputSurface;
        _timeBox.ForeColor = Theme.TextPrimary;
    }

    public void ReloadTheme()
    {
        BackColor = Theme.Surface;
        if (_built) _listPanel.BackColor = Theme.Surface;
        ApplyInputTheme();
        _headerIcon?.Dispose();
        _headerIcon = null;
        Invalidate(true);
    }

    // ---------------------------------------------------------------- data

    private DateTimeOffset WindowStart() => TimeConverter.StartOfDay(_originTz, _selectedDate);

    private DateTimeOffset Instant()
        => _live
            ? DateTimeOffset.Now
            : TimeConverter.WallClock(_originTz, _selectedDate, _fixedTime);

    private void RefreshData()
    {
        if (!_built) return;

        // Tripwire for this panel: the origin row and the header read the same instant, so if they
        // ever disagree a previous update was cut short and rows are showing mixed moments.
        if (_rows.Count > 0 && !_editing && _rows[0].TimeText != _timeText)
            Diag.Trace($"RefreshData: filas desfasadas hdr={_timeText} row0={_rows[0].TimeText} sel={_selectedIndex}");

        var instant = Instant();
        var originLocal = TimeConverter.InZone(instant, _originTz);

        if (_live)
        {
            var today = DateOnly.FromDateTime(originLocal.DateTime);
            if (today != _selectedDate)
            {
                _selectedDate = today;
                if (today < _dayWindowStart || today > _dayWindowStart.AddDays(6))
                {
                    _dayWindowStart = today;
                    LayoutUi();
                }
            }
        }

        var start = WindowStart();
        int selected = (int)Math.Floor((instant - start).TotalHours);
        _selectedIndex = Math.Clamp(selected, 0, 23);

        // Phase 1: work out every row's text first. If anything throws, no row has been touched
        // yet, so the panel keeps one consistent state instead of a half-updated one.
        var texts = new List<(CityRow Row, string Time, string Date, string Off, string OffFull, string Abbr)>(_rows.Count);
        foreach (var row in _rows)
        {
            var local = TimeConverter.InZone(instant, row.City.TzId);
            texts.Add((row,
                TimeConverter.FormatTime(local),
                TimeConverter.FormatWeekdayDate(local),
                TimeConverter.OffsetNumber(local),
                TimeConverter.OffsetLabel(local),
                TimeConverter.Abbreviation(row.City.TzId, instant)));
        }

        // Phase 2: publish. Every row gets the same instant and the same selected hour.
        for (int i = 0; i < texts.Count; i++)
        {
            var row = texts[i].Row;
            row.TimeText = texts[i].Time;
            row.DateText = texts[i].Date;
            row.OffsetText = texts[i].Off;
            row.OffsetFullText = texts[i].OffFull;
            row.AbbrText = texts[i].Abbr;
            row.SelectedIndex = _selectedIndex;
            row.IsOrigin = row.City.TzId == _originTz;
            row.SetWindow(start);
            row.Invalidate();
        }

        if (!_editing) _timeText = TimeConverter.FormatTime(originLocal);
        _dateText = TimeConverter.FormatWeekdayDate(originLocal);

        // Paint now instead of waiting for the queue: while the pointer is flying across the
        // timeline, input messages outrank WM_PAINT, so rows that repaint a beat apart show
        // different hours and the frame looks broken. Flushing here keeps them in lockstep.
        for (int i = 0; i < texts.Count; i++) texts[i].Row.Update();
        Invalidate(true);
        Update();
    }

    private void SetTimeText(string text)
    {
        _timeText = text;
        if (!_editing) return;

        _updatingText = true;
        int caret = _timeBox.SelectionStart;
        _timeBox.Text = text;
        _timeBox.SelectionStart = Math.Min(caret, text.Length);
        _updatingText = false;
    }

    // ---------------------------------------------------------------- editing

    private void BeginEdit()
    {
        _editing = true;
        _updatingText = true;
        _timeBox.Text = _timeText;
        _updatingText = false;
        _timeBox.Visible = true;
        _timeBox.Focus();
        _timeBox.SelectAll();
        Invalidate(_timeRect);

        BeginInvoke(() =>
        {
            if (!_editing || IsDisposed) return;
            _timeBox.SelectAll();
            Diag.Trace($"BeginEdit: text='{_timeBox.Text}' sel={_timeBox.SelectionStart}+{_timeBox.SelectionLength}");
        });
    }

    private void EndEdit()
    {
        if (!_editing) return;
        _editing = false;
        _timeBox.Visible = false;
        Invalidate(_timeRect);
    }

    private void OnTimeTextChanged(object? sender, EventArgs e)
    {
        if (_updatingText || !_built || !_editing) return;

        bool ok = TimeConverter.TryParseTime(_timeBox.Text, out var parsed);
        Diag.Trace($"TimeChanged: text='{_timeBox.Text}' ok={ok} parsed={parsed} live={_live}");

        if (ok)
        {
            _live = false;
            _fixedTime = parsed;
            _tick.Stop();
            RefreshData();
        }
    }

    private void OnTimeKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                CommitTime();
                EndEdit();
                e.SuppressKeyPress = true;
                break;
            case Keys.Escape:
                EndEdit();
                RefreshData();
                e.SuppressKeyPress = true;
                break;
            case Keys.Up:
            case Keys.Down:
                NudgeOrigin(e.KeyCode == Keys.Up ? -1 : 1);
                e.SuppressKeyPress = true;
                break;
        }
    }

    private void CommitTime()
    {
        if (!_editing) return;

        Diag.Trace($"CommitTime: live={_live} text='{_timeBox.Text}'");

        if (_live || !TimeConverter.TryParseTime(_timeBox.Text, out var parsed))
        {
            SetTimeText(TimeConverter.FormatTime(TimeConverter.InZone(Instant(), _originTz)));
        }
        else
        {
            _fixedTime = parsed;
            SetTimeText($"{parsed.Hours:00}:{parsed.Minutes:00}");
        }

        RefreshData();
    }

    // ---------------------------------------------------------------- actions

    private void OnTimePicked(int index)
    {
        var instant = WindowStart().AddHours(index);
        var local = TimeConverter.InZone(instant, _originTz);

        _fixedTime = local.TimeOfDay;
        _live = false;
        _tick.Stop();
        RefreshData();
    }

    private void SelectDate(DateOnly date)
    {
        _selectedDate = date;
        _live = false;
        _tick.Stop();
        RefreshData();
    }

    private void ShiftDays(int days)
    {
        _dayWindowStart = _dayWindowStart.AddDays(days);
        LayoutUi();
        Invalidate();
    }

    private void BackToLive()
    {
        _live = true;
        var today = TimeConverter.LocalDate(DateTimeOffset.Now, _originTz);
        _selectedDate = today;
        if (today < _dayWindowStart || today > _dayWindowStart.AddDays(6))
        {
            _dayWindowStart = today;
            LayoutUi();
        }

        _tick.Start();
        RefreshData();
    }

    private void OnCityChosen(CityZone city)
    {
        _originTz = city.TzId;
        _settings.Origin = city.TzId;
        SettingsStore.Save(_settings);
        RefreshData();
        Invalidate();
    }

    private void NudgeOrigin(int step)
    {
        int idx = _rows.FindIndex(r => r.City.TzId == _originTz);
        if (idx < 0) return;
        idx = ((idx + step) % _rows.Count + _rows.Count) % _rows.Count;
        OnCityChosen(_rows[idx].City);
    }

    // ---------------------------------------------------------------- reorder

    private void OnReorderStarted(CityRow row)
    {
        _dragFromIndex = _rows.IndexOf(row);
        _dragTargetIndex = _dragFromIndex;
        _draggedRow = row;
        row.TimeFrameHidden = true; // the backdrop keeps the frame in place while it is lifted
        row.BringToFront();
    }

    private void OnReorderMoved(CityRow row, int screenY)
    {
        if (_draggedRow is null) return;

        var p = _listPanel.PointToClient(new Point(0, screenY));
        int y = p.Y + _scrollOffset - (RowH / 2);
        y = Math.Clamp(y, 0, Math.Max(0, ContentH - RowH));
        row.Bounds = new Rectangle(0, y, _listPanel.Width, RowH);
        _dragTargetIndex = Math.Clamp((int)Math.Round((y + (RowH / 2)) / (double)RowH), 0, _rows.Count);
        _listPanel.Invalidate();
    }

    private void OnReorderEnded()
    {
        if (_draggedRow is null) return;

        int from = _dragFromIndex;
        int to = Math.Clamp(_dragTargetIndex, 0, _rows.Count);
        _draggedRow.TimeFrameHidden = false;
        _draggedRow = null;
        _dragFromIndex = -1;
        _dragTargetIndex = -1;

        if (to > from) to--;
        if (from >= 0 && to != from)
        {
            var row = _rows[from];
            _rows.RemoveAt(from);
            _rows.Insert(Math.Clamp(to, 0, _rows.Count), row);

            _settings.Pinned.Clear();
            foreach (var r in _rows) _settings.Pinned.Add(r.City.TzId);
            SettingsStore.Save(_settings);
        }

        LayoutUi();
        RefreshData();
    }

    // ---------------------------------------------------------------- paint

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using (var bg = new SolidBrush(Theme.Surface))
            g.FillRectangle(bg, ClientRectangle);

        using (var headerBg = new SolidBrush(Theme.HeaderSurface))
            g.FillRectangle(headerBg, 0, 0, Width, ListTop);

        PaintHeader(g);
        PaintDayStrip(g);
        PaintFooter(g);

        using var divider = new Pen(Theme.Divider, 1f);
        g.DrawLine(divider, 0, HeaderH, Width, HeaderH);
        g.DrawLine(divider, 0, ListTop, Width, ListTop);
        g.DrawLine(divider, 0, FooterTop, Width, FooterTop);
    }

    /// <summary>
    /// Same rounded frame, drawn under the rows so the slice that lands on empty list space (when
    /// there are fewer rows than fit) still shows. Rows paint their own slice on top of their cells.
    /// </summary>
    private void PaintFrameBackdrop(Graphics g)
    {
        var rect = CityRow.FrameRect(_listPanel.Width, _selectedIndex, 0f, _listPanel.Height);
        using var path = CityRow.FramePath(rect, Theme.SF(8f), roundTop: true, roundBottom: true);
        using var pen = new Pen(Theme.Accent, Theme.SF(2f));
        g.DrawPath(pen, path);
    }

    private void PaintHeader(Graphics g)
    {
        int iconS = Theme.S(20);
        int ix = Theme.S(Pad);
        _headerIcon ??= AppIcons.ClockColor(64);
        g.DrawImage(_headerIcon, new Rectangle(ix, (HeaderH - iconS) / 2, iconS, iconS));

        // Origin pill
        using (var path = Theme.RoundedRect(_originRect, Theme.SF(7)))
        {
            using var fill = new SolidBrush(_hot == Hot.Origin ? Theme.SurfaceHover : Theme.InputSurface);
            g.FillPath(fill, path);
            using var stroke = new Pen(_hot == Hot.Origin ? Theme.Accent : Theme.InputBorder, 1f);
            g.DrawPath(stroke, path);
        }

        int gi = Theme.S(15);
        int gx = _originRect.Left + Theme.S(11);
        var globe = new Rectangle(gx, _originRect.Top + ((_originRect.Height - gi) / 2), gi, gi);
        using (var pen = new Pen(Theme.TextSecondary, Theme.SF(1.2f)))
        {
            g.DrawEllipse(pen, globe);
            g.DrawLine(pen, globe.Left, globe.Top + (globe.Height / 2f), globe.Right, globe.Top + (globe.Height / 2f));
            g.DrawEllipse(pen, globe.Left + (globe.Width / 4f), globe.Top, globe.Width / 2f, globe.Height);
        }

        var originCity = ZoneCatalog.Get(_originTz);
        var labelRect = new Rectangle(gx + gi + Theme.S(9), _originRect.Top, _originRect.Right - (gx + gi + Theme.S(30)), _originRect.Height);
        TextRenderer.DrawText(g, ZoneCatalog.DisplayName(originCity), Theme.TitleFont, labelRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Chevron
        using (var pen = new Pen(Theme.TextSecondary, Theme.SF(1.4f))
               {
                   StartCap = System.Drawing.Drawing2D.LineCap.Round,
                   EndCap = System.Drawing.Drawing2D.LineCap.Round,
               })
        {
            int cx = _originRect.Right - Theme.S(15);
            int cy = _originRect.Top + (_originRect.Height / 2) - Theme.S(1);
            g.DrawLine(pen, cx - Theme.S(4), cy, cx, cy + Theme.S(4));
            g.DrawLine(pen, cx, cy + Theme.S(4), cx + Theme.S(4), cy);
        }

        // Time field
        using (var path = Theme.RoundedRect(_timeRect, Theme.SF(7)))
        {
            using var fill = new SolidBrush(Theme.InputSurface);
            g.FillPath(fill, path);
            using var stroke = new Pen(_editing ? Theme.Accent : Theme.InputBorder, 1f);
            g.DrawPath(stroke, path);
        }

        if (!_editing)
        {
            TextRenderer.DrawText(g, _timeText, Theme.BigTimeFont, _timeBox.Bounds, Theme.TextPrimary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // "Ahora"
        using (var path = Theme.RoundedRect(_nowRect, Theme.SF(6)))
        {
            if (!_live)
            {
                using var fill = new SolidBrush(_hot == Hot.Now ? Theme.Accent : Theme.AccentSoft);
                g.FillPath(fill, path);
            }
            else if (_hot == Hot.Now)
            {
                using var fill = new SolidBrush(Theme.SurfaceHover);
                g.FillPath(fill, path);
            }
        }

        TextRenderer.DrawText(g, "Ahora", Theme.ChipFont, _nowRect, _live ? Theme.TextTertiary : (_hot == Hot.Now ? Theme.TextOnAccent : Theme.Accent),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // Selected date, right aligned
        TextRenderer.DrawText(g, _dateText, Theme.RowNameFont, _dateLabelRect, Theme.TextSecondary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        PaintThemeButton(g);
    }

    private void PaintThemeButton(Graphics g)
    {
        bool hot = _hot == Hot.Theme;

        if (hot)
        {
            using var path = Theme.RoundedRect(_themeRect, Theme.SF(6));
            using var fill = new SolidBrush(Theme.SurfaceHover);
            g.FillPath(fill, path);
        }

        var label = new Rectangle(
            _themeRect.X + Theme.S(6), _themeRect.Y, _themeRect.Width - Theme.S(18), _themeRect.Height);

        TextRenderer.DrawText(g, "Tema", Theme.ChipFont, label, hot ? Theme.Accent : Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using (var pen = new Pen(hot ? Theme.Accent : Theme.TextTertiary, Theme.SF(1.4f))
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
        })
        {
            int cx = _themeRect.Right - Theme.S(11);
            int cy = _themeRect.Top + (_themeRect.Height / 2) - Theme.S(1);
            g.DrawLine(pen, cx - Theme.S(4), cy, cx, cy + Theme.S(4));
            g.DrawLine(pen, cx, cy + Theme.S(4), cx + Theme.S(4), cy);
        }
    }

    private void PaintDayStrip(Graphics g)
    {
        PaintArrow(g, _prevDayRect, left: true, _hot == Hot.PrevDay);
        PaintArrow(g, _nextDayRect, left: false, _hot == Hot.NextDay);

        var today = TimeConverter.LocalDate(DateTimeOffset.Now, _originTz);

        for (int i = 0; i < _dayChips.Count; i++)
        {
            var (rect, date) = _dayChips[i];
            bool selected = date == _selectedDate;
            bool isToday = date == today;
            bool hot = _hot == Hot.Chip && _hotChip == i;

            Color fill, border, text;
            if (selected)
            {
                fill = Theme.Accent;
                border = Theme.Accent;
                text = Theme.CellSelectedText;
            }
            else
            {
                fill = hot ? Theme.SurfaceHover : Theme.InputSurface;
                border = isToday ? Theme.Accent : Theme.InputBorder;
                text = isToday ? Theme.Accent : Theme.TextSecondary;
            }

            using (var path = Theme.RoundedRect(rect, Theme.SF(6)))
            {
                using var fillBrush = new SolidBrush(fill);
                g.FillPath(fillBrush, path);
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, TimeConverter.FormatDayChip(date), Theme.DayChipFont, rect, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private static void PaintArrow(Graphics g, Rectangle rect, bool left, bool hot)
    {
        if (hot)
        {
            using var path = Theme.RoundedRect(rect, Theme.SF(6));
            using var fill = new SolidBrush(Theme.SurfaceHover);
            g.FillPath(fill, path);
        }

        using var pen = new Pen(hot ? Theme.TextPrimary : Theme.TextSecondary, Theme.SF(1.6f))
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round,
        };

        int cx = rect.Left + (rect.Width / 2);
        int cy = rect.Top + (rect.Height / 2);
        int w = Theme.S(4);
        int h = Theme.S(6);

        if (left)
        {
            g.DrawLine(pen, cx + (w / 2), cy - h, cx - (w / 2), cy);
            g.DrawLine(pen, cx - (w / 2), cy, cx + (w / 2), cy + h);
        }
        else
        {
            g.DrawLine(pen, cx - (w / 2), cy - h, cx + (w / 2), cy);
            g.DrawLine(pen, cx + (w / 2), cy, cx - (w / 2), cy + h);
        }
    }

    private void PaintFooter(Graphics g)
    {
        if (_hot == Hot.Add)
        {
            var body = new Rectangle(Theme.S(6), FooterTop + Theme.S(3), Width - Theme.S(12), FooterH - Theme.S(6));
            using var path = Theme.RoundedRect(body, Theme.SF(7));
            using var fill = new SolidBrush(Theme.SurfaceHover);
            g.FillPath(fill, path);
        }

        using var pen = new Pen(Theme.TextPrimary, Theme.SF(1.5f))
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
        };

        int plusX = Theme.S(Pad) + Theme.S(9);
        int plusY = FooterTop + (FooterH / 2);
        g.DrawLine(pen, plusX - Theme.S(7), plusY, plusX + Theme.S(7), plusY);
        g.DrawLine(pen, plusX, plusY - Theme.S(7), plusX, plusY + Theme.S(7));

        var addText = new Rectangle(plusX + Theme.S(16), FooterTop, Width - plusX - Theme.S(30), FooterH);
        TextRenderer.DrawText(g, "Agregar ciudad o zona horaria", Theme.FooterFont, addText, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // ---------------------------------------------------------------- input

    protected override void OnMouseMove(MouseEventArgs e)
    {
        UpdateHot(e.Location);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hot != Hot.None || _hotChip >= 0)
        {
            _hot = Hot.None;
            _hotChip = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        base.OnMouseLeave(e);
    }

    private void UpdateHot(Point p)
    {
        var hot = Hot.None;
        int chip = -1;

        if (_originRect.Contains(p)) hot = Hot.Origin;
        else if (_timeRect.Contains(p)) hot = Hot.Time;
        else if (_nowRect.Contains(p)) hot = Hot.Now;
        else if (_themeRect.Contains(p)) hot = Hot.Theme;
        else if (_prevDayRect.Contains(p)) hot = Hot.PrevDay;
        else if (_nextDayRect.Contains(p)) hot = Hot.NextDay;
        else if (p.Y >= FooterTop) hot = Hot.Add;
        else
        {
            for (int i = 0; i < _dayChips.Count; i++)
            {
                if (!_dayChips[i].Rect.Contains(p)) continue;
                hot = Hot.Chip;
                chip = i;
                break;
            }
        }

        if (hot == _hot && chip == _hotChip) return;

        _hot = hot;
        _hotChip = chip;
        Cursor = hot == Hot.None ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseUp(e);
            return;
        }

        if (_editing)
        {
            if (!_timeRect.Contains(e.Location))
            {
                CommitTime();
                EndEdit();
            }

            return;
        }

        if (_originRect.Contains(e.Location)) { ShowOriginMenu(); return; }
        if (_timeRect.Contains(e.Location)) { BeginEdit(); return; }
        if (_nowRect.Contains(e.Location)) { BackToLive(); return; }
        if (_themeRect.Contains(e.Location)) { ShowThemeMenu(); return; }
        if (_prevDayRect.Contains(e.Location)) { ShiftDays(-7); return; }
        if (_nextDayRect.Contains(e.Location)) { ShiftDays(7); return; }
        if (e.Y >= FooterTop && e.Y < FooterTop + FooterH) { ShowAddMenu(e.Location); return; }

        for (int i = 0; i < _dayChips.Count; i++)
        {
            if (!_dayChips[i].Rect.Contains(e.Location)) continue;
            SelectDate(_dayChips[i].Date);
            return;
        }

        base.OnMouseUp(e);
    }

    private void ShowOriginMenu()
    {
        var menu = new ContextMenuStrip();
        MenuTheme.Apply(menu, checkMargin: true);

        foreach (var row in _rows)
        {
            var isOrigin = row.City.TzId == _originTz;
            var item = new ToolStripMenuItem(ZoneCatalog.DisplayName(row.City))
            {
                Checked = isOrigin,
            };
            var captured = row.City;
            item.Click += (_, _) => OnCityChosen(captured);
            menu.Items.Add(item);
        }

        menu.Show(this, new Point(_originRect.Left, _originRect.Bottom + Theme.S(2)));
    }

    private void ShowThemeMenu()
        => ThemePicker.Show(this, new Point(_themeRect.Left, _themeRect.Bottom + Theme.S(2)), _settings);

    private void ShowAddMenu(Point at)
    {
        var menu = new ContextMenuStrip();
        MenuTheme.Apply(menu);

        var pinned = _rows.Select(r => r.City.TzId).ToHashSet();

        foreach (var city in ZoneCatalog.All)
        {
            if (pinned.Contains(city.TzId)) continue;

            var item = new ToolStripMenuItem(ZoneCatalog.DisplayName(city));
            var captured = city;
            item.Click += (_, _) => AddCity(captured);
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
            menu.Items.Add(new ToolStripMenuItem("(todas agregadas)") { Enabled = false });

        menu.Show(this, at);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            CloseRequested?.Invoke();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tick.Stop();
            _tick.Dispose();
            _headerIcon?.Dispose();
            _headerIcon = null;
        }

        base.Dispose(disposing);
    }
}
