using ImageGridFusion.Imaging;

namespace ImageGridFusion.Tests.Imaging;

/// <summary>
/// The export's three stages running at once (workfiles/20261120-long-video-export-speed.md § 2 A): every frame through
/// every stage in order, the first failure thrown as raised, a cancellation stopping them, and nothing left behind.
/// </summary>
[TestClass]
public sealed class FramePipelineTests
{
    [TestMethod]
    public void EveryFrameGoesThroughEveryStageInOrder()
    {
        var consumed = new List<(int Frame, string Item)>();
        FramePipeline.Run(
            50,
            k => k * 10,
            (k, value, _) =>
            {
                Thread.SpinWait(k % 7 * 1000);
                return $"{k}:{value}";
            },
            (k, item) => consumed.Add((k, item)),
            _ => Assert.Fail("Nothing to drop"),
            _ => Assert.Fail("Nothing to drop"),
            2,
            1,
            new PipelineTimes(),
            CancellationToken.None);

        CollectionAssert.AreEqual(Enumerable.Range(0, 50).Select(k => (k, $"{k}:{k * 10}")).ToList(), consumed);
    }

    [TestMethod]
    public void TwoTransformersHandTheFramesBackInOrder()
    {
        var consumed = new List<int>();
        int busy = 0;
        int most = 0;
        FramePipeline.Run(
            200,
            k => k,
            (k, value, _) =>
            {
                int now = Interlocked.Increment(ref busy);
                InterlockedMax(ref most, now);

                // The odd frames take longer: their even successors finish first.
                Thread.Sleep(k % 2 == 1 ? 3 : 0);
                Interlocked.Decrement(ref busy);
                return value;
            },
            (k, value) =>
            {
                Assert.AreEqual(k, value);
                consumed.Add(value);
            },
            _ => { },
            _ => { },
            2,
            1,
            new PipelineTimes(),
            CancellationToken.None,
            transformers: 2);

        CollectionAssert.AreEqual(Enumerable.Range(0, 200).ToList(), consumed);
        Assert.AreEqual(2, most, "Two frames transformed at once");
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = target) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }

    [TestMethod]
    public void FailureOfAStageIsThrownAsRaisedAndLeftFramesAreDropped()
    {
        int produced = 0;
        int transformed = 0;
        int dropped = 0;
        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => FramePipeline.Run(
            1000,
            k =>
            {
                Interlocked.Increment(ref produced);
                return k;
            },
            (k, value, _) =>
            {
                if (k == 5)
                {
                    throw new InvalidOperationException("compose failed");
                }

                Interlocked.Increment(ref transformed);
                return value;
            },
            (_, _) => { },
            _ => Interlocked.Increment(ref dropped),
            _ => Interlocked.Increment(ref dropped),
            2,
            1,
            new PipelineTimes(),
            CancellationToken.None));

        Assert.AreEqual("compose failed", failure.Message);
        Assert.IsTrue(produced < 1000, "The first stage stops");

        // Every frame produced was transformed, failed (frame 5), or dropped.
        Assert.AreEqual(produced, transformed + 1 + dropped);
    }

    [TestMethod]
    public void FailureOfTheLastStageStopsTheOthers()
    {
        int produced = 0;
        Assert.ThrowsExactly<OutOfMemoryException>(() => FramePipeline.Run(
            1000,
            k => Interlocked.Increment(ref produced),
            (_, value, _) => value,
            (k, _) =>
            {
                if (k == 3)
                {
                    throw new OutOfMemoryException();
                }
            },
            _ => { },
            _ => { },
            2,
            1,
            new PipelineTimes(),
            CancellationToken.None));

        Assert.IsTrue(produced < 1000);
    }

    [TestMethod]
    public void CancellationStopsEveryStage()
    {
        using var cancellation = new CancellationTokenSource();
        int consumed = 0;
        Assert.ThrowsExactly<OperationCanceledException>(() => FramePipeline.Run(
            100_000,
            k => k,
            (_, value, _) => value,
            (k, _) =>
            {
                if (++consumed == 10)
                {
                    cancellation.Cancel();
                }
            },
            _ => { },
            _ => { },
            2,
            1,
            new PipelineTimes(),
            cancellation.Token));

        Assert.IsTrue(consumed < 100);
    }

    [TestMethod]
    public void TimesAreKept()
    {
        var times = new PipelineTimes();
        FramePipeline.Run(5, k => k, (_, v, _) => { Thread.Sleep(5); return v; }, (_, _) => { }, _ => { }, _ => { }, 2, 1, times, CancellationToken.None);

        Assert.IsTrue(times.Transform >= TimeSpan.FromMilliseconds(20));
        Assert.IsTrue(times.Wall >= times.Transform);
    }
}
