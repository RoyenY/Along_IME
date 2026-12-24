using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed class FoxAnimation : IDisposable
{
    private const int FrameCount = 13;
    private readonly Bitmap[] frames = new Bitmap[FrameCount];
    private readonly Region[] silhouettes = new Region[FrameCount];

    public FoxAnimation(Bitmap closed, Bitmap open)
    {
        frames[0] = closed;
        frames[FrameCount - 1] = open;
        int width = open.Width, height = open.Height;
        var closedPixels = Pixels(closed);
        var openPixels = Pixels(open);
        for (int frame = 1; frame < FrameCount - 1; frame++)
        {
            double aperture = frame / (double)(FrameCount - 1);
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            for (int y = 0; y < height; y++)
            {
                double v = y / (double)height;
                double jawHeight = Ramp((v - .48) / .13) * Ramp((.94 - v) / .22);
                for (int x = 0; x < width; x++)
                {
                    double u = x / (double)width;
                    double jawWidth = Ramp((u - .12) / .16) * Ramp((.64 - u) / .18);
                    // Move the lower jaw between the two registered poses. The nose and ears stay put.
                    double travel = height * .28 * jawWidth * jawHeight;
                    Color lowered = Sample(openPixels, width, height, x, y + travel * (1 - aperture));
                    Color raised = Sample(closedPixels, width, height, x, y - travel * aperture);
                    bitmap.SetPixel(x, y, Blend(raised, lowered, aperture));
                }
            }
            frames[frame] = bitmap;
        }
        for (int frame = 0; frame < FrameCount; frame++)
            silhouettes[frame] = Trace(frames[frame]);
    }

    private static double Ramp(double value)
    {
        double t = Math.Min(1, Math.Max(0, value));
        return t * t * (3 - 2 * t);
    }

    private static Color[] Pixels(Bitmap bitmap)
    {
        var pixels = new Color[bitmap.Width * bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
            pixels[y * bitmap.Width + x] = bitmap.GetPixel(x, y);
        return pixels;
    }

    private static Color Sample(Color[] pixels, int width, int height, int x, double y)
    {
        double row = Math.Max(0, Math.Min(height - 1, y));
        int upper = (int)row;
        int lower = Math.Min(height - 1, upper + 1);
        return Blend(pixels[upper * width + x], pixels[lower * width + x], row - upper);
    }

    private static Color Blend(Color a, Color b, double t)
    {
        double first = a.A * (1 - t), second = b.A * t;
        double alpha = first + second;
        if (alpha < .5) return Color.Transparent;
        return Color.FromArgb((int)Math.Round(alpha),
            (int)Math.Round((a.R * first + b.R * second) / alpha),
            (int)Math.Round((a.G * first + b.G * second) / alpha),
            (int)Math.Round((a.B * first + b.B * second) / alpha));
    }

    internal static Region Trace(Bitmap image, Color colorKey = default(Color))
    {
        int key = colorKey.ToArgb();
        using (var path = new GraphicsPath())
        {
            for (int y = 0; y < image.Height; y++)
            {
                int x = 0;
                while (x < image.Width)
                {
                    while (x < image.Width && !IsVisible(image.GetPixel(x, y), colorKey.IsEmpty, key)) x++;
                    int left = x;
                    while (x < image.Width && IsVisible(image.GetPixel(x, y), colorKey.IsEmpty, key)) x++;
                    if (x > left) path.AddRectangle(new Rectangle(left, y, x - left, 1));
                }
            }
            return new Region(path);
        }
    }

    private static bool IsVisible(Color pixel, bool hasAlpha, int colorKey)
    {
        return hasAlpha ? pixel.A >= 96 : pixel.ToArgb() != colorKey;
    }

    private static int Index(double aperture) { return (int)Math.Round(aperture * (FrameCount - 1)); }

    public Bitmap ImageAt(double aperture) { return frames[Index(aperture)]; }
    public Region SilhouetteAt(double aperture) { return silhouettes[Index(aperture)]; }

    public void Dispose()
    {
        // The window owns the two original poses.
        for (int frame = 1; frame < FrameCount - 1; frame++) frames[frame].Dispose();
        foreach (var shape in silhouettes) shape.Dispose();
    }
}
