using System.Drawing;
using System.Drawing.Imaging;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>
/// The Background's intermediate image drawn again over its extended edges, rather than the image scaled a second time
/// (workfiles/20261120-long-video-export-speed.md § 2 D): an opaque frame — a video's — gives the same pixels as the
/// same frame with an alpha channel, which takes the path scaling it twice.
/// </summary>
[TestClass]
public sealed class CompositorBackgroundTests
{
    public static IEnumerable<object[]> Fills =>
    [
        [BackgroundFill.CornerPixel],
        [BackgroundFill.Miter],
        [BackgroundFill.BackgroundCorners],
    ];

    [TestMethod]
    [DynamicData(nameof(Fills))]
    public void OpaqueFrameDrawsTheSamePixelsAsTheScaledPath(BackgroundFill fill)
    {
        using var opaque = Pattern(PixelFormat.Format32bppRgb);
        using var alpha = Pattern(PixelFormat.Format32bppArgb);
        var look = ImageLook.None.WithBackground(BackgroundEffect.Default.WithMode(fill));

        // A wide cell around a tall image: bands on both sides, the image scaled down.
        var cell = new Rectangle(7, 5, 160, 90);
        using var reused = Draw(opaque, look, cell, fast: false);
        using var scaled = Draw(alpha, look, cell, fast: false);

        AssertSamePixels(scaled, reused);
    }

    [TestMethod]
    public void FastPathDrawsTheSamePixelsToo()
    {
        using var opaque = Pattern(PixelFormat.Format32bppRgb);
        using var alpha = Pattern(PixelFormat.Format32bppArgb);
        var look = ImageLook.None.WithBackground(BackgroundEffect.Default.WithMode(BackgroundFill.CornerPixel));
        var cell = new Rectangle(0, 0, 120, 120);

        using var reused = Draw(opaque, look, cell, fast: true);
        using var scaled = Draw(alpha, look, cell, fast: true);

        AssertSamePixels(scaled, reused);
    }

    private static Bitmap Draw(Bitmap image, ImageLook look, Rectangle cell, bool fast)
    {
        var canvas = new Bitmap(cell.Right + 3, cell.Bottom + 3, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(canvas);
        g.Clear(Color.White);
        Compositor.DrawCell(g, new Frame(image, BandColor.Of(image), look), cell, fast);
        return canvas;
    }

    /// <summary>A tall image of colored stripes and a gradient, every pixel opaque, in <paramref name="format"/>.</summary>
    private static Bitmap Pattern(PixelFormat format)
    {
        var bitmap = new Bitmap(60, 100, format);
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                bitmap.SetPixel(x, y, Color.FromArgb(255, (x * 37 + y) % 256, (y * 11) % 256, ((x / 6) % 2) * 200 + 20));
            }
        }

        return bitmap;
    }

    private static void AssertSamePixels(Bitmap expected, Bitmap actual)
    {
        Assert.AreEqual(expected.Size, actual.Size);
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                Assert.AreEqual(expected.GetPixel(x, y).ToArgb(), actual.GetPixel(x, y).ToArgb(), $"Pixel ({x}, {y})");
            }
        }
    }
}
