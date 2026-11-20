using System.Drawing;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>Which helper indicators a change shows (RULES.md § On-Cell Helper Indicators › Shown on Change, workfiles/20261120-helper-indicators-on-change.md).</summary>
[TestClass]
public sealed class IndicatorValuesTests
{
    private static readonly Size Shown = new(800, 600);

    private static IndicatorValues Of(Rectangle cell, ImageLook look) => IndicatorValues.Of(cell, look, look, Shown);

    [TestMethod]
    public void SameValuesShowNothing()
    {
        var cell = new Rectangle(0, 0, 600, 400);
        var look = ImageLook.None.WithBlur(BlurEffect.Default).WithCrop(CropEffect.Default);

        Assert.AreEqual(HelperIndicator.None, Of(cell, look).ChangedFrom(Of(cell, look)));
    }

    [TestMethod]
    public void EachValueNamesItsOwnIndicator()
    {
        var before = new IndicatorValues(100, new Size(600, 400), Point.Empty, new Rectangle(1, 1, 5, 5), new Rectangle(0, 0, 9, 9));

        Assert.AreEqual(HelperIndicator.Zoom, (before with { ZoomPercent = 120 }).ChangedFrom(before));
        Assert.AreEqual(HelperIndicator.Position, (before with { Offset = new Point(3, 0) }).ChangedFrom(before));
        Assert.AreEqual(HelperIndicator.Blur, (before with { Blur = new Rectangle(2, 1, 5, 5) }).ChangedFrom(before));
        Assert.AreEqual(HelperIndicator.Crop, (before with { Crop = new Rectangle(0, 0, 8, 9) }).ChangedFrom(before));
    }

    [TestMethod]
    public void ReshapedCellShowsTheBadgeWithAFreeZoom()
    {
        var look = ImageLook.None.WithZoom(1.5);

        var before = Of(new Rectangle(0, 0, 600, 400), look);
        var after = Of(new Rectangle(0, 0, 500, 400), look);

        Assert.AreEqual(before.ZoomPercent, after.ZoomPercent, "a free zoom keeps its percentage");
        Assert.IsTrue(after.ChangedFrom(before).HasFlag(HelperIndicator.Zoom));
    }

    [TestMethod]
    public void ReshapedCellChangesTheFitModesPercentage()
    {
        var look = ImageLook.None.WithZoomFit(ZoomFit.Contain);

        var before = Of(new Rectangle(0, 0, 600, 400), look);
        var after = Of(new Rectangle(0, 0, 300, 400), look);

        Assert.AreNotEqual(before.ZoomPercent, after.ZoomPercent);
    }

    [TestMethod]
    public void MovedSeparatorMovesTheBlurBars()
    {
        var look = ImageLook.None.WithBlur(BlurEffect.Default);

        var before = Of(new Rectangle(0, 0, 600, 400), look);
        var after = Of(new Rectangle(0, 0, 450, 400), look);

        Assert.IsTrue(after.ChangedFrom(before).HasFlag(HelperIndicator.Blur));
    }

    [TestMethod]
    public void EffectTurnedOffShowsNoBars()
    {
        var cell = new Rectangle(0, 0, 600, 400);

        var before = Of(cell, ImageLook.None.WithBlur(BlurEffect.Default).WithCrop(CropEffect.Default));
        var after = Of(cell, ImageLook.None);

        Assert.AreEqual(HelperIndicator.None, after.ChangedFrom(before));
    }

    [TestMethod]
    public void SameExportCellReadsTheSameWhateverThePreview()
    {
        // The values are read in the export's cells: the preview's size never reaches them.
        var look = ImageLook.None.WithZoom(1.3).WithBlur(BlurEffect.Default);
        var cell = new Rectangle(600, 0, 600, 628);

        Assert.AreEqual(Of(cell, look), Of(cell, look));
        Assert.AreEqual(HelperIndicator.None, Of(cell, look).ChangedFrom(Of(cell, look)));
    }
}
