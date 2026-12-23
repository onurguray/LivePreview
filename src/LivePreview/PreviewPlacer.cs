using System.Drawing;

namespace LivePreview;

internal static class PreviewPlacer
{
    /// <summary>Videoyu en-boy oranını koruyarak kareye sığdırır; küçük videoyu büyütmez.</summary>
    public static Size Fit(int width, int height, int max)
    {
        double scale = Math.Min(1.0, (double)max / Math.Max(width, height));
        return new Size(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// İmlecin üstüne ortalar; yer yoksa altına, o da olmazsa yanına koyar.
    /// Sonuç imleci hiçbir zaman örtmez: örterse altındaki dosya algılanamaz ve pencere yanıp söner.
    /// </summary>
    public static Rectangle Place(Point cursor, Size size, Rectangle area, int gap)
    {
        int x = Math.Clamp(cursor.X - size.Width / 2, area.Left, Math.Max(area.Left, area.Right - size.Width));
        int above = cursor.Y - gap - size.Height;
        if (above >= area.Top) return new Rectangle(new Point(x, above), size);

        int below = cursor.Y + gap * 2; // imleç oku aşağı doğru uzanır
        if (below + size.Height <= area.Bottom) return new Rectangle(new Point(x, below), size);

        int y = Math.Clamp(cursor.Y - size.Height / 2, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        int right = cursor.X + gap * 2;
        int sideX = right + size.Width <= area.Right ? right : cursor.X - gap - size.Width;
        return new Rectangle(new Point(sideX, y), size);
    }
}
