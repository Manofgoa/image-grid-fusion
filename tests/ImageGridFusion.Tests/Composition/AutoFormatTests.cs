using System.Drawing;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>The auto output format: the ratio and the separators showing the most of the images, every zoom kept (workfiles/20261207-auto-output-format.md).</summary>
[TestClass]
public sealed class AutoFormatTests
{
    private const double Fallback = OutputFormats.TwitterRatio;

    private static readonly Func<GridLayout, Size, Rectangle[]> CellsOf = (layout, canvas) => layout.Cells(canvas);

    private static AutoFormat.Content Image(int width, int height, ImageLook? look = null) => new(new Size(width, height), look ?? ImageLook.None);

    private static GridLayout Layout(string id) => GridLayout.For(2).First(l => l.Id == id);

    private static double CellRatio(GridLayout layout, double ratio, int index)
    {
        var canvas = new Size(4000, (int)Math.Round(4000 / ratio));
        var cell = layout.Cells(canvas)[index];
        return cell.Width / (double)cell.Height;
    }

    [TestMethod]
    public void SingleImageGetsItsOwnRatio()
    {
        double ratio = AutoFormat.Ratio(GridLayout.Default(1), [Image(1600, 900)], CellsOf, Fallback);

        Assert.AreEqual(16.0 / 9, ratio, 0.01);
    }

    [TestMethod]
    public void SideBySideImagesGetTheirShapesAndOneHeight()
    {
        var (ratio, layout) = AutoFormat.Fitted(Layout("2-columns"), [Image(1200, 900), Image(900, 1200)], CellsOf, Fallback);

        Assert.AreEqual((4.0 / 3) + (3.0 / 4), ratio, 0.02);
        Assert.AreEqual(4.0 / 3, CellRatio(layout, ratio, 0), 0.02);
        Assert.AreEqual(3.0 / 4, CellRatio(layout, ratio, 1), 0.02);
    }

    [TestMethod]
    public void StackedImagesGetTheirShapesAndOneWidth()
    {
        var (ratio, layout) = AutoFormat.Fitted(Layout("2-rows"), [Image(1600, 900), Image(1200, 900)], CellsOf, Fallback);

        Assert.AreEqual(1 / ((9.0 / 16) + (3.0 / 4)), ratio, 0.02);
        Assert.AreEqual(16.0 / 9, CellRatio(layout, ratio, 0), 0.03);
        Assert.AreEqual(4.0 / 3, CellRatio(layout, ratio, 1), 0.03);
    }

    [TestMethod]
    public void ZoomedInImageIsJudgedAtItsZoom()
    {
        var zoomed = Image(1600, 900, ImageLook.None.WithZoom(1.5));

        double cost = AutoFormat.Cost(GridLayout.Default(1), 16.0 / 9, [zoomed], CellsOf, refitsArrival: true);

        // Zoomed in 1.5 times in a cell of its shape, the image shows 1 / 2.25 of itself: never zoomed out to show more.
        Assert.AreEqual(1 - (1 / 2.25), cost, 0.001);
    }

    [TestMethod]
    public void WholeImagesGoToTheFewestBands()
    {
        var arrived = Image(900, 1600, ImageLook.None.WithArrivalZoom(0.8));

        var (ratio, _) = AutoFormat.Fitted(GridLayout.Default(1), [arrived], CellsOf, Fallback);

        Assert.AreEqual(9.0 / 16, ratio, 0.01);
    }

    [TestMethod]
    public void FourCellsAreFittedQuickly()
    {
        var layout = GridLayout.Default(4);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        AutoFormat.Fitted(layout, [Image(1600, 900), Image(900, 1600), Image(1200, 900), Image(1000, 1000)], CellsOf, Fallback);

        // A click on a button: it must answer at once.
        Assert.IsLessThan(1500, watch.ElapsedMilliseconds);
    }

    [TestMethod]
    public void RatioGoesIntoTheCustomFieldsAsSmallNumbers()
    {
        Assert.AreEqual(new Size(25, 12), AutoFormat.Simplest(25.0 / 12));
        Assert.AreEqual(new Size(16, 9), AutoFormat.Simplest(1.7778));
        Assert.AreEqual(new Size(1, 1), AutoFormat.Simplest(1));
    }

    [TestMethod]
    public void NothingToWeighGivesTheFallback()
    {
        var layout = Layout("2-columns");

        Assert.AreEqual(Fallback, AutoFormat.Ratio(layout, [null, null], CellsOf, Fallback));
        Assert.AreEqual((Fallback, layout), AutoFormat.Fitted(layout, [null], CellsOf, Fallback));
    }

    [TestMethod]
    public void RatioStaysWithinTheFreeBounds()
    {
        Assert.AreEqual(OutputFormats.MaxFreeRatio, AutoFormat.Ratio(GridLayout.Default(1), [Image(4000, 500)], CellsOf, Fallback), 0.01);
        Assert.AreEqual(OutputFormats.MinFreeRatio, AutoFormat.Ratio(GridLayout.Default(1), [Image(500, 4000)], CellsOf, Fallback), 0.01);
    }
}
