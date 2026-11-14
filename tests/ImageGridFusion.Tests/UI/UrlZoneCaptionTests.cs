using System.Drawing;
using System.Globalization;
using ImageGridFusion.UI;
using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.UI;

// The URL zone's caption of a ready media (workfiles/20261107-content-download-improvements.md § Media Information).
[TestClass]
public sealed class UrlZoneCaptionTests
{
    private const long TwelvePointFourMegabytes = 13_002_342;

    [TestInitialize]
    public void UseEnglish() => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

    [TestMethod]
    public void TheDetailsAreTheSizeTheDimensionsAndTheDuration()
    {
        Assert.AreEqual("12.4 MB · 1920×1080 · 3:33", UrlCaption.Details(TwelvePointFourMegabytes, new Size(1920, 1080), TimeSpan.FromSeconds(213)));
    }

    [TestMethod]
    public void AnUnknownPartIsLeftOut()
    {
        Assert.AreEqual("12.4 MB", UrlCaption.Details(TwelvePointFourMegabytes, null, null));
        Assert.AreEqual("12.4 MB · 640×480", UrlCaption.Details(TwelvePointFourMegabytes, new Size(640, 480), TimeSpan.Zero));
        Assert.AreEqual("12.4 MB · 0:04", UrlCaption.Details(TwelvePointFourMegabytes, Size.Empty, TimeSpan.FromSeconds(4)));
    }

    [TestMethod]
    public void ADurationIsWrittenAsAPlayerDoes()
    {
        Assert.AreEqual("0:04", UrlCaption.Duration(TimeSpan.FromSeconds(4)));
        Assert.AreEqual("3:33", UrlCaption.Duration(TimeSpan.FromSeconds(213)));
        Assert.AreEqual("1:02:05", UrlCaption.Duration(TimeSpan.FromSeconds(3725)));
        Assert.AreEqual("0.8 s", UrlCaption.Duration(TimeSpan.FromSeconds(0.8)));
    }

    [TestMethod]
    public void TheNameIsCutTheDetailsNever()
    {
        static string Compose(string name) => $"{name} · 12.4 MB";
        static int Width(string text) => text.Length;

        Assert.AreEqual("A long title · 12.4 MB", UrlCaption.Fit("A long title", Compose, Width, 100));
        string fitted = UrlCaption.Fit("A long title", Compose, Width, 16);
        Assert.AreEqual("A lon… · 12.4 MB", fitted);
        Assert.AreEqual("… · 12.4 MB", UrlCaption.Fit("A long title", Compose, Width, 3));
    }

    // Its second line: the rating, the X account (workfiles/20261114-x-account-login.md § URL Zone Caption).
    [TestMethod]
    public void TheSecondLineIsTheRatingThenTheAccountItsTooltipInFull()
    {
        Assert.AreEqual(
            ("🔞 Sensitive · 🔐 Via X account", "Sensitive content\nDownloaded with your X account — not available anonymously"),
            UrlCaption.Origin(ContentRating.SensitiveContent, withAccount: true));
        Assert.AreEqual(("🔞 Sensitive", "Sensitive content"), UrlCaption.Origin(new ContentRating(21), withAccount: false));
        Assert.AreEqual(("🔐 Via X account", "Downloaded with your X account — not available anonymously"), UrlCaption.Origin(null, withAccount: true));
    }

    [TestMethod]
    public void AnAgeUnderEighteenIsSaidAsItsAge()
    {
        Assert.AreEqual(("🔞 13+", "Rated for ages 13 and over"), UrlCaption.Origin(new ContentRating(13), withAccount: false));
    }

    [TestMethod]
    public void NeitherRatingNorAccountGivesNoSecondLine()
    {
        Assert.IsNull(UrlCaption.Origin(null, withAccount: false));
    }

    [TestMethod]
    public void WithASecondLineTheNameIsStillCutFirst()
    {
        static string Compose(string name) => $"{name} · 12.4 MB\n🔞 Sensitive";
        static int Width(string text) => text.Split('\n').Max(line => line.Length);

        Assert.AreEqual("A lon… · 12.4 MB\n🔞 Sensitive", UrlCaption.Fit("A long title", Compose, Width, 16));
    }
}
