using ImageGridFusion.Imaging;

namespace ImageGridFusion.Tests.Imaging;

/// <summary>The registry of the ONNX sessions open (workfiles/20261120-engines-memory-unload.md § Loaded Engines Registry).</summary>
[TestClass]
public sealed class LoadedEnginesTests
{
    [TestMethod]
    public void HandleRegistersItsFileSizeUntilDisposed()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[1234]);
            var handle = LoadedEngines.Open(EngineKind.Faces, path);

            CollectionAssert.AreEqual(new[] { new LoadedEngine(EngineKind.Faces, 1234) }, LoadedEngines.Snapshot().ToArray());
            Assert.AreEqual(1234, LoadedEngines.TotalBytes);

            handle.Dispose();
            Assert.AreEqual(0, LoadedEngines.Snapshot().Count);

            // Disposed twice: nothing more is taken away.
            using var other = LoadedEngines.Open(EngineKind.Vision, 10);
            handle.Dispose();
            Assert.AreEqual(10, LoadedEngines.TotalBytes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void MissingFileCountsAsNothing()
    {
        using var handle = LoadedEngines.Open(EngineKind.RapidOcr, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".onnx"));

        CollectionAssert.AreEqual(new[] { new LoadedEngine(EngineKind.RapidOcr, 0) }, LoadedEngines.Snapshot().ToArray());
    }

    [TestMethod]
    public void ModelsOfOneKindSumIntoOneRowInTheKindsOrder()
    {
        using var captions = LoadedEngines.Open(EngineKind.Captions, 300);
        using var subject = LoadedEngines.Open(EngineKind.Cutout, 100);
        using var encoder = LoadedEngines.Open(EngineKind.Cutout, 100);

        CollectionAssert.AreEqual(
            new[] { new LoadedEngine(EngineKind.Cutout, 200), new LoadedEngine(EngineKind.Captions, 300) },
            LoadedEngines.Snapshot().ToArray());
        Assert.AreEqual(500, LoadedEngines.TotalBytes);
    }

    [TestMethod]
    public void ChangedRaisedOnOpenAndOnClose()
    {
        int raised = 0;
        void Count(object? sender, EventArgs e) => raised++;
        LoadedEngines.Changed += Count;
        try
        {
            var handle = LoadedEngines.Open(EngineKind.Upscale, 64);
            Assert.AreEqual(1, raised);

            handle.Dispose();
            Assert.AreEqual(2, raised);

            handle.Dispose();
            Assert.AreEqual(2, raised);
        }
        finally
        {
            LoadedEngines.Changed -= Count;
        }
    }

    [TestMethod]
    public void OpensAndClosesFromSeveralThreadsLeaveNothingBehind()
    {
        Parallel.For(0, 64, i =>
        {
            var kind = (EngineKind)(i % Enum.GetValues<EngineKind>().Length);
            for (int step = 0; step < 50; step++)
            {
                using var handle = LoadedEngines.Open(kind, step);
            }
        });

        Assert.AreEqual(0, LoadedEngines.Snapshot().Count);
        Assert.AreEqual(0, LoadedEngines.TotalBytes);
    }
}
