using System.Text.Json.Nodes;
using ImageGridFusion.UI;
using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.Web;

// Save to <folder> (workfiles/20261121-save-to-default-folder.md): the kinds, their folders in the settings, the free name.
[TestClass]
public sealed class DownloadKindTests
{
    private static readonly string[] GiphyFolders = [@"C:\Temp\ImageGridFusion\giphy", @"C:\App\giphy-favorites"];

    [TestMethod]
    public void AVideoInAGiphyFolderIsAGifVideo()
    {
        Assert.AreEqual(DownloadKind.GifVideo, DownloadKinds.Of(@"C:\Temp\ImageGridFusion\giphy\dance-giphy-abc.mp4", GiphyFolders));
        Assert.AreEqual(DownloadKind.GifVideo, DownloadKinds.Of(@"c:\app\GIPHY-FAVORITES\dance-giphy-abc.MP4", GiphyFolders));
    }

    [TestMethod]
    public void AVideoElsewhereIsAVideo()
    {
        Assert.AreEqual(DownloadKind.Video, DownloadKinds.Of(@"C:\Temp\ImageGridFusion\url-downloads\clip-720p.mp4", GiphyFolders));
        Assert.AreEqual(DownloadKind.Video, DownloadKinds.Of(@"C:\Temp\ImageGridFusion\giphy\sub\clip.WEBM", GiphyFolders));
    }

    [TestMethod]
    public void AGifIsAnAnimatedGifWhereverItIs()
    {
        Assert.AreEqual(DownloadKind.AnimatedGif, DownloadKinds.Of(@"C:\App\giphy-favorites\sticker.gif", GiphyFolders));
        Assert.AreEqual(DownloadKind.AnimatedGif, DownloadKinds.Of(@"C:\Temp\ImageGridFusion\url-downloads\meme.GIF", GiphyFolders));
    }

    [TestMethod]
    public void StillsAndAudioHaveTheirKinds()
    {
        Assert.AreEqual(DownloadKind.Image, DownloadKinds.Of(@"C:\d\photo.JPG", GiphyFolders));
        Assert.AreEqual(DownloadKind.Image, DownloadKinds.Of(@"C:\d\photo.webp", GiphyFolders));
        Assert.AreEqual(DownloadKind.Audio, DownloadKinds.Of(@"C:\d\song.mp3", GiphyFolders));
        Assert.AreEqual(DownloadKind.Audio, DownloadKinds.Of(@"C:\d\song.OPUS", GiphyFolders));
    }

    [TestMethod]
    public void AnyOtherFileHasNoKind()
    {
        Assert.AreEqual(DownloadKind.None, DownloadKinds.Of(@"C:\d\doc.pdf", GiphyFolders));
        Assert.AreEqual(DownloadKind.None, DownloadKinds.Of(@"C:\d\notes.txt", GiphyFolders));
        Assert.AreEqual(DownloadKind.None, DownloadKinds.Of(@"C:\d\noextension", GiphyFolders));
    }

    [TestMethod]
    public void AFreeNameIsKept()
    {
        Assert.AreEqual(@"D:\Videos\clip.mp4", DownloadKinds.FreePath(@"D:\Videos", "clip.mp4", _ => false));
    }

    [TestMethod]
    public void ATakenNameIsNumbered()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"D:\Videos\clip.mp4", @"D:\Videos\clip (2).mp4" };
        Assert.AreEqual(@"D:\Videos\clip (3).mp4", DownloadKinds.FreePath(@"D:\Videos", "clip.mp4", taken.Contains));
    }

    [TestMethod]
    public void AFolderWrittenIsReadBack()
    {
        var folders = AppSettings.WithDownloadFolder(null, DownloadKind.Video, @"D:\Videos");
        folders = AppSettings.WithDownloadFolder(folders, DownloadKind.Audio, @"D:\Music");
        Assert.AreEqual(@"D:\Videos", AppSettings.DownloadFolderIn(folders, DownloadKind.Video));
        Assert.AreEqual(@"D:\Music", AppSettings.DownloadFolderIn(folders, DownloadKind.Audio));
        Assert.IsNull(AppSettings.DownloadFolderIn(folders, DownloadKind.Image));
    }

    [TestMethod]
    public void AFolderForgottenIsUnset()
    {
        var folders = AppSettings.WithDownloadFolder(null, DownloadKind.Video, @"D:\Videos");
        var forgotten = AppSettings.WithDownloadFolder(folders, DownloadKind.Video, null);
        Assert.IsNull(AppSettings.DownloadFolderIn(forgotten, DownloadKind.Video));
        Assert.AreEqual(@"D:\Videos", AppSettings.DownloadFolderIn(folders, DownloadKind.Video), "the object given is never changed");
    }

    [TestMethod]
    public void ABlankOrForeignValueIsUnset()
    {
        var folders = new JsonObject { ["Video"] = " ", ["Image"] = 42 };
        Assert.IsNull(AppSettings.DownloadFolderIn(folders, DownloadKind.Video));
        Assert.IsNull(AppSettings.DownloadFolderIn(folders, DownloadKind.Image));
        Assert.IsNull(AppSettings.DownloadFolderIn(JsonValue.Create("x"), DownloadKind.Video));
    }
}
