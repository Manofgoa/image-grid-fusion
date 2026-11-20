using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The steps a tile climbs and the workers' count (workfiles/20261120-explorer-progressive-thumbnails.md § Steps).
[TestClass]
public sealed class ThumbnailStepsTests
{
    [TestMethod]
    public void NothingSavedGivesTheDefaultLadder()
    {
        CollectionAssert.AreEqual(new[] { 10, 25, 50 }, ThumbnailSteps.Normalize(null));
    }

    [TestMethod]
    public void SavedStepsAreSortedEachOnceTheUnknownOnesIgnored()
    {
        CollectionAssert.AreEqual(new[] { 10, 50 }, ThumbnailSteps.Normalize([50, 7, 10, 10, 100]));
    }

    [TestMethod]
    public void AnEmptyListMeansTheLastStepAlone()
    {
        CollectionAssert.AreEqual(new[] { 256 }, ThumbnailSteps.Sides(ThumbnailSteps.Normalize([]), 256));
    }

    [TestMethod]
    public void TheSidesEndWithTheTilesOwnFlooredAtTheMinimum()
    {
        CollectionAssert.AreEqual(new[] { 32, 64, 128, 256 }, ThumbnailSteps.Sides([10, 25, 50], 256));
        CollectionAssert.AreEqual(new[] { 102, 256, 512, 1024 }, ThumbnailSteps.Sides([10, 25, 50], 1024));
    }

    [TestMethod]
    public void AStepNoSharperThanTheOneBeforeIsDropped()
    {
        CollectionAssert.AreEqual(new[] { 32, 256 }, ThumbnailSteps.Sides([5, 10], 256));
    }

    [TestMethod]
    public void TheWorkersAreFourByDefaultClampedFromOneToEight()
    {
        Assert.AreEqual(4, ThumbnailSteps.Workers(null));
        Assert.AreEqual(1, ThumbnailSteps.Workers(0));
        Assert.AreEqual(8, ThumbnailSteps.Workers(99));
        Assert.AreEqual(3, ThumbnailSteps.Workers(3));
    }
}
