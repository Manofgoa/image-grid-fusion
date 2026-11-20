using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.Web;

// The still a GIPHY tile shows first (workfiles/20261120-explorer-progressive-thumbnails.md § Per Kind of Tile).
[TestClass]
public sealed class GiphyTests
{
    private const string Animated = "https://media.giphy.com/a/200w_d.gif";
    private const string Original = "https://media.giphy.com/a/giphy.gif";
    private const string Still = "https://media.giphy.com/a/100w_s.gif";

    [TestMethod]
    public void TheSmallStillIsReadWhenGiphyGivesIt()
    {
        var page = Giphy.Parse(Body($$"""
            "fixed_width_downsampled": { "url": "{{Animated}}" },
            "fixed_width_small_still": { "url": "{{Still}}" },
            "original": { "url": "{{Original}}" }
            """), GiphyKind.Stickers, 0);

        Assert.AreEqual(new Uri(Still), page.Items.Single().Still);
        Assert.AreEqual(new Uri(Animated), page.Items.Single().Preview);
    }

    [TestMethod]
    public void AnItemWithoutStillIsKept()
    {
        var page = Giphy.Parse(Body($$"""
            "fixed_width_downsampled": { "url": "{{Animated}}" },
            "original": { "url": "{{Original}}" }
            """), GiphyKind.Stickers, 0);

        Assert.IsNull(page.Items.Single().Still);
    }

    private static string Body(string images) => $$"""
        { "data": [ { "id": "a", "title": "A", "images": { {{images}} } } ], "pagination": { "total_count": 1 } }
        """;
}
