using System.Drawing;
using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.Web;

// The URL zone's previous loads kept between sessions (workfiles/20261120-download-history.md).
[TestClass]
public sealed class DownloadHistoryTests
{
    private string _folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        this._folder = Path.Combine(Path.GetTempPath(), "igf-download-history-tests", Guid.NewGuid().ToString("N"));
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
            // Left for the temp folder's own cleaning.
        }
    }

    [TestMethod]
    public void ANewLoadIsFirst()
    {
        var history = this.Load();
        history.Record(Entry("https://a.example/1"), null, 1000);
        history.Record(Entry("https://a.example/2"), null, 1000);

        CollectionAssert.AreEqual(new[] { "https://a.example/2", "https://a.example/1" }, history.Entries.Select(e => e.Url).ToArray());
    }

    [TestMethod]
    public void TheSameUrlIsOneEntryMovedToTheTop()
    {
        var history = this.Load();
        history.Record(Entry("https://a.example/1", "old"), null, 1000);
        history.Record(Entry("https://a.example/2"), null, 1000);
        history.Record(Entry("https://a.example/1", "new"), null, 1000);

        Assert.AreEqual(2, history.Count);
        Assert.AreEqual("new", history.Entries[0].Name);
    }

    [TestMethod]
    public void TheOldestGoPastTheLimitWithTheirThumbnails()
    {
        var history = this.Load();
        using var picture = new Bitmap(4, 3);
        history.Record(Entry("https://a.example/1"), picture, 2);
        string oldest = history.ThumbnailPath(history.Entries[0])!;
        Assert.IsTrue(File.Exists(oldest));

        history.Record(Entry("https://a.example/2"), picture, 2);
        history.Record(Entry("https://a.example/3"), picture, 2);

        CollectionAssert.AreEqual(new[] { "https://a.example/3", "https://a.example/2" }, history.Entries.Select(e => e.Url).ToArray());
        Assert.IsFalse(File.Exists(oldest));
    }

    [TestMethod]
    public void NoneRecordsNothing()
    {
        var history = this.Load();
        history.Record(Entry("https://a.example/1"), null, 0);

        Assert.AreEqual(0, history.Count);
    }

    [TestMethod]
    public void AWrittenListReadsBackTheSame()
    {
        var history = this.Load();
        var full = new DownloadEntry(
            "https://a.example/video",
            @"C:\temp\clip.mp4",
            "clip",
            new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Utc),
            12_345,
            new Size(1920, 1080),
            TimeSpan.FromSeconds(12.5),
            ContentRating.SensitiveContent,
            WithAccount: true,
            Video: true);
        history.Record(Entry("https://a.example/plain"), null, 1000);
        history.Record(full, null, 1000);

        var read = this.Load();

        Assert.AreEqual(2, read.Count);
        Assert.AreEqual(full, read.Entries[0]);
        Assert.AreEqual("https://a.example/plain", read.Entries[1].Url);
    }

    [TestMethod]
    public void AnUnreadableListIsSetAsideAndStartsEmpty()
    {
        string list = Path.Combine(this._folder, DownloadHistory.FileName);
        File.WriteAllText(list, "{ not json");

        var history = DownloadHistory.Load(this._folder, writes: true, out string? backup);

        Assert.AreEqual(0, history.Count);
        Assert.AreEqual(DownloadHistory.FileName + ".bak", backup);
        Assert.AreEqual("{ not json", File.ReadAllText(list + ".bak"));
        Assert.AreEqual(0, DownloadHistory.Load(this._folder, writes: true, out _).Count);
    }

    [TestMethod]
    public void ARemovedEntryTakesItsThumbnailAndLeavesTheOthers()
    {
        var history = this.Load();
        using var picture = new Bitmap(4, 3);
        history.Record(Entry("https://a.example/1"), picture, 1000);
        history.Record(Entry("https://a.example/2"), picture, 1000);
        string thumbnail = history.ThumbnailPath(history.Entries[1])!;

        Assert.IsTrue(history.Remove("https://a.example/1"));

        Assert.AreEqual("https://a.example/2", history.Entries.Single().Url);
        Assert.IsFalse(File.Exists(thumbnail));
        Assert.AreEqual(1, this.Load().Count);
    }

    [TestMethod]
    public void ClearDropsEveryEntry()
    {
        var history = this.Load();
        history.Record(Entry("https://a.example/1"), null, 1000);
        history.Record(Entry("https://a.example/2"), null, 1000);

        Assert.AreEqual(2, history.Excess(0));
        Assert.AreEqual(2, history.Clear());
        Assert.AreEqual(0, this.Load().Count);
    }

    [TestMethod]
    public void AHistoryThatDoesNotWriteWritesNothing()
    {
        var writer = this.Load();
        writer.Record(Entry("https://a.example/1"), null, 1000);

        var reader = DownloadHistory.Load(this._folder, writes: false, out _);
        reader.Record(Entry("https://a.example/2"), null, 1000);
        reader.Remove("https://a.example/1");

        Assert.AreEqual("https://a.example/1", this.Load().Entries.Single().Url);
    }

    // A --new-instance shows what it loaded, for its session (workfiles/20261120-download-history.md Iteration 5).
    [TestMethod]
    public void AHistoryThatDoesNotWriteKeepsItsLoadsInMemory()
    {
        var reader = DownloadHistory.Load(this._folder, writes: false, out _);
        using var picture = new Bitmap(4, 3);
        reader.Record(Entry("https://a.example/1"), picture, 1000);

        var entry = reader.Entries.Single();
        Assert.AreEqual("https://a.example/1", entry.Url);
        Assert.IsNull(reader.ThumbnailPath(entry));
        Assert.AreEqual(new Size(4, 3), reader.MemoryThumbnail(entry)!.Size);
        Assert.IsFalse(Directory.EnumerateFileSystemEntries(this._folder).Any());

        reader.Remove(entry.Url);
        Assert.IsNull(reader.MemoryThumbnail(entry));
    }

    [TestMethod]
    public void TheFilterFindsNamesAndUrlsWholeWordsFirst()
    {
        DownloadEntry[] entries =
        [
            Entry("https://x.com/a/status/1", "cats everywhere"),
            Entry("https://youtube.com/watch?v=2", "a cat video"),
            Entry("https://example.com/dog.jpg", "dog"),
        ];

        var found = DownloadHistory.Filter(entries, ["cat"]);
        CollectionAssert.AreEqual(new[] { "a cat video", "cats everywhere" }, found.Select(e => e.Name).ToArray());

        Assert.AreEqual("dog", DownloadHistory.Filter(entries, ["example"]).Single().Name);
        Assert.AreEqual(0, DownloadHistory.Filter(entries, ["cat", "dog"]).Count);
        Assert.AreEqual(3, DownloadHistory.Filter(entries, []).Count);
    }

    [TestMethod]
    public void TheLimitReadIsOneOfTheChoices()
    {
        Assert.AreEqual(1000, DownloadHistory.LimitOf(null));
        Assert.AreEqual(1000, DownloadHistory.LimitOf(250));
        foreach (int limit in DownloadHistory.Limits)
        {
            Assert.AreEqual(limit, DownloadHistory.LimitOf(limit));
        }
    }

    private DownloadHistory Load() => DownloadHistory.Load(this._folder, writes: true, out _);

    private static DownloadEntry Entry(string url, string name = "media") =>
        new(url, Path.Combine(Path.GetTempPath(), "igf-missing", name + ".jpg"), name, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));
}
