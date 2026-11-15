using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.Web;

// yt-dlp's media named after its title (workfiles/20261107-content-download-improvements.md § File Names).
[TestClass]
public sealed class YtDlpTests
{
    [TestMethod]
    public void TheFileNameCarriesTheTitleThenTheIdThenTheHeight()
    {
        string template = YtDlp.OutputTemplate;
        int title = template.IndexOf("%(title)", StringComparison.Ordinal);
        int id = template.IndexOf("%(id)s", StringComparison.Ordinal);
        int height = template.IndexOf("%(height", StringComparison.Ordinal);
        Assert.IsTrue(title == 0 && id > title && height > id, template);
    }

    // The X account's cookies and the rating (workfiles/20261114-x-account-login.md).
    [TestMethod]
    public void ACookiesFileIsPassedOnlyWhenGiven()
    {
        var url = new Uri("https://x.com/a/status/42");
        string[] with = [.. YtDlp.Arguments(url, null, null, @"C:\temp\cookies.txt")];
        string[] without = [.. YtDlp.Arguments(url, null, null, null)];
        int at = Array.IndexOf(with, "--cookies");
        Assert.IsTrue(at >= 0 && with[at + 1] == @"C:\temp\cookies.txt" && at < Array.IndexOf(with, "--"));
        CollectionAssert.DoesNotContain(without, "--cookies");
    }

    [TestMethod]
    public void TheAgeLimitGivesTheRating()
    {
        Assert.AreEqual(new ContentRating(18), YtDlp.RatingOf("[igf-rating] 18"));
        Assert.IsTrue(YtDlp.RatingOf("[igf-rating] 18")!.Value.IsSensitive);
        Assert.AreEqual(new ContentRating(13), YtDlp.RatingOf("[igf-rating] 13"));
        Assert.IsFalse(YtDlp.RatingOf("[igf-rating] 13")!.Value.IsSensitive);
        Assert.IsNull(YtDlp.RatingOf("[igf-rating] 0"));
        Assert.IsNull(YtDlp.RatingOf("[igf-rating] NA"));
        Assert.IsNull(YtDlp.RatingOf("[download] 18"));
    }

    [TestMethod]
    public void TheRatingIsAskedOfYtDlp()
    {
        string[] arguments = [.. YtDlp.Arguments(new Uri("https://example.com/v"), null, null, null)];
        Assert.IsTrue(arguments.Any(a => a.Contains("%(age_limit)s", StringComparison.Ordinal)));
    }
}
