using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// A removed secondary source's index deleted, at removal and at the next start (workfiles/20261109-secondary-source-index-deletion.md).
[TestClass]
public sealed class SecondarySourceIndexTests
{
    private string _root = "";

    [TestInitialize]
    public void CreateRoot()
    {
        this._root = Path.Combine(Path.GetTempPath(), "igf-source-index-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        if (Directory.Exists(this._root))
        {
            Directory.Delete(this._root, recursive: true);
        }
    }

    [TestMethod]
    public void OrphansAreTheIdFoldersOfNoSource()
    {
        string kept = SecondarySources.IdOf(@"D:\Kept");
        string removed = SecondarySources.IdOf(@"D:\Removed");

        var orphans = SecondarySources.Orphans([kept, removed], [@"D:\Kept"]);

        CollectionAssert.AreEqual(new[] { removed }, orphans.ToArray());
    }

    [TestMethod]
    public void ASourceMatchesItsFolderWhateverTheCaseOfItsPath()
    {
        string id = SecondarySources.IdOf(@"D:\Photos\Holidays");

        var orphans = SecondarySources.Orphans([id], [@"d:\PHOTOS\holidays\"]);

        Assert.AreEqual(0, orphans.Count);
    }

    [TestMethod]
    public void AFolderNotShapedLikeAnIdIsLeftAlone()
    {
        var orphans = SecondarySources.Orphans(["notes", "0123456789ABCDEF", "0123456789abcde", "0123456789abcdef0"], []);

        Assert.AreEqual(0, orphans.Count);
    }

    [TestMethod]
    public void NoOrphanWhenEveryFolderIsASources()
    {
        string a = SecondarySources.IdOf(@"D:\A");
        string b = SecondarySources.IdOf(@"E:\B");

        var orphans = SecondarySources.Orphans([a, b], [@"D:\A", @"E:\B"]);

        Assert.AreEqual(0, orphans.Count);
    }

    [TestMethod]
    public void CleanOrphansDeletesTheOrphansOnlyAndCountsThem()
    {
        string kept = this.IndexFolder(SecondarySources.IdOf(@"D:\Kept"));
        string removed = this.IndexFolder(SecondarySources.IdOf(@"D:\Removed"));
        string other = this.IndexFolder("not-an-id");

        int deleted = SecondarySources.CleanOrphans(this._root, [@"D:\Kept"]);

        Assert.AreEqual(1, deleted);
        Assert.IsTrue(Directory.Exists(kept));
        Assert.IsFalse(Directory.Exists(removed));
        Assert.IsTrue(Directory.Exists(other));
    }

    [TestMethod]
    public void CleanOrphansWithoutTheFolderDeletesNothing()
    {
        Assert.AreEqual(0, SecondarySources.CleanOrphans(Path.Combine(this._root, "missing"), []));
    }

    [TestMethod]
    public void FolderSizeAddsUpItsFiles()
    {
        string folder = this.IndexFolder("0123456789abcdef");
        File.WriteAllBytes(Path.Combine(folder, "files.index"), new byte[300]);
        File.WriteAllBytes(Path.Combine(folder, "files.content"), new byte[700]);

        Assert.AreEqual(1000, SecondarySources.FolderSize(folder));
    }

    [TestMethod]
    public void FolderSizeOfAMissingFolderIsZero()
    {
        Assert.AreEqual(0, SecondarySources.FolderSize(Path.Combine(this._root, "missing")));
    }

    [TestMethod]
    public void DeleteFolderDeletesItAndItsFiles()
    {
        string folder = this.IndexFolder("0123456789abcdef");
        File.WriteAllBytes(Path.Combine(folder, "files.index"), new byte[10]);

        SecondarySources.DeleteFolder(folder);

        Assert.IsFalse(Directory.Exists(folder));
    }

    [TestMethod]
    public void DeleteFolderOfAMissingFolderIsNoFailure()
    {
        SecondarySources.DeleteFolder(Path.Combine(this._root, "missing"));
    }

    [TestMethod]
    public void DeleteFolderWaitsForAFileHeldAMoment()
    {
        string folder = this.IndexFolder("0123456789abcdef");
        string file = Path.Combine(folder, "files.index");
        var held = new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        var release = Task.Delay(SecondarySources.DeleteRetryDelay * 2).ContinueWith(_ => held.Dispose());

        SecondarySources.DeleteFolder(folder);
        release.Wait();

        Assert.IsFalse(Directory.Exists(folder));
    }

    private string IndexFolder(string name)
    {
        string folder = Path.Combine(this._root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }
}
