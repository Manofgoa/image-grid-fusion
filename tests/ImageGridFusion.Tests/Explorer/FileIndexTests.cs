using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The cloud mark in files.index (workfiles/20261105-cloud-placeholders.md § Index).
[TestClass]
public sealed class FileIndexTests
{
    private string _folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        this._folder = Path.Combine(Path.GetTempPath(), "igf-file-index-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._folder);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(this._folder, recursive: true);

    [TestMethod]
    public void AVersion3IndexIsReadItsFilesNotInTheCloud()
    {
        string path = this.Write("ImageGridFusion index 3", "a.png\t2026-01-02T03:04:05.0000000Z\t1234", "b.jpg\t2026-01-02T03:04:05.0000000Z\t99");

        var index = FileIndex.Load(path, this._folder);

        Assert.IsNotNull(index);
        Assert.AreEqual(2, index.Count);
        Assert.IsFalse(index.Entries.Any(e => e.Cloud));
        Assert.AreEqual(1234L, index.Entries[0].Size);
    }

    [TestMethod]
    public void TheCloudMarkIsReadAndWrittenBack()
    {
        string path = this.Write("ImageGridFusion index 4", "a.png\t2026-01-02T03:04:05.0000000Z\t1234\tc", "b.jpg\t2026-01-02T03:04:05.0000000Z\t99\t");

        var index = FileIndex.Load(path, this._folder)!;
        string saved = Path.Combine(this._folder, "saved.index");
        index.Save(saved);
        var again = FileIndex.Load(saved, this._folder)!;

        CollectionAssert.AreEqual(new[] { true, false }, index.Entries.Select(e => e.Cloud).ToArray());
        CollectionAssert.AreEqual(new[] { true, false }, again.Entries.Select(e => e.Cloud).ToArray());
        Assert.AreEqual("ImageGridFusion index 4", File.ReadLines(saved).First());
    }

    [TestMethod]
    public void AnEntryWithoutTheColumnIsNotInTheCloud()
    {
        string path = this.Write("ImageGridFusion index 4", "a.png\t2026-01-02T03:04:05.0000000Z\t1234");

        var index = FileIndex.Load(path, this._folder)!;

        Assert.IsFalse(index.Entries[0].Cloud);
    }

    private string Write(string header, params string[] lines)
    {
        string path = Path.Combine(this._folder, "files.index");
        File.WriteAllLines(path, [header, this._folder, "2026-01-02T03:04:05.0000000+01:00", .. lines]);
        return path;
    }
}
