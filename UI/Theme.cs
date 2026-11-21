using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace MonkiClock.UI;

/// <summary>Colour set for one appearance. Win11 flyout surfaces, not arbitrary branding.</summary>
internal sealed class Palette
{
    public required Color Surface { get; init; }
    public required Color HeaderSurface { get; init; }
    public required Color SurfaceHover { get; init; }
    public required Color SurfacePressed { get; init; }
    public required Color RowSelected { get; init; }
    public required Color RowSelectedBorder { get; init; }
    public required Color Divider { get; init; }
    public required Color InputSurface { get; init; }
    public required Color InputBorder { get; init; }
    public required Color TextPrimary { get; init; }
    public required Color TextSecondary { get; init; }
    public required Color TextTertiary { get; init; }
    public required Color Accent { get; init; }
    public required Color AccentSoft { get; init; }
    public required Color TextOnAccent { get; init; }
    public required Color FlagRing { get; init; }
    public required Color MutedRing { get; init; }
    public required Color ScrollThumb { get; init; }
    public required Color ScrollThumbHover { get; init; }

    // Timeline cells: three day/night tones, one text colour that works on all of them.
    public required Color TimelineDay { get; init; }
    public required Color TimelineTwilight { get; init; }
    public required Color TimelineNight { get; init; }
    public required Color TimelineText { get; init; }
    public required Color CellSelected { get; init; }
    public required Color CellSelectedText { get; init; }
    public required Color Handle { get; init; }
    public required Color HandleHover { get; init; }
    public required Color Glyph { get; init; }
}

/// <summary>
/// Visual tokens for the flyout. Follows the Windows app theme (light/dark) instead of forcing
/// a white surface, so the panel does not clash with the desktop.
/// </summary>
internal static class Theme
{
    private static readonly Palette LightPalette = new()
    {
        Surface = Color.FromArgb(255, 244, 244, 244),
        HeaderSurface = Color.FromArgb(255, 249, 249, 249),
        SurfaceHover = Color.FromArgb(255, 234, 234, 234),
        SurfacePressed = Color.FromArgb(255, 226, 226, 226),
        RowSelected = Color.FromArgb(255, 232, 240, 250),
        RowSelectedBorder = Color.FromArgb(255, 199, 223, 247),
        Divider = Color.FromArgb(255, 229, 229, 229),
        InputSurface = Color.FromArgb(255, 252, 252, 252),
        InputBorder = Color.FromArgb(255, 216, 216, 216),
        TextPrimary = Color.FromArgb(255, 27, 27, 27),
        TextSecondary = Color.FromArgb(255, 96, 96, 96),
        TextTertiary = Color.FromArgb(255, 138, 138, 138),
        Accent = Color.FromArgb(255, 15, 108, 189),
        AccentSoft = Color.FromArgb(255, 223, 236, 250),
        TextOnAccent = Color.White,
        FlagRing = Color.FromArgb(38, 0, 0, 0),
        MutedRing = Color.FromArgb(255, 150, 150, 150),
        ScrollThumb = Color.FromArgb(110, 0, 0, 0),
        ScrollThumbHover = Color.FromArgb(160, 0, 0, 0),

        TimelineDay = Color.FromArgb(255, 242, 246, 251),
        TimelineTwilight = Color.FromArgb(255, 221, 232, 246),
        TimelineNight = Color.FromArgb(255, 188, 210, 234),
        TimelineText = Color.FromArgb(255, 30, 58, 92),
        CellSelected = Color.FromArgb(255, 15, 108, 189),
        CellSelectedText = Color.White,
        Handle = Color.FromArgb(255, 176, 176, 176),
        HandleHover = Color.FromArgb(255, 95, 95, 95),
        Glyph = Color.FromArgb(255, 110, 110, 110),
    };

