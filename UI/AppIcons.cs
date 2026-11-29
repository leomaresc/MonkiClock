using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Microsoft.Win32;
using MonkiClock.Interop;

namespace MonkiClock.UI;

/// <summary>An <see cref="Icon"/> created from a bitmap whose native HICON we own and must free ourselves.</summary>
internal sealed class OwnedIcon : IDisposable
{
    private readonly IntPtr _handle;

    public Icon Icon { get; }

    public OwnedIcon(Bitmap bitmap)
    {
        _handle = bitmap.GetHicon();
        Icon = Icon.FromHandle(_handle); // FromHandle does not take ownership, hence the explicit DestroyIcon below
    }

    public void Dispose() => NativeMethods.DestroyIcon(_handle);
}

/// <summary>
/// Draws the app/tray glyph in code — no binary assets to ship, and it always matches the taskbar theme.
/// </summary>
internal static class AppIcons
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>Where <c>&lt;ApplicationIcon&gt;</c> is also embedded (see the csproj).</summary>
    private const string IconResource = "MonkiClock.ico";

    private static Icon? _appIcon;
    private static MemoryStream? _iconData;

    /// <summary>
    /// The monkey, for the window chrome. Loaded once from the embedded .ico and kept alive for
    /// the process — WinForms keeps a reference to the icon and may outlive any single form, so
    /// this one is never disposed. Falls back to the clock we draw if the resource is missing.
    /// </summary>
    public static Icon AppIcon()
    {
        if (_appIcon is not null) return _appIcon;

        try
        {
            var stream = typeof(AppIcons).Assembly.GetManifestResourceStream(IconResource);
            if (stream is not null)
            {
                using (stream)
                {
                    var data = new MemoryStream();
                    stream.CopyTo(data);
                    data.Position = 0; // CopyTo leaves the cursor at the end
                    _iconData = data;
                    _appIcon = new Icon(_iconData); // picks the largest entry; Windows scales it
                }
            }
        }
        catch
        {
            _appIcon = null;
        }

        if (_appIcon is null)
        {
            // Defensive path: one process-lifetime handle beats a form with no icon at all.
            var bmp = ClockColor(64);
            _appIcon = Icon.FromHandle(bmp.GetHicon());
            bmp.Dispose();
        }

        return _appIcon;
    }

    /// <summary>True when the taskbar is drawn on a light background, so the glyph must be dark.</summary>
    private static bool TaskbarIsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch
        {
            return false; // Windows 11 default look is a dark taskbar -> light glyph
        }
    }

    /// <summary>Monochrome clock glyph, tuned to stay legible on either taskbar theme.</summary>
    public static Bitmap ClockGlyph(int size, bool dark)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        Color ink = dark
            ? Color.FromArgb(255, 32, 32, 32)
            : Color.FromArgb(255, 250, 250, 250);

        float pad = size * 0.10f;
        var rect = new RectangleF(pad, pad, size - (pad * 2), size - (pad * 2));

        float stroke = Math.Max(1.4f, size * 0.085f);
        using var pen = new Pen(ink, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(pen, rect);

        // Hands, at 21:47 — the reference screenshot's time.
        var c = new PointF(size / 2f, size / 2f);
        float r = rect.Width / 2f;
        g.DrawLine(pen, c, new PointF(c.X, c.Y - (r * 0.52f)));                          // minute hand: 47min -> ~282deg
        var hour = new PointF(c.X + (float)(Math.Sin(0.66) * r * 0.34), c.Y - (float)(Math.Cos(0.66) * r * 0.34));
        g.DrawLine(pen, c, hour);

        return bmp;
    }

    /// <summary>Full-colour icon for window chrome / context menu (draws the accent-coloured clock).</summary>
    public static Bitmap ClockColor(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float pad = size * 0.08f;
        var rect = new RectangleF(pad, pad, size - (pad * 2), size - (pad * 2));
        float stroke = Math.Max(1.5f, size * 0.09f);

        using (var pen = new Pen(Theme.Accent, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawEllipse(pen, rect);
            var c = new PointF(size / 2f, size / 2f);
            float r = rect.Width / 2f;
            g.DrawLine(pen, c, new PointF(c.X, c.Y - (r * 0.5f)));
            g.DrawLine(pen, c, new PointF(c.X + (float)(Math.Sin(0.66) * r * 0.34), c.Y - (float)(Math.Cos(0.66) * r * 0.34)));
        }

        return bmp;
    }

    public static OwnedIcon CreateTrayIcon(int size = 32) => new(ClockGlyph(size, TaskbarIsLight()));

    private static bool? _hasVariableFonts;

    private static bool HasVariableFonts()
    {
        if (_hasVariableFonts is null)
        {
            _hasVariableFonts = false;
            try
            {
                // Enumerating installed families is not free — resolve once, not once per font.
                using var collection = new InstalledFontCollection();
                foreach (var family in collection.Families)
                {
                    if (family.Name == "Segoe UI Variable Text")
                    {
                        _hasVariableFonts = true;
                        break;
                    }
                }
            }
            catch
            {
                // Fall through to the classic Segoe UI family.
            }
        }

        return _hasVariableFonts.Value;
    }

    public static Font UiFont(string preferred, float size, FontStyle style)
        => new(HasVariableFonts() ? preferred : "Segoe UI", size, style, GraphicsUnit.Point);
}
