using MonkiClock.Core;
using MonkiClock.Interop;

namespace MonkiClock.UI;

/// <summary>
/// The tray flyout. Frameless, out of Alt+Tab, and disposed (not hidden) when it closes so it
/// costs nothing while the app sits idle in the background.
/// </summary>
internal sealed class FlyoutForm : Form, IMessageFilter
{
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const string Title = "Convertidor de Hora";

    private readonly AppSettings _settings;
    private readonly List<CityZone> _cities;
    private readonly List<CityRow> _rows = new();
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };

    private Panel _listPanel = null!;
    private ScrollIndicator _scrollBar = null!;
    private TextBox _timeBox = null!;

    private string _originTz;
    private bool _live;
    private TimeSpan _fixedTime;
    private bool _updatingText;
    private bool _built;
    private bool _editing;
    private string _timeText = "";
    private int _scrollOffset;
    private Bitmap? _headerIcon;

    private Rectangle _nowChipRect;
    private Rectangle _comboRect;
    private Rectangle _timeFieldRect;

    public FlyoutForm(AppSettings settings, List<CityZone> cities)
    {
        _settings = settings;
        _cities = cities;
        _originTz = settings.Origin;
        _live = settings.LiveByDefault;
        _fixedTime = DateTime.Now.TimeOfDay;

        // Absolutely no window chrome: no caption, no system menu, no min/max, no resize frame.
        FormBorderStyle = FormBorderStyle.None;
        ControlBox = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        Text = string.Empty;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        _tick.Tick += (_, _) => RefreshData();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;

            // Belt and braces alongside FormBorderStyle.None: strip every non-client style so the
            // OS cannot draw caption buttons even if a style slips through.
            cp.Style &= ~(WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_THICKFRAME);
            cp.Style |= WS_POPUP;
            cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;   // never in Alt+Tab
            cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;   // subtle popup shadow
            return cp;
        }
    }

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_THICKFRAME = 0x00040000;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Re-read DPI and the system theme per open: the flyout may appear on a different
        // monitor, or the user may have switched between light and dark since last time.
        Theme.Scale = DeviceDpi / 96f;
        Theme.ApplySystemTheme();

        if (!_built)
        {
            _built = true;
            BuildUi();
        }

        ApplyRegion();
    }

    // ---------------------------------------------------------------- build

    private void BuildUi()
    {
        _originTz = _cities.Any(c => c.TzId == _originTz) ? _originTz : _cities.First().TzId;

        Diag.Trace($"BuildUi: live={_live} origin={_originTz} cities={_cities.Count} dark={Theme.IsDark}");

        BackColor = Theme.Surface;

        // Scroll viewport: rows live inside it so overflow is clipped by the OS, not by us.
        _listPanel = new BufferedPanel
        {
            BackColor = Theme.Surface,
            TabStop = false,
        };
        Controls.Add(_listPanel);

        _scrollBar = new ScrollIndicator();
        _listPanel.Controls.Add(_scrollBar);

        // Time entry is painted while idle and swaps in a real TextBox on click. The TextBox gives
        // us caret, selection and IME for free, but it has no way to tone down the selection
        // highlight (removed from TextBoxBase in .NET Core), and a full blue block on open looks
        // broken — so it only exists while the field is actually being edited.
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

        foreach (var city in _cities)
        {
            AddRowControl(city);
        }

        LayoutUi();
        RefreshData();

        if (_live) _tick.Start();
    }

    private void AddRowControl(CityZone city)
    {
        var row = new CityRow(city);
        row.Chosen += OnCityChosen;
        row.MouseUp += OnRowMouseUp;
        _rows.Add(row);
        _listPanel.Controls.Add(row);
    }

    private void OnRowMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || sender is not CityRow row) return;

        var menu = new ContextMenuStrip { ShowImageMargin = false };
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
        row.Chosen -= OnCityChosen;
        row.Dispose();

        _settings.Pinned.Remove(city.TzId);
        if (_originTz == city.TzId)
        {
            _originTz = _rows[0].City.TzId;
            _settings.Origin = _originTz;
        }

        SettingsStore.Save(_settings);

        LayoutUi();
        ApplyRegion();
        RefreshData();
    }

    // ---------------------------------------------------------------- layout

    private int HeaderH => Theme.S(Theme.HeaderHeight);
    private int OriginBlockH => Theme.S(Theme.OriginHeight);
    private int FooterH => Theme.S(Theme.FooterHeight);
    private int TailH => Theme.S(Theme.TailHeight);
    private int RowH => Theme.S(Theme.RowHeight);
    private int ListTop => HeaderH + OriginBlockH;
    private int ViewportRows => Math.Min(_rows.Count, Theme.MaxVisibleRows);
    private int ViewportH => ViewportRows * RowH;
    private int FooterTop => ListTop + ViewportH;
    private int ContentH => _rows.Count * RowH;
    private int MaxScroll => Math.Max(0, ContentH - ViewportH);

    private void LayoutUi()
    {
        int w = Theme.S(Theme.FlyoutWidth);
        ClientSize = new Size(w, FooterTop + FooterH + TailH);

        int pad = Theme.S(14);
        int fieldH = Theme.S(36);
        int fieldTop = HeaderH + Theme.S(6);

        int innerW = w - (pad * 2);
        int gap = Theme.S(8);
        int comboW = (int)((innerW - gap) * 0.55f);

        _comboRect = new Rectangle(pad, fieldTop, comboW, fieldH);
        _timeFieldRect = new Rectangle(pad + comboW + gap, fieldTop, innerW - comboW - gap, fieldH);

        // Text box inside the painted field, with 12px inset on the right for the digits.
        _timeBox.Bounds = new Rectangle(
            _timeFieldRect.X + Theme.S(12),
            _timeFieldRect.Y + ((fieldH - _timeBox.PreferredHeight) / 2),
            _timeFieldRect.Width - Theme.S(24),
            _timeBox.PreferredHeight);

        _nowChipRect = new Rectangle(pad + Theme.S(2), fieldTop + fieldH + Theme.S(4), Theme.S(56), Theme.S(19));

        _listPanel.Bounds = new Rectangle(0, ListTop, w, ViewportH);

        int barW = Theme.S(8);
        _scrollBar.Bounds = new Rectangle(w - barW - Theme.S(2), 0, barW, ViewportH);

        ApplyScroll();
    }

    private void ApplyScroll()
    {
        int total = ContentH;
        int view = ViewportH;
        _scrollOffset = Math.Clamp(_scrollOffset, 0, Math.Max(0, total - view));

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Bounds = new Rectangle(0, (i * RowH) - _scrollOffset, _listPanel.Width, RowH);
        }

        if (total <= view)
        {
            _scrollBar.Visible = false;
        }
        else
        {
            _scrollBar.Visible = true;
            _scrollBar.BringToFront();   // rows are added later, so keep the thumb on top
            float ratio = (float)view / total;
            float start = (float)_scrollOffset / Math.Max(1, total - view);
            _scrollBar.Set(start, ratio);
        }

        _listPanel.Invalidate();
    }

    private void ScrollBy(int pixels)
    {
        if (MaxScroll <= 0) return;
        _scrollOffset = Math.Clamp(_scrollOffset + pixels, 0, MaxScroll);
        ApplyScroll();
    }

    private void ApplyRegion()
    {
        using var path = Theme.FlyoutPath(ClientSize, Theme.SF(Theme.CornerRadius), Theme.S(Theme.TailWidth), TailH);
        Region?.Dispose();
        Region = new Region(path);
    }

    // ---------------------------------------------------------------- theme

    /// <summary>
    /// A TextBox cannot be transparent, so its colours are pushed by hand. The field only shows the
    /// real TextBox while editing; the rest of the time the time is painted like every other label.
    /// </summary>
    private void ApplyInputTheme()
    {
        _timeBox.BackColor = Theme.InputSurface;
        _timeBox.ForeColor = Theme.TextPrimary;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_SETTINGCHANGE)
        {
            // System theme switched while we are open: restyle in place.
            Theme.ApplySystemTheme();
            BackColor = Theme.Surface;
            _listPanel.BackColor = Theme.Surface;
            ApplyInputTheme();
            _headerIcon?.Dispose();
            _headerIcon = null;
            RefreshData();
            Invalidate(true);
        }

        base.WndProc(ref m);
    }

    // ---------------------------------------------------------------- data

    private DateTimeOffset Instant()
        => _live ? DateTimeOffset.Now : TimeConverter.WallClockInZone(DateTimeOffset.Now, _originTz, _fixedTime);

    private void RefreshData()
    {
        if (!_built) return;

        var instant = Instant();

        foreach (var row in _rows)
        {
            var local = TimeConverter.InZone(instant, row.City.TzId);
            row.TimeText = TimeConverter.FormatTime(local);
            row.DateText = TimeConverter.FormatDate(local);
            row.SetOrigin(row.City.TzId == _originTz);
            row.Invalidate();
        }

        if (!_editing)
            _timeText = TimeConverter.FormatTime(TimeConverter.InZone(instant, _originTz));

        Invalidate(new Rectangle(0, 0, Width, ListTop));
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

    private void BeginEdit()
    {
        _editing = true;
        _updatingText = true;
        _timeBox.Text = _timeText;
        _updatingText = false;
        _timeBox.Visible = true;
        _timeBox.Focus();
        _timeBox.SelectAll();
        Invalidate(_timeFieldRect);

        // Deferred: the click that got us here is still being processed, and it would collapse the
        // selection we just made. Selecting on the next message loop turn keeps "type to replace".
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
        Invalidate(_timeFieldRect);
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
            case Keys.Up:
            case Keys.Down:
                NudgeOrigin(e.KeyCode == Keys.Up ? -1 : 1);
                e.SuppressKeyPress = true;
                break;
        }
    }

    private void CommitTime()
    {
        // Only meaningful while the field is being edited; otherwise the painted text is already
        // derived from the live clock or the fixed time.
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

    private void NudgeOrigin(int step)
    {
        int idx = _rows.FindIndex(r => r.City.TzId == _originTz);
        if (idx < 0) return;
        idx = ((idx + step) % _rows.Count + _rows.Count) % _rows.Count;
        OnCityChosen(_rows[idx].City);
    }

    private void OnCityChosen(CityZone city)
    {
        _originTz = city.TzId;
        _settings.Origin = city.TzId;
        SettingsStore.Save(_settings);
        RefreshData();
    }

    private void BackToLive()
    {
        _live = true;
        _tick.Start();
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
            g.FillRectangle(headerBg, 0, 0, Width, HeaderH);

        PaintHeader(g);
        PaintOrigin(g);
        PaintFooter(g);

        using var divider = new Pen(Theme.Divider, 1f);
        g.DrawLine(divider, 0, HeaderH, Width, HeaderH);
        g.DrawLine(divider, 0, FooterTop, Width, FooterTop);
    }

    private void PaintHeader(Graphics g)
    {
        int iconS = Theme.S(20);
        int ix = Theme.S(14);

        _headerIcon ??= AppIcons.ClockColor(64);

        var destIcon = new Rectangle(ix, (HeaderH - iconS) / 2, iconS, iconS);
        g.DrawImage(_headerIcon, destIcon);

        var titleRect = new Rectangle(ix + iconS + Theme.S(9), 0, Width - (ix + iconS + Theme.S(9)) - Theme.S(14), HeaderH);
        TextRenderer.DrawText(g, Title, Theme.TitleFont, titleRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    private void PaintOrigin(Graphics g)
    {
        // Origin field
        using (var path = Theme.RoundedRect(_comboRect, Theme.SF(7)))
        {
            using var fill = new SolidBrush(Theme.InputSurface);
            g.FillPath(fill, path);
            using var stroke = new Pen(Theme.InputBorder, 1f);
            g.DrawPath(stroke, path);
        }

        // Time field
        using (var path = Theme.RoundedRect(_timeFieldRect, Theme.SF(7)))
        {
            using var fill = new SolidBrush(Theme.InputSurface);
            g.FillPath(fill, path);
            using var stroke = new Pen(_editing ? Theme.Accent : Theme.InputBorder, 1f);
            g.DrawPath(stroke, path);
        }

        // While idle the time is painted; the TextBox that takes over during editing draws itself.
        if (!_editing)
        {
            TextRenderer.DrawText(g, _timeText, Theme.BigTimeFont, _timeBox.Bounds, Theme.TextPrimary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // Globe glyph
        int gi = Theme.S(15);
        int gx = _comboRect.Left + Theme.S(11);
        var globe = new Rectangle(gx, _comboRect.Top + ((_comboRect.Height - gi) / 2), gi, gi);
        using (var pen = new Pen(Theme.TextSecondary, Theme.SF(1.2f)))
        {
            g.DrawEllipse(pen, globe);
            g.DrawLine(pen, globe.Left, globe.Top + (globe.Height / 2f), globe.Right, globe.Top + (globe.Height / 2f));
            g.DrawEllipse(pen, globe.Left + (globe.Width / 4f), globe.Top, globe.Width / 2f, globe.Height);
        }

        var originCity = ZoneCatalog.Get(_originTz);
        var labelRect = new Rectangle(gx + gi + Theme.S(9), _comboRect.Top, _comboRect.Right - (gx + gi + Theme.S(20)), _comboRect.Height);
        TextRenderer.DrawText(g, ZoneCatalog.DisplayName(originCity), Theme.TitleFont, labelRect, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // "Ahora" chip: only when a fixed time is being converted, as the way back to live.
        if (!_live)
        {
            using var chipPath = Theme.RoundedRect(_nowChipRect, Theme.SF(9));
            using var chipFill = new SolidBrush(Theme.AccentSoft);
            g.FillPath(chipFill, chipPath);
            TextRenderer.DrawText(g, "Ahora", Theme.ChipFont, _nowChipRect, Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private void PaintFooter(Graphics g)
    {
        using var pen = new Pen(Theme.TextPrimary, Theme.SF(1.5f))
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
        };

        int plusX = Theme.S(14) + Theme.S(9);
        int plusY = FooterTop + (FooterH / 2);
        g.DrawLine(pen, plusX - Theme.S(7), plusY, plusX + Theme.S(7), plusY);
        g.DrawLine(pen, plusX, plusY - Theme.S(7), plusX, plusY + Theme.S(7));

        var addText = new Rectangle(plusX + Theme.S(16), FooterTop, Width - plusX - Theme.S(30), FooterH);
        TextRenderer.DrawText(g, "Agregar ciudad o zona horaria", Theme.FooterFont, addText, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // ---------------------------------------------------------------- input

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_editing)
            {
                // Clicking anywhere outside the field commits and drops back to the painted label.
                if (!_timeFieldRect.Contains(e.Location)) { CommitTime(); EndEdit(); }
                return;
            }

            if (_timeFieldRect.Contains(e.Location)) { BeginEdit(); return; }
            if (!_live && _nowChipRect.Contains(e.Location)) { BackToLive(); return; }
            if (e.Y >= FooterTop && e.Y < FooterTop + FooterH) { ShowAddMenu(e.Location); return; }
        }

        base.OnMouseUp(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible) return false;

        var cursor = PointToClient(Cursor.Position);
        if (!_listPanel.Bounds.Contains(cursor)) return false;

        int delta = (short)((long)m.WParam >> 16);
        if (delta == 0) return false;

        ScrollBy(-Math.Sign(delta) * RowH);
        return true;
    }

    private void ShowAddMenu(Point at)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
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

    private void AddCity(CityZone city)
    {
        if (_rows.Any(r => r.City.TzId == city.TzId)) return;

        _settings.Pinned.Add(city.TzId);
        SettingsStore.Save(_settings);

        AddRowControl(city);
        LayoutUi();
        ApplyRegion();
        RefreshData();

        // Bring the new row into view.
        _scrollOffset = MaxScroll;
        ApplyScroll();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        CommitTime();
        base.OnDeactivate(e);
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Application.AddMessageFilter(this);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _live) _tick.Start();
        else _tick.Stop();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Application.RemoveMessageFilter(this);
        _tick.Stop();
        _tick.Dispose();
        _headerIcon?.Dispose();
        _headerIcon = null;
        base.OnFormClosed(e);
    }
}
