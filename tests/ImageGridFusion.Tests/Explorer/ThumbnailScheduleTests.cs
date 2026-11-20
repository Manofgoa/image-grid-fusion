using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The order the tiles' steps load in (workfiles/20261120-explorer-progressive-thumbnails.md § Scheduling).
[TestClass]
public sealed class ThumbnailScheduleTests
{
    private const int Levels = 4;

    [TestMethod]
    public void TheLowestStepOfEveryLoadedTileComesFirstVisibleThenAheadThenBehind()
    {
        var schedule = Schedule(("b1", ThumbnailBand.Behind, 0), ("a1", ThumbnailBand.Ahead, 0), ("v1", ThumbnailBand.Visible, 0), ("v2", ThumbnailBand.Visible, 1));

        var taken = TakeAll(schedule, 4);

        CollectionAssert.AreEqual(new[] { "v1:0", "v2:0", "a1:0", "b1:0" }, taken);
    }

    [TestMethod]
    public void EachStepOfTheVisibleTilesGoesAlongsideTheStepBelowOfTheTilesAhead()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0), ("v2", ThumbnailBand.Visible, 1), ("a1", ThumbnailBand.Ahead, 0), ("b1", ThumbnailBand.Behind, 0));
        TakeAll(schedule, 4);

        var taken = TakeAll(schedule, 10);

        CollectionAssert.AreEqual(
            new[] { "v1:1", "v2:1", "v1:2", "v2:2", "a1:1", "v1:3", "v2:3", "a1:2", "b1:1", "a1:3" },
            taken);
    }

    [TestMethod]
    public void AScrollReordersTheQueue()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0), ("a1", ThumbnailBand.Ahead, 0));

        schedule.SetView([Want("v1", ThumbnailBand.Behind, 0), Want("a1", ThumbnailBand.Visible, 0)], climbing: 10);

        Assert.AreEqual("a1", schedule.Take()!.Value.Key);
    }

    [TestMethod]
    public void ATileOutOfTheLoadedPagesIsDroppedItsStepRefused()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0), ("v2", ThumbnailBand.Visible, 1));
        var job = schedule.Take()!.Value;

        schedule.SetView([Want("v2", ThumbnailBand.Visible, 0)], climbing: 10);

        Assert.IsFalse(schedule.Complete(job.Key, job.Level, missed: false));
        Assert.AreEqual("v2", schedule.Take()!.Value.Key);
        Assert.IsNull(schedule.Take());
    }

    [TestMethod]
    public void ATileNeverGoesBackDownAStep()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0));

        Assert.IsTrue(schedule.Complete("v1", 2, missed: false));

        Assert.IsFalse(schedule.Complete("v1", 1, missed: false));
        Assert.AreEqual(2, schedule.ShownOf("v1"));
    }

    [TestMethod]
    public void AStepMissingFromWindowsCacheGoesStraightToTheLastRankedAsTheNext()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0), ("v2", ThumbnailBand.Visible, 1));
        var first = schedule.Take()!.Value;
        Assert.IsFalse(schedule.Complete(first.Key, first.Level, missed: true));
        var second = schedule.Take()!.Value;
        schedule.Complete(second.Key, second.Level, missed: false);

        var next = schedule.Take()!.Value;

        Assert.AreEqual("v1", next.Key);
        Assert.AreEqual(Levels - 1, next.Level);
        Assert.IsTrue(next.Final);
    }

    [TestMethod]
    public void OnlyTheTilesNearestTheViewClimbPastTheirLowestStep()
    {
        var schedule = new ThumbnailSchedule();
        schedule.SetView([Want("v1", ThumbnailBand.Visible, 0), Want("a1", ThumbnailBand.Ahead, 0)], climbing: 1);

        var taken = TakeAll(schedule, 10);

        CollectionAssert.AreEqual(new[] { "v1:0", "a1:0", "v1:1", "v1:2", "v1:3" }, taken);
    }

    [TestMethod]
    public void ATileDroppedFromTheMainCacheClimbsAgainFromItsLowestStep()
    {
        var schedule = Schedule(("v1", ThumbnailBand.Visible, 0));
        TakeAll(schedule, Levels);

        schedule.Lower("v1", 0);

        CollectionAssert.AreEqual(new[] { "v1:1", "v1:2", "v1:3" }, TakeAll(schedule, 10));
    }

    [TestMethod]
    public void AFolderHasOneStepItsLast()
    {
        var schedule = new ThumbnailSchedule();
        schedule.SetView([new ThumbnailWant("f", ThumbnailBand.Visible, 0, 1)], climbing: 10);

        var job = schedule.Take()!.Value;

        Assert.AreEqual(0, job.Level);
        Assert.IsTrue(job.Final);
    }

    private static ThumbnailSchedule Schedule(params (string Key, ThumbnailBand Band, int Position)[] tiles)
    {
        var schedule = new ThumbnailSchedule();
        schedule.SetView(tiles.Select(tile => Want(tile.Key, tile.Band, tile.Position)), climbing: 10);
        return schedule;
    }

    private static ThumbnailWant Want(string key, ThumbnailBand band, int position) => new(key, band, position, Levels);

    // Takes and completes steps one at a time, as one worker would.
    private static string[] TakeAll(ThumbnailSchedule schedule, int most)
    {
        var taken = new List<string>();
        while (taken.Count < most && schedule.Take() is { } job)
        {
            schedule.Complete(job.Key, job.Level, missed: false);
            taken.Add($"{job.Key}:{job.Level}");
        }

        return [.. taken];
    }
}
