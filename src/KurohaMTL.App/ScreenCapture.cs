using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace KurohaMTL.App;

internal static class ScreenCapture
{
    private const int ThumbWidth = 320;

    public static Bitmap Grab(ScreenRegion r)
    {
        var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size);
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    public static Thumbnail Thumb(Bitmap src)
    {
        int w = Math.Min(ThumbWidth, src.Width);
        int h = Math.Max(1, (int)Math.Round((double)src.Height * w / src.Width));
        using var small = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(src, new Rectangle(0, 0, w, h));
        }
        var data = small.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var grey = new byte[w * h];
            var row = new byte[w * 3];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < w; x++) // stored as blue, green, red
                    grey[y * w + x] = (byte)((row[x * 3] * 29 + row[x * 3 + 1] * 150 + row[x * 3 + 2] * 77) >> 8);
            }
            return new Thumbnail(w, h, grey);
        }
        finally
        {
            small.UnlockBits(data);
        }
    }

    public static byte[] ToPng(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
