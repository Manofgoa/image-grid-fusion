using System.Drawing;
using ImageGridFusion.UI;

namespace ImageGridFusion.Tests.UI;

// A face's lowest step cut out of its file's thumbnail (workfiles/20261120-explorer-progressive-thumbnails.md § Per Kind of Tile).
[TestClass]
public sealed class FaceCropsTests
{
    [TestMethod]
    public void TheFacesBoxFallsOnTheThumbnailAsOnTheFullImage()
    {
        var face = new RectangleF(0.4f, 0.3f, 0.1f, 0.12f);

        var full = FaceCrops.Crop(face, 2560, 1920);
        var thumbnail = FaceCrops.Crop(face, 256, 192);

        Assert.AreEqual(full.X / 10.0, thumbnail.X, 1.0);
        Assert.AreEqual(full.Y / 10.0, thumbnail.Y, 1.0);
        Assert.AreEqual(full.Width / 10.0, thumbnail.Width, 1.0);
        Assert.AreEqual(full.Height / 10.0, thumbnail.Height, 1.0);
    }
}
