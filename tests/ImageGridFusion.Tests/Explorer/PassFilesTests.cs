using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The files a pass reads, the cloud placeholders left out until read (workfiles/20261105-cloud-placeholders.md § Passes).
[TestClass]
public sealed class PassFilesTests
{
    private static readonly FileStamp Stamp = new(100, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    [TestMethod]
    public void ACloudFileNotReadIsLeftOut()
    {
        var local = Entry("local.png");
        var cloud = Entry("cloud.png", cloud: true);

        var files = PassFiles.Of([local, cloud], imagesOnly: true, _ => false);

        CollectionAssert.AreEqual(new[] { local }, files);
    }

    [TestMethod]
    public void ACloudFileAlreadyReadIsKeptAsDone()
    {
        var freed = Entry("freed.png", cloud: true);

        var files = PassFiles.Of([freed], imagesOnly: true, e => e == freed);

        CollectionAssert.AreEqual(new[] { freed }, files);
    }

    [TestMethod]
    public void EveryOrdinaryFileOfThePassKindIsKept()
    {
        var image = Entry("photo.jpg");
        var pdf = Entry("scan.pdf");
        var text = Entry("notes.txt");

        var images = PassFiles.Of([image, pdf, text], imagesOnly: true, _ => false);
        var all = PassFiles.Of([image, pdf, text], imagesOnly: false, _ => false);

        CollectionAssert.AreEqual(new[] { image, pdf }, images);
        CollectionAssert.AreEqual(new[] { image, pdf, text }, all);
    }

    [TestMethod]
    public void AnEntryNotScannedIsLeftOut()
    {
        var loaded = new IndexEntry("loaded.png", DateTime.MinValue, size: 10);

        Assert.AreEqual(0, PassFiles.Of([loaded], imagesOnly: false, _ => true).Length);
    }

    [TestMethod]
    public void TheCloudFilesAreCounted()
    {
        Assert.AreEqual(2, PassFiles.CloudCount([Entry("a.png", cloud: true), Entry("b.png"), Entry("c.txt", cloud: true)]));
    }

    private static IndexEntry Entry(string relative, bool cloud = false) => new(relative, DateTime.MinValue, Stamp, cloud: cloud);
}
