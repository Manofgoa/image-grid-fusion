using ImageGridFusion.UI;

namespace ImageGridFusion.Tests.UI;

// The breadcrumb's colors inside a secondary source (workfiles/20261110-secondary-source-subfolder-colors.md § Breadcrumb).
[TestClass]
public sealed class BreadcrumbColorsTests
{
    private static readonly Color Violet = Color.FromArgb(106, 61, 184);

    [TestMethod]
    public void WithoutASourceTheLinksAreBlueAndTheOpenFolderBlack()
    {
        Assert.AreEqual(SystemColors.HotTrack, Breadcrumb.SegmentColor(0, last: false, int.MaxValue, default));
        Assert.AreEqual(SystemColors.HotTrack, Breadcrumb.SegmentColor(2, last: false, int.MaxValue, default));
        Assert.AreEqual(SystemColors.ControlText, Breadcrumb.SegmentColor(3, last: true, int.MaxValue, default));
    }

    [TestMethod]
    public void TheBaseFolderBeforeTheSourceKeepsItsLinkBlue()
    {
        Assert.AreEqual(SystemColors.HotTrack, Breadcrumb.SegmentColor(0, last: false, 1, Violet));
    }

    [TestMethod]
    public void EverySegmentFromTheSourceDownTakesItsColor()
    {
        // Outils RS │ 2026 › Vendu › Congélateur Far: the source at 1, the open folder at 3.
        Assert.AreEqual(Violet, Breadcrumb.SegmentColor(1, last: false, 1, Violet), "the source's name");
        Assert.AreEqual(Violet, Breadcrumb.SegmentColor(2, last: false, 1, Violet), "a folder of the source");
        Assert.AreEqual(Violet, Breadcrumb.SegmentColor(3, last: true, 1, Violet), "the open folder");
    }

    [TestMethod]
    public void TheSourcesRootOpenTakesItsColor()
    {
        Assert.AreEqual(Violet, Breadcrumb.SegmentColor(1, last: true, 1, Violet));
    }
}
