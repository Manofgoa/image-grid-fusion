using System.Drawing;
using System.Drawing.Imaging;
using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The file explorer's own thumbnail cache on disk (workfiles/20261120-explorer-faster-thumbnails.md § The Disk Cache).
[TestClass]
public sealed class ThumbnailDiskCacheTests
{
    private static readonly ThumbnailStamp Stamp = new(1234, 638_000_000_000_000_000);

    private string _folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        this._folder = Path.Combine(Path.GetTempPath(), "thumbnail-disk-cache-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._folder);
    }

    [TestCleanup]
    public void DeleteFolder()
    {
        try
        {
            Directory.Delete(this._folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [TestMethod]
    public void AStepReadsTheLargestLevelNotAboveItsSide()
    {
        Assert.AreEqual(-1, ThumbnailStore.LevelFor(15));
        Assert.AreEqual(0, ThumbnailStore.LevelFor(16));
        Assert.AreEqual(1, ThumbnailStore.LevelFor(63));
        Assert.AreEqual(2, ThumbnailStore.LevelFor(64));
        Assert.AreEqual(3, ThumbnailStore.LevelFor(1000));
    }

    [TestMethod]
    public void AThumbnailWrittenIsReadBackAtEachLevelItsRatioKept()
    {
        using var store = new ThumbnailStore(this._folder, writes: true);
        using var source = Solid(400, 300, Color.FromArgb(255, 200, 40, 40));
        store.Write("f:a.jpg", Stamp, source);

        foreach (int side in ThumbnailStore.Levels)
        {
            using var read = store.Read("f:a.jpg", Stamp, side, out int level);
            Assert.IsNotNull(read);
            Assert.AreEqual(side, ThumbnailStore.Levels[level]);
            Assert.AreEqual(side, read.Width);
            Assert.AreEqual(side * 3 / 4, read.Height);
        }

        Assert.IsTrue(store.IsDone("f:a.jpg", Stamp));
    }

    [TestMethod]
    public void ASmallSourceKeepsTheLevelsUpToItsSizeAndCountsAsDone()
    {
        using var store = new ThumbnailStore(this._folder, writes: true);
        using var source = Solid(40, 40, Color.Blue);
        store.Write("f:small.png", Stamp, source);

        using var read = store.Read("f:small.png", Stamp, 128, out int level);
        Assert.AreEqual(32, ThumbnailStore.Levels[level]);
        Assert.IsTrue(store.IsDone("f:small.png", Stamp));
    }

    [TestMethod]
    public void TheEntriesSurviveTheStoreBeingOpenedAgain()
    {
        using (var store = new ThumbnailStore(this._folder, writes: true))
        {
            using var source = Solid(200, 100, Color.Green);
            store.Write("f:kept.jpg", Stamp, source);
        }

        using var again = new ThumbnailStore(this._folder, writes: true);
        using var read = again.Read("f:kept.jpg", Stamp, 64, out int level);
        Assert.IsNotNull(read);
        Assert.AreEqual(64, ThumbnailStore.Levels[level]);
    }

    [TestMethod]
    public void AChangedFileMissesItsEntryThenHitsOnceWrittenAgain()
    {
        using var store = new ThumbnailStore(this._folder, writes: true);
        using var source = Solid(200, 200, Color.Gray);
        store.Write("f:b.jpg", Stamp, source);
        var changed = Stamp with { Ticks = Stamp.Ticks + 1 };

        Assert.IsNull(store.Read("f:b.jpg", changed, 64, out _));
        Assert.IsFalse(store.IsDone("f:b.jpg", changed));

        store.Write("f:b.jpg", changed, source);
        using var read = store.Read("f:b.jpg", changed, 64, out _);
        Assert.IsNotNull(read);
        Assert.IsNull(store.Read("f:b.jpg", Stamp, 64, out _));
    }

    [TestMethod]
    public void AThumbnailWithAlphaKeepsItAndAnOpaqueOneStaysOpaque()
    {
        using var store = new ThumbnailStore(this._folder, writes: true);
        using var clear = Solid(256, 256, Color.FromArgb(0, 0, 0, 0));
        using var opaque = Solid(256, 256, Color.FromArgb(255, 10, 120, 200));
        store.Write("f:sticker.png", Stamp, clear);
        store.Write("f:photo.jpg", Stamp, opaque);

        foreach (int side in ThumbnailStore.Levels)
        {
            using var transparent = store.Read("f:sticker.png", Stamp, side, out _);
            using var solid = store.Read("f:photo.jpg", Stamp, side, out _);
            Assert.AreEqual(0, transparent!.GetPixel(side / 2, side / 2).A);
            Assert.AreEqual(255, solid!.GetPixel(side / 2, side / 2).A);
        }
    }

    [TestMethod]
    public void NoThumbnailIsMarkedDoneAndReadsNothing()
    {
        using var store = new ThumbnailStore(this._folder, writes: true);
        store.WriteNone("f:notes.txt", Stamp);

        Assert.IsTrue(store.IsDone("f:notes.txt", Stamp));
        Assert.IsNull(store.Read("f:notes.txt", Stamp, 128, out _));
    }

    [TestMethod]
    public void AStoreThatDoesNotWriteKeepsNothing()
    {
        using var store = new ThumbnailStore(this._folder, writes: false);
        using var source = Solid(200, 200, Color.Gray);
        store.Write("f:c.jpg", Stamp, source);

        Assert.IsNull(store.Read("f:c.jpg", Stamp, 64, out _));
        Assert.IsFalse(Directory.Exists(store.Folder));
    }

    [TestMethod]
    public void ASecondStoreOnTheSameFolderReadsButNeverWrites()
    {
        using var first = new ThumbnailStore(this._folder, writes: true);
        using var source = Solid(200, 200, Color.Gray);
        first.Write("f:e.jpg", Stamp, source);

        using var second = new ThumbnailStore(this._folder, writes: true);
        using var read = second.Read("f:e.jpg", Stamp, 64, out _);
        Assert.IsNotNull(read);

        second.Write("f:f.jpg", Stamp, source);
        Assert.IsNull(second.Read("f:f.jpg", Stamp, 64, out _));
        Assert.IsNull(first.Read("f:f.jpg", Stamp, 64, out _));
    }

    [TestMethod]
    public void ACorruptPackReadsAsMissesAndIsWrittenOver()
    {
        string folder = Path.Combine(this._folder, ThumbnailStore.FolderName);
        Directory.CreateDirectory(folder);
        foreach (int level in ThumbnailStore.Levels)
        {
            File.WriteAllBytes(Path.Combine(folder, ThumbnailStore.FileNameOf(level)), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
        }

        using var store = new ThumbnailStore(this._folder, writes: true);
        Assert.IsNull(store.Read("f:d.jpg", Stamp, 128, out _));

        using var source = Solid(200, 200, Color.Gray);
        store.Write("f:d.jpg", Stamp, source);
        using var read = store.Read("f:d.jpg", Stamp, 128, out _);
        Assert.IsNotNull(read);
    }

    [TestMethod]
    public void ARecordCutShortEndsThePackTheWholeOnesKept()
    {
        using (var store = new ThumbnailStore(this._folder, writes: true))
        {
            using var source = Solid(200, 200, Color.Gray);
            store.Write("f:whole.jpg", Stamp, source);
            store.Write("f:cut.jpg", Stamp, source);
        }

        string pack = Path.Combine(this._folder, ThumbnailStore.FolderName, ThumbnailStore.FileNameOf(64));
        using (var stream = new FileStream(pack, FileMode.Open))
        {
            stream.SetLength(stream.Length - 10);
        }

        using var again = new ThumbnailStore(this._folder, writes: true);
        using var whole = again.Read("f:whole.jpg", Stamp, 64, out int wholeLevel);
        using var cut = again.Read("f:cut.jpg", Stamp, 64, out int cutLevel);
        Assert.AreEqual(64, ThumbnailStore.Levels[wholeLevel]);
        Assert.AreEqual(32, ThumbnailStore.Levels[cutLevel]);
    }

    [TestMethod]
    public void CompactionDropsTheEntriesRefusedAndKeepsTheOthers()
    {
        // Enough noise for the largest level's pack to be worth compacting; the smaller ones stay as they are.
        using var store = new ThumbnailStore(this._folder, writes: true);
        for (int i = 0; i < 300; i++)
        {
            using var noise = Noise(128, i);
            store.Write($"f:{i}.jpg", Stamp, noise);
        }

        store.Compact(key => key == "f:7.jpg");

        using var kept = store.Read("f:7.jpg", Stamp, 128, out int level);
        Assert.AreEqual(128, ThumbnailStore.Levels[level]);
        Assert.IsTrue(store.IsDone("f:7.jpg", Stamp));
        Assert.IsFalse(store.IsDone("f:8.jpg", Stamp));
    }

    [TestMethod]
    public void ThePassKeepsTheIndexedFilesTheirFoldersAndTheirFaces()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"a\b.jpg" };
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" };

        Assert.IsTrue(ThumbnailPass.Keeps(ThumbnailStore.FileKey(@"a\b.jpg"), files, folders));
        Assert.IsTrue(ThumbnailPass.Keeps(ThumbnailStore.FolderKey("a"), files, folders));
        Assert.IsTrue(ThumbnailPass.Keeps(ThumbnailStore.FaceKey(@"a\b.jpg", "|face|1,2,3,4"), files, folders));
        Assert.IsFalse(ThumbnailPass.Keeps(ThumbnailStore.FileKey(@"a\gone.jpg"), files, folders));
        Assert.IsFalse(ThumbnailPass.Keeps(ThumbnailStore.FolderKey("z"), files, folders));
        Assert.IsFalse(ThumbnailPass.Keeps(ThumbnailStore.FaceKey(@"a\gone.jpg", "|face|1,2,3,4"), files, folders));
        Assert.IsFalse(ThumbnailPass.Keeps("x", files, folders));
    }

    [TestMethod]
    public void ThePassMakesTheOpenFolderAndItsSubfoldersFirstEachPartInItsOrder()
    {
        var items = new[] { Item(@"C:\base\a.jpg"), Item(@"C:\base\trip\b.jpg"), Item(@"C:\base\tripping\c.jpg"), Item(@"C:\base\trip\day\d.jpg"), Item(@"C:\base\trip", folder: true) };

        var ordered = ThumbnailPass.Ordered(items, @"C:\base\trip").Select(item => item.FullPath).ToArray();

        CollectionAssert.AreEqual(new[] { @"C:\base\trip\b.jpg", @"C:\base\trip\day\d.jpg", @"C:\base\trip", @"C:\base\a.jpg", @"C:\base\tripping\c.jpg" }, ordered);
    }

    [TestMethod]
    public void WithoutAnOpenFolderThePassKeepsItsOrder()
    {
        var items = new[] { Item(@"C:\base\b.jpg"), Item(@"C:\base\a.jpg") };

        CollectionAssert.AreEqual(items, ThumbnailPass.Ordered(items, null));
    }

    private static ThumbnailPassItem Item(string path, bool folder = false) => new(path, path, Stamp, folder, Cloud: false);

    private static Bitmap Solid(int width, int height, Color color)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, 0, 0, width, height);
        return bitmap;
    }

    private static Bitmap Noise(int side, int seed)
    {
        var random = new Random(seed);
        var bitmap = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                bitmap.SetPixel(x, y, Color.FromArgb(255, random.Next(256), random.Next(256), random.Next(256)));
            }
        }

        return bitmap;
    }
}