    private static readonly Palette DarkPalette = new()
    {
        Surface = Color.FromArgb(255, 32, 32, 32),
        HeaderSurface = Color.FromArgb(255, 39, 39, 39),
        SurfaceHover = Color.FromArgb(255, 46, 46, 46),
        SurfacePressed = Color.FromArgb(255, 54, 54, 54),
        RowSelected = Color.FromArgb(255, 38, 56, 74),
        RowSelectedBorder = Color.FromArgb(255, 58, 86, 112),
        Divider = Color.FromArgb(255, 58, 58, 58),
        InputSurface = Color.FromArgb(255, 43, 43, 43),
        InputBorder = Color.FromArgb(255, 69, 69, 69),
        TextPrimary = Color.FromArgb(255, 255, 255, 255),
        TextSecondary = Color.FromArgb(255, 197, 197, 197),
        TextTertiary = Color.FromArgb(255, 155, 155, 155),
        Accent = Color.FromArgb(255, 96, 205, 255),
        AccentSoft = Color.FromArgb(255, 29, 59, 78),
        TextOnAccent = Color.FromArgb(255, 0, 32, 46),
        FlagRing = Color.FromArgb(46, 255, 255, 255),
        MutedRing = Color.FromArgb(255, 138, 138, 138),
        ScrollThumb = Color.FromArgb(120, 255, 255, 255),
        ScrollThumbHover = Color.FromArgb(170, 255, 255, 255),

        TimelineDay = Color.FromArgb(255, 43, 53, 66),
        TimelineTwilight = Color.FromArgb(255, 35, 46, 59),
        TimelineNight = Color.FromArgb(255, 24, 34, 45),
        TimelineText = Color.FromArgb(255, 199, 216, 233),
        CellSelected = Color.FromArgb(255, 96, 205, 255),
        CellSelectedText = Color.FromArgb(255, 0, 32, 46),
        Handle = Color.FromArgb(255, 110, 110, 110),
        HandleHover = Color.FromArgb(255, 214, 214, 214),
        Glyph = Color.FromArgb(255, 201, 201, 201),
    };

    public static Palette P { get; private set; } = LightPalette;

