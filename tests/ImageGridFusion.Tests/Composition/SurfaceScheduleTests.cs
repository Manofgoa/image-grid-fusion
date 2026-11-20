using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>The surfaces one after the other, and a surface's duration (workfiles/20261106-surface-cascade.md § Surface Duration, § Timing and Sound).</summary>
[TestClass]
public sealed class SurfaceScheduleTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static SurfaceSchedule Sequence(params double[] seconds) => new(seconds.Select(S));

    [TestMethod]
    public void DurationsAddUpToTheTotal()
    {
        var schedule = Sequence(6, 3, 4.5);

        Assert.AreEqual(S(13.5), schedule.Total);
        Assert.AreEqual(3, schedule.Count);
        Assert.AreEqual(TimeSpan.Zero, schedule.StartOf(0));
        Assert.AreEqual(S(6), schedule.StartOf(1));
        Assert.AreEqual(S(9), schedule.StartOf(2));
    }

    [TestMethod]
    public void GridTimeGivesTheSurfaceAndTheTimeInsideIt()
    {
        var schedule = Sequence(6, 3, 4.5);

        Assert.AreEqual(0, schedule.IndexAt(TimeSpan.Zero));
        Assert.AreEqual(0, schedule.IndexAt(S(5.9)));
        Assert.AreEqual(1, schedule.IndexAt(S(6)));
        Assert.AreEqual(S(1.5), schedule.LocalAt(S(7.5)));
        Assert.AreEqual(2, schedule.IndexAt(S(13)));
        Assert.AreEqual(S(4), schedule.LocalAt(S(13)));
    }

    [TestMethod]
    public void PastTheTotalTheSequenceStartsOver()
    {
        var schedule = Sequence(6, 3);

        Assert.AreEqual(0, schedule.IndexAt(S(9)));
        Assert.AreEqual(TimeSpan.Zero, schedule.LocalAt(S(9)));
        Assert.AreEqual(1, schedule.IndexAt(S(16)));
        Assert.AreEqual(S(1), schedule.LocalAt(S(16)));
    }

    [TestMethod]
    public void OriginIsWhereThisPlayOfTheSurfaceBegan()
    {
        var schedule = Sequence(6, 3);

        Assert.AreEqual(S(6), schedule.OriginAt(S(7)));
        Assert.AreEqual(S(15), schedule.OriginAt(S(16)));
        Assert.AreEqual(TimeSpan.Zero, schedule.OriginAt(S(-2)));
    }

    [TestMethod]
    public void BoundariesAreTheTimelineTicksLapAfterLap()
    {
        var schedule = Sequence(6, 3);

        CollectionAssert.AreEqual(new[] { S(6) }, schedule.Boundaries(S(9)).ToArray());
        CollectionAssert.AreEqual(new[] { S(6), S(9), S(15) }, schedule.Boundaries(S(16)).ToArray());
    }

    [TestMethod]
    public void OneSurfaceIsItsOwnSequence()
    {
        var schedule = Sequence(4);

        Assert.AreEqual(S(4), schedule.Total);
        Assert.AreEqual(0, schedule.IndexAt(S(5)));
        Assert.AreEqual(S(1), schedule.LocalAt(S(5)));
        Assert.AreEqual(0, schedule.Boundaries(S(4)).Count);
    }

    [TestMethod]
    public void NoSurfaceIsRefused() =>
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceSchedule([]));

    [TestMethod]
    public void AutoTakesTheGridLoopOrThreeSecondsForStills()
    {
        var auto = SurfaceDuration.Initial;

        Assert.IsTrue(auto.Auto);
        Assert.AreEqual(S(12), auto.Resolve(S(12)));
        Assert.AreEqual(SurfaceDuration.StillsLength, auto.Resolve(TimeSpan.Zero));
        Assert.AreEqual(S(3), SurfaceDuration.StillsLength);
    }

    [TestMethod]
    public void FixedDurationIsKeptWithinItsBounds()
    {
        var fixedDuration = SurfaceDuration.Initial.WithFixed(S(8));

        Assert.IsFalse(fixedDuration.Auto);
        Assert.AreEqual(S(8), fixedDuration.Resolve(S(20)));
        Assert.AreEqual(SurfaceDuration.MinFixed, SurfaceDuration.Initial.WithFixed(S(0.1)).Fixed);
        Assert.AreEqual(SurfaceDuration.MaxFixed, SurfaceDuration.Initial.WithFixed(S(600)).Fixed);
    }

    [TestMethod]
    public void BackToAutoKeepsTheFixedDuration()
    {
        var duration = SurfaceDuration.Initial.WithFixed(S(8)).WithAuto(true);

        Assert.IsTrue(duration.Auto);
        Assert.AreEqual(S(8), duration.Fixed);
        Assert.AreEqual(S(5), duration.Resolve(S(5)));
    }

    [TestMethod]
    public void VideoLengthIsTheSequenceOrItsRange()
    {
        var schedule = Sequence(6, 3, 4.5);

        Assert.AreEqual(S(13.5), Animation.VideoLength(schedule.Total, null));
        Assert.AreEqual(S(13.5), Animation.NaturalLength(schedule.Total, null));

        var range = VideoRange.Of(S(2), S(20));
        Assert.AreEqual(S(18), Animation.VideoLength(schedule.Total, null, range));
        Assert.AreEqual(S(2), Animation.VideoStart(Animation.NaturalLength(schedule.Total, null), range));
    }
}
