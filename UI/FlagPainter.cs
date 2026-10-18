using System.Drawing.Drawing2D;

namespace MonkiClock.UI;

/// <summary>
/// Draws circular flag badges in code. Circular clipping means simple band approximations read
/// correctly at 28px, and there are no binary assets to ship. Codes without a painter fall back
/// to a neutral chip showing the country code.
/// </summary>
internal static class FlagPainter
{
    public static void Draw(Graphics g, Rectangle bounds, string code)
    {
        var old = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Circular flag body
        using (var clip = new GraphicsPath())
        {
            clip.AddEllipse(bounds);
            g.SetClip(clip, CombineMode.Intersect);

            using var bg = new SolidBrush(Color.White);
            g.FillEllipse(bg, bounds);

            switch (code)
            {
                case "CL": Chile(g, bounds); break;
                case "US": UnitedStates(g, bounds); break;
                case "ES": Spain(g, bounds); break;
                case "GB": UnitedKingdom(g, bounds); break;
                case "JP": Japan(g, bounds); break;
                default: Generic(g, bounds, code); break;
            }
        }

        g.Restore(old);

        // Thin ring, like the reference
        using var ring = new Pen(Theme.FlagRing, Math.Max(1f, bounds.Width / 28f));
        g.DrawEllipse(ring, bounds);
    }

    private static void Bands(Graphics g, Rectangle b, float[] weights, Color[] colors)
    {
        float y = b.Top;
        for (int i = 0; i < weights.Length; i++)
        {
            float h = b.Height * weights[i];
            using var brush = new SolidBrush(colors[i]);
            g.FillRectangle(brush, b.Left, y, b.Width, h + 1);
            y += h;
        }
    }

    private static void Vbands(Graphics g, Rectangle b, float[] weights, Color[] colors)
    {
        float x = b.Left;
        for (int i = 0; i < weights.Length; i++)
        {
            float w = b.Width * weights[i];
            using var brush = new SolidBrush(colors[i]);
            g.FillRectangle(brush, x, b.Top, w + 1, b.Height);
            x += w;
        }
    }

    private static void Chile(Graphics g, Rectangle b)
    {
        Bands(g, b, new[] { 0.5f, 0.5f }, new[] { Color.White, Color.FromArgb(255, 213, 43, 30) });
        using (var blue = new SolidBrush(Color.FromArgb(255, 0, 57, 166)))
            g.FillRectangle(blue, b.Left, b.Top, b.Width * 0.5f, b.Height * 0.5f);
        Star(g, new PointF(b.Left + (b.Width * 0.25f), b.Top + (b.Height * 0.25f)), b.Width * 0.12f, Color.White);
    }

    private static void UnitedStates(Graphics g, Rectangle b)
    {
        float sh = b.Height / 13f;
        for (int i = 0; i < 13; i++)
        {
            using var brush = new SolidBrush(i % 2 == 0 ? Color.FromArgb(255, 191, 10, 48) : Color.White);
            g.FillRectangle(brush, b.Left, b.Top + (i * sh), b.Width, sh + 1);
        }

        float cw = b.Width * 0.42f, ch = sh * 7f;
        using (var blue = new SolidBrush(Color.FromArgb(255, 10, 49, 97)))
            g.FillRectangle(blue, b.Left, b.Top, cw, ch + 1);

        using var dot = new SolidBrush(Color.White);
        float dotR = Math.Max(0.5f, b.Width * 0.028f);
        for (int row = 0; row < 4; row++)
        for (int col = 0; col < 5; col++)
        {
            float x = b.Left + (cw * (col + 0.7f) / 5.5f);
            float y = b.Top + (ch * (row + 0.7f) / 4.5f);
            g.FillEllipse(dot, x, y, dotR * 2, dotR * 2);
        }
    }

    private static void Spain(Graphics g, Rectangle b)
    {
        Bands(g, b, new[] { 0.25f, 0.5f, 0.25f },
            new[] { Color.FromArgb(255, 198, 11, 30), Color.FromArgb(255, 255, 196, 0), Color.FromArgb(255, 198, 11, 30) });
    }

    private static void UnitedKingdom(Graphics g, Rectangle b)
    {
        using (var blue = new SolidBrush(Color.FromArgb(255, 1, 33, 105)))
            g.FillRectangle(blue, b);

        float unit = b.Width / 28f;

        using (var whiteD = new Pen(Color.White, unit * 6f))
        {
            g.DrawLine(whiteD, b.Left, b.Top, b.Right, b.Bottom);
            g.DrawLine(whiteD, b.Right, b.Top, b.Left, b.Bottom);
        }

        using (var redD = new Pen(Color.FromArgb(255, 200, 16, 46), unit * 3f))
        {
            g.DrawLine(redD, b.Left, b.Top, b.Right, b.Bottom);
            g.DrawLine(redD, b.Right, b.Top, b.Left, b.Bottom);
        }

        using (var whiteC = new Pen(Color.White, unit * 9f))
        {
            g.DrawLine(whiteC, b.Left + (b.Width / 2f), b.Top, b.Left + (b.Width / 2f), b.Bottom);
            g.DrawLine(whiteC, b.Left, b.Top + (b.Height / 2f), b.Right, b.Top + (b.Height / 2f));
        }

        using (var redC = new Pen(Color.FromArgb(255, 200, 16, 46), unit * 5f))
        {
            g.DrawLine(redC, b.Left + (b.Width / 2f), b.Top, b.Left + (b.Width / 2f), b.Bottom);
            g.DrawLine(redC, b.Left, b.Top + (b.Height / 2f), b.Right, b.Top + (b.Height / 2f));
        }
    }

    private static void Japan(Graphics g, Rectangle b)
    {
        using var bg = new SolidBrush(Color.White);
        g.FillRectangle(bg, b);
        using var red = new SolidBrush(Color.FromArgb(255, 188, 0, 45));
        float r = b.Width * 0.30f;
        g.FillEllipse(red, b.Left + (b.Width / 2f) - r, b.Top + (b.Height / 2f) - r, r * 2, r * 2);
    }

    private static void Generic(Graphics g, Rectangle b, string code)
    {
        using (var bg = new SolidBrush(Color.FromArgb(255, 120, 130, 145)))
            g.FillRectangle(bg, b);

        if (string.IsNullOrEmpty(code) || code == "XX")
        {
            TextRenderer.DrawText(g, "UTC", Theme.RowMetaFont,
                b, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        using var small = new Font(Theme.RowMetaFont.FontFamily, 7.5f, FontStyle.Bold, GraphicsUnit.Point);
        TextRenderer.DrawText(g, code, small, b, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static void Star(Graphics g, PointF center, float radius, Color color)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double angle = (Math.PI / 5 * i) - (Math.PI / 2);
            float r = i % 2 == 0 ? radius : radius * 0.42f;
            pts[i] = new PointF(center.X + (float)(Math.Cos(angle) * r), center.Y + (float)(Math.Sin(angle) * r));
        }

        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, pts);
    }
}
