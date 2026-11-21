namespace MonkiClock.UI;

/// <summary>
/// WinForms tool-strip menus are always light. This restyles them to match the app theme so a
/// right-click on the tray icon does not flash a white rectangle in dark mode.
/// </summary>
internal static class MenuTheme
{
    /// <param name="checkMargin">
    /// Reserve the left margin for check marks. The image margin (which draws them by default) is
    /// always off here, so menus that show a current state must ask for this explicitly.
    /// </param>
    public static void Apply(ContextMenuStrip menu, bool checkMargin = false)
    {
        bool dark = Theme.IsDark;
        var table = new MenuColorTable(dark);

        menu.Renderer = new MenuRenderer(table, Theme.TextPrimary, Theme.TextTertiary);
        menu.BackColor = dark ? Color.FromArgb(255, 43, 43, 43) : Color.FromArgb(255, 252, 252, 252);
        menu.ForeColor = Theme.TextPrimary;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = checkMargin;
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Color _text;
        private readonly Color _disabled;

        public MenuRenderer(MenuColorTable table, Color text, Color disabled) : base(table)
        {
            RoundedEdges = false;
            _text = text;
            _disabled = disabled;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item is { Enabled: false } ? _disabled : _text;
            base.OnRenderItemText(e);
        }
    }

    private sealed class MenuColorTable : ProfessionalColorTable
    {
        private readonly Color _bg;
        private readonly Color _border;
        private readonly Color _selected;
        private readonly Color _separator;

        public MenuColorTable(bool dark)
        {
            _bg = dark ? Color.FromArgb(255, 43, 43, 43) : Color.FromArgb(255, 252, 252, 252);
            _border = dark ? Color.FromArgb(255, 62, 62, 62) : Color.FromArgb(255, 212, 212, 212);
            _selected = dark ? Color.FromArgb(255, 58, 58, 58) : Color.FromArgb(255, 233, 240, 248);
            _separator = dark ? Color.FromArgb(255, 64, 64, 64) : Color.FromArgb(255, 224, 224, 224);
        }

        public override Color ToolStripDropDownBackground => _bg;
        public override Color ImageMarginGradientBegin => _bg;
        public override Color ImageMarginGradientMiddle => _bg;
        public override Color ImageMarginGradientEnd => _bg;
        public override Color CheckBackground => _bg;
        public override Color CheckPressedBackground => _selected;
        public override Color CheckSelectedBackground => _selected;
        public override Color MenuBorder => _border;
        public override Color MenuItemBorder => _selected;
        public override Color MenuItemSelected => _selected;
        public override Color MenuItemSelectedGradientBegin => _selected;
        public override Color MenuItemSelectedGradientEnd => _selected;
        public override Color SeparatorDark => _separator;
        public override Color SeparatorLight => _separator;
    }
}
