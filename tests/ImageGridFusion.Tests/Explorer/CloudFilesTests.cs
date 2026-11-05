using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// What tells a cloud placeholder (workfiles/20261105-cloud-placeholders.md § Detection).
[TestClass]
public sealed class CloudFilesTests
{
    // FILE_ATTRIBUTE_UNPINNED: a local file the sync client may free later.
    private const FileAttributes Unpinned = (FileAttributes)0x100000;

    [TestMethod]
    [DataRow(0x400000)]
    [DataRow(0x40000)]
    [DataRow((int)FileAttributes.Offline)]
    public void EachRecallAttributeMakesAPlaceholder(int attribute)
    {
        Assert.IsTrue(CloudFiles.IsPlaceholder(FileAttributes.Archive | (FileAttributes)attribute));
    }

    [TestMethod]
    public void AnOrdinaryFileIsNoPlaceholder()
    {
        Assert.IsFalse(CloudFiles.IsPlaceholder(FileAttributes.Archive | FileAttributes.ReadOnly));
        Assert.IsFalse(CloudFiles.IsPlaceholder(FileAttributes.Normal));
    }

    [TestMethod]
    public void AnUnpinnedFileStillHereIsNoPlaceholder()
    {
        Assert.IsFalse(CloudFiles.IsPlaceholder(FileAttributes.Archive | Unpinned));
    }

    [TestMethod]
    public void AFileOnTheDiskIsNoPlaceholder()
    {
        string path = Path.GetTempFileName();
        try
        {
            Assert.IsFalse(CloudFiles.IsPlaceholder(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void AMissingFileIsNoPlaceholder()
    {
        Assert.IsFalse(CloudFiles.IsPlaceholder(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "gone.png")));
    }
}
