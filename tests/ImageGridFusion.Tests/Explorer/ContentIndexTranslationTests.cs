using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// A word of a query's translation looked for in the content texts, the tags left out
// (workfiles/20261117-french-explorer-search.md § Query Translation).
[TestClass]
public sealed class ContentIndexTranslationTests
{
    private static readonly FileStamp Stamp = new(1, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));

    [TestMethod]
    public void ATranslatedWordIsFoundInTheCaptionAsSeen()
    {
        var contents = Contents(caption: "A man in a suit holding a cake and a bottle of wine.");

        Assert.AreEqual(new ContentHit(ContentGrade.Seen, WordLevel.Whole), contents.HitOf("a.jpg", "wine", translated: true));
    }

    [TestMethod]
    public void ATranslatedWordIsFoundInATextReadAsSure()
    {
        var contents = Contents(read: "CHATEAU MARGAUX GRAND VIN WINE");

        Assert.AreEqual(new ContentHit(ContentGrade.Sure, WordLevel.Whole), contents.HitOf("a.jpg", "wine", translated: true));
    }

    [TestMethod]
    public void TheTagsAreNotReadForATranslatedWord()
    {
        var contents = Contents(tags: "vin wine, bouteille bottle");

        Assert.IsNull(contents.HitOf("a.jpg", "wine", translated: true));
        Assert.AreEqual(new ContentHit(ContentGrade.Seen, WordLevel.Whole), contents.HitOf("a.jpg", "wine"));
    }

    [TestMethod]
    public void TheWordsAroundATranslatedWordAreTheCaptions()
    {
        var contents = Contents(tags: "vin wine", caption: "a bottle of wine on a table");

        var (words, at) = contents.WordsAround("a.jpg", "wine", translated: true)!.Value;

        Assert.AreEqual("wine", words[at]);
        Assert.AreEqual("a bottle of wine on a table", string.Join(' ', words));
    }

    private static ContentIndex Contents(string? read = null, string? tags = null, string? caption = null)
    {
        var contents = new ContentIndex(Path.GetTempPath());
        if (read is not null)
        {
            contents.Set("a.jpg", Stamp, ContentPass.Windows, [new ContentResult(read, [new WordBox(read, new RectangleF(0, 0, 1, 1))])]);
        }

        if (tags is not null)
        {
            contents.Set("a.jpg", Stamp, ContentPass.Vision, [new ContentResult(tags, null)]);
        }

        if (caption is not null)
        {
            contents.Set("a.jpg", Stamp, ContentPass.Caption, [new ContentResult(caption, null)]);
        }

        return contents;
    }
}