    public static bool IsDark { get; private set; }

    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        P = dark ? DarkPalette : LightPalette;
    }

    /// <summary>Reads the Windows "app mode" and applies it.</summary>
    public static bool ApplySystemTheme()
    {
        // Dev override so both palettes can be checked on one machine: MONKICLOCK_THEME=light|dark.
        bool dark;
        string? forced = Environment.GetEnvironmentVariable("MONKICLOCK_THEME");
        if (string.Equals(forced, "dark", StringComparison.OrdinalIgnoreCase))
        {
            ApplyTheme(true);
            return true;
        }

        if (string.Equals(forced, "light", StringComparison.OrdinalIgnoreCase))
        {
            ApplyTheme(false);
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
            // AppsUseLightTheme == 0 means dark. Missing value -> light.
            dark = key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            dark = false;
        }

        ApplyTheme(dark);
        return dark;
    }

    public static Color Surface => P.Surface;
    public static Color HeaderSurface => P.HeaderSurface;
    public static Color SurfaceHover => P.SurfaceHover;
    public static Color SurfacePressed => P.SurfacePressed;
    public static Color RowSelected => P.RowSelected;
    public static Color RowSelectedBorder => P.RowSelectedBorder;
    public static Color Divider => P.Divider;
    public static Color InputSurface => P.InputSurface;
    public static Color InputBorder => P.InputBorder;
    public static Color TextPrimary => P.TextPrimary;
    public static Color TextSecondary => P.TextSecondary;
    public static Color TextTertiary => P.TextTertiary;
    public static Color Accent => P.Accent;
    public static Color AccentSoft => P.AccentSoft;
    public static Color TextOnAccent => P.TextOnAccent;
    public static Color FlagRing => P.FlagRing;
    public static Color MutedRing => P.MutedRing;
    public static Color ScrollThumb => P.ScrollThumb;
    public static Color ScrollThumbHover => P.ScrollThumbHover;
    public static Color TimelineDay => P.TimelineDay;
    public static Color TimelineTwilight => P.TimelineTwilight;
    public static Color TimelineNight => P.TimelineNight;
    public static Color TimelineText => P.TimelineText;
    public static Color CellSelected => P.CellSelected;
    public static Color CellSelectedText => P.CellSelectedText;
    public static Color Handle => P.Handle;
    public static Color HandleHover => P.HandleHover;
    public static Color Glyph => P.Glyph;

    // --- Metrics (logical px) ---
    public const int WideWidth = 1040;
    public const int MinWidth = 820;
    public const int CornerRadius = 10;
    public const int TailWidth = 18;
    public const int TailHeight = 9;
    public const int HeaderHeight = 48;
    public const int DayStripHeight = 36;
    public const int FooterHeight = 46;
    public const int RowHeight = 64;
    public const int MaxVisibleRows = 7;

    /// <summary>DPI factor, set once when the flyout is created.</summary>
    public static float Scale = 1f;

    public static int S(int logicalPx) => (int)MathF.Round(logicalPx * Scale);

    public static float SF(float logicalPx) => logicalPx * Scale;

    // --- Fonts (points, so GDI+ scales them with DPI automatically) ---
    public static readonly Font TitleFont = AppIcons.UiFont("Segoe UI Variable Text", 10.5f, FontStyle.Regular);
    public static readonly Font RowNameFont = AppIcons.UiFont("Segoe UI Variable Text", 11f, FontStyle.Regular);
    public static readonly Font RowMetaFont = AppIcons.UiFont("Segoe UI Variable Text", 9f, FontStyle.Regular);
    public static readonly Font RowTimeFont = AppIcons.UiFont("Segoe UI Variable Display", 14f, FontStyle.Regular);
    public static readonly Font BigTimeFont = AppIcons.UiFont("Segoe UI Variable Display", 17f, FontStyle.Regular);
    public static readonly Font FooterFont = AppIcons.UiFont("Segoe UI Variable Text", 10f, FontStyle.Regular);
    public static readonly Font ChipFont = AppIcons.UiFont("Segoe UI Variable Text", 9f, FontStyle.Regular);

    // Timeline + row metadata.
    public static readonly Font CellFont = AppIcons.UiFont("Segoe UI Variable Text", 8.5f, FontStyle.Regular);
    public static readonly Font CellFontBold = AppIcons.UiFont("Segoe UI Variable Text", 8.5f, FontStyle.Bold);
    public static readonly Font AbbrFont = AppIcons.UiFont("Segoe UI Variable Text", 8f, FontStyle.Regular);
    public static readonly Font OffsetFont = AppIcons.UiFont("Segoe UI Variable Display", 11f, FontStyle.Regular);
    public static readonly Font DayChipFont = AppIcons.UiFont("Segoe UI Variable Text", 9f, FontStyle.Regular);

    /// <summary>Rounded rectangle path in the given bounds.</summary>
    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        if (d <= 0f)
        {
            path.AddRectangle(r);
            return path;
        }

        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Body + downward tail, as one closed path — used to shape the borderless window.</summary>
    public static GraphicsPath FlyoutPath(Size size, float radius, int tailWidth, int tailHeight)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        float w = size.Width;
        float bodyBottom = size.Height - tailHeight;
        float tailLeft = (w - tailWidth) / 2f;
        float tailRight = tailLeft + tailWidth;
        float tipX = w / 2f;

        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(w - d, 0, d, d, 270, 90);

        path.AddLine(w, radius, w, bodyBottom - radius);
        path.AddArc(w - d, bodyBottom - d, d, d, 0, 90);

        path.AddLine(w - radius, bodyBottom, tailRight, bodyBottom);
        path.AddLine(tailRight, bodyBottom, tipX, size.Height);
        path.AddLine(tipX, size.Height, tailLeft, bodyBottom);

        path.AddLine(tailLeft, bodyBottom, radius, bodyBottom);
        path.AddArc(0, bodyBottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
