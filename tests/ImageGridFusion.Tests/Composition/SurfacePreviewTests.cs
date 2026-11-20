using System.Globalization;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>A surface's thumbnail: its animation's times and frames, its tooltip (workfiles/20261120-surface-thumbnails.md).</summary>
[TestClass]
public sealed class SurfacePreviewTests
{
    private static CultureInfo? _culture;

    [ClassInitialize]
    public static void English(TestContext _)
    {
        _culture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }

    [ClassCleanup]
    public static void Restore() => CultureInfo.CurrentUICulture = _culture!;

    private static SurfacePreview.Summary Summary(
        int images = 4,
        string? layout = "Grid",
        bool cascade = false,
        bool borders = false,
        bool seams = false,
        bool background = false,
        int layers = 0,
        params string[] names) =>
        new(2, "4.5 s", true, images, layout, cascade, borders, seams, background, layers, names);

    [TestMethod]
    public void AnimatedPreviewTakesOneTimePerIntervalOverTheLoop()
    {
        var times = SurfacePreview.Times(TimeSpan.FromSeconds(1), 250);

        CollectionAssert.AreEqual(
            new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(750) },
            times.ToArray());
    }

    [TestMethod]
    public void LoopNotAMultipleOfTheIntervalKeepsItsLastPart()
    {
        Assert.AreEqual(5, SurfacePreview.Times(TimeSpan.FromSeconds(1.1), 250).Count);
    }

    [TestMethod]
    public void NotAnimatedOrNotPlayingShowsTheStartingPointAlone()
    {
        CollectionAssert.AreEqual(new[] { TimeSpan.Zero }, SurfacePreview.Times(TimeSpan.FromSeconds(10), 0).ToArray());
        CollectionAssert.AreEqual(new[] { TimeSpan.Zero }, SurfacePreview.Times(TimeSpan.Zero, 250).ToArray());
    }

    [TestMethod]
    public void LongLoopIsCappedAtTheMostFrames()
    {
        Assert.AreEqual(SurfacePreview.MaxFrames, SurfacePreview.Times(TimeSpan.FromHours(1), 100).Count);
    }

    [TestMethod]
    public void FramesLoopWithTheTicks()
    {
        Assert.AreEqual(0, SurfacePreview.FrameAt(0, 4));
        Assert.AreEqual(3, SurfacePreview.FrameAt(3, 4));
        Assert.AreEqual(1, SurfacePreview.FrameAt(9, 4));
        Assert.AreEqual(0, SurfacePreview.FrameAt(7, 1));
        Assert.AreEqual(0, SurfacePreview.FrameAt(7, 0));
    }

    [TestMethod]
    public void IntervalsOfferedHaveTheDefaultAndNotAnimated()
    {
        CollectionAssert.Contains(SurfacePreview.Intervals, SurfacePreview.DefaultInterval);
        CollectionAssert.Contains(SurfacePreview.Intervals, 0);
    }

    [TestMethod]
    public void TipSaysTheDurationTheImagesAndTheLayout()
    {
        var lines = SurfacePreview.Tip(Summary()).Split(Environment.NewLine);

        Assert.AreEqual("Surface 2 · 4.5 s (Auto)", lines[0]);
        Assert.AreEqual("4 images · Grid", lines[1]);
        Assert.AreEqual(2, lines.Length);
    }

    [TestMethod]
    public void TipFixedDurationHasNoAuto()
    {
        var summary = Summary() with { Auto = false };

        Assert.AreEqual("Surface 2 · 4.5 s", SurfacePreview.Tip(summary).Split(Environment.NewLine)[0]);
    }

    [TestMethod]
    public void TipCountsOneImageAndNone()
    {
        Assert.AreEqual("1 image · Grid", SurfacePreview.Tip(Summary(images: 1)).Split(Environment.NewLine)[1]);
        Assert.AreEqual("No image", SurfacePreview.Tip(Summary(images: 0, layout: null)).Split(Environment.NewLine)[1]);
    }

    [TestMethod]
    public void TipListsTheEffectsOnThenTheLayers()
    {
        var lines = SurfacePreview.Tip(Summary(cascade: true, seams: true, background: true, layers: 2)).Split(Environment.NewLine);

        Assert.AreEqual("Cascade · Seams · Grid background · 2 layers", lines[2]);
    }

    [TestMethod]
    public void TipNamesTheFirstThreeContentsThenCountsTheRest()
    {
        var lines = SurfacePreview.Tip(Summary(names: ["a.jpg", "b.mp4", "c.png", "d.gif", "e.jpg"])).Split(Environment.NewLine);

        Assert.AreEqual("a.jpg, b.mp4, c.png +2", lines[^1]);
    }

    [TestMethod]
    public void TipNamesAllWhenThreeOrFewer()
    {
        var lines = SurfacePreview.Tip(Summary(borders: true, layers: 1, names: ["a.jpg", "b.mp4"])).Split(Environment.NewLine);

        Assert.AreEqual("Borders · 1 layer", lines[2]);
        Assert.AreEqual("a.jpg, b.mp4", lines[3]);
    }
}
