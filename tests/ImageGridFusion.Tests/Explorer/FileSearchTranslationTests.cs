using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// A query's translation searched as a second query, merged with the typed one
// (workfiles/20261117-french-explorer-search.md § Query Translation).
[TestClass]
public sealed class FileSearchTranslationTests
{
    private static readonly FileStamp Stamp = new(1, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));

    [TestMethod]
    public void AFileFoundByTheTranslationAloneIsRankedAsTheEnglishQuery()
    {
        var wine = Entry("party.jpg");
        var contents = Captions((wine, "a bottle of wine"));
        string[] typed = ["vin"];

        var found = Search([wine], typed, contents, ["wine"]);
        var english = FileSearch.Search([wine], ["wine"], (e, w) => contents.HitOf(e.RelativePath, w), true, FileOrder.Newest);

        Assert.AreEqual(1, found.Count);
        Assert.AreEqual("wine", found[0].ContentWord);
        Assert.AreEqual(english[0].Tier, found[0].Tier);
        Assert.IsFalse(FileSearch.IsPathTier(found[0].Tier, typed.Length));
    }

    [TestMethod]
    public void AFileFoundBothWaysKeepsItsBetterRank()
    {
        var named = Entry("vin rouge.jpg");
        var other = Entry("party.jpg");
        var contents = Captions((named, "a glass of wine"), (other, "a bottle of wine"));

        var found = Search([other, named], ["vin"], contents, ["wine"]);

        Assert.AreEqual(2, found.Count);
        Assert.AreSame(named, found[0].Entry, "Its name holds the typed word: a path match first");
        Assert.IsNull(found[0].ContentWord);
        Assert.AreSame(other, found[1].Entry);
    }

    [TestMethod]
    public void EveryEnglishWordMustBeFound()
    {
        var white = Entry("a.jpg");
        var red = Entry("b.jpg");
        var contents = Captions((white, "a glass of white wine"), (red, "a glass of red wine"));

        var found = Search([white, red], ["vin", "rouge"], contents, ["red", "wine"]);

        Assert.AreEqual(1, found.Count);
        Assert.AreSame(red, found[0].Entry);
    }

    [TestMethod]
    public void ATranslationEqualToTheQueryAddsNothing()
    {
        Assert.IsNull(FileSearch.TranslatedWords("Macron", ["macron"]));
        Assert.IsNull(FileSearch.TranslatedWords("…", ["vin"]));
        CollectionAssert.AreEqual(new[] { "birthday", "cake" }, FileSearch.TranslatedWords("Birthday cake.", ["gateau", "d'anniversaire"]));
        CollectionAssert.AreEqual(new[] { "cat's", "toy" }, FileSearch.TranslatedWords("cat's toy", ["jouet"]));
    }

    [TestMethod]
    public void AnEnglishPluralFindsTheSingular()
    {
        var wine = Entry("party.jpg");
        var contents = Captions((wine, "a bottle of wine"));

        var found = Search([wine], ["vins"], contents, ["wines"]);
        var typed = FileSearch.Search([wine], ["wines"], (e, w) => contents.HitOf(e.RelativePath, w), true, FileOrder.Newest);

        Assert.AreEqual(1, found.Count);
        Assert.AreEqual("wine", found[0].ContentWord);
        Assert.AreEqual(0, typed.Count, "A typed plural is looked for as typed");
        CollectionAssert.AreEqual(new[] { "glass" }, FileSearch.FormsOf("glass"));
        CollectionAssert.AreEqual(new[] { "is" }, FileSearch.FormsOf("is"));
    }

    private static IReadOnlyList<SearchMatch> Search(IndexEntry[] entries, string[] typed, ContentIndex contents, string[] english)
    {
        var found = FileSearch.Search(entries, typed, (e, w) => contents.HitOf(e.RelativePath, w), true, FileOrder.Newest);
        return FileSearch.WithTranslation(found, typed.Length, entries, english, (e, w) => contents.HitOf(e.RelativePath, w, translated: true), FileOrder.Newest);
    }

    private static IndexEntry Entry(string name) => new(name, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));

    private static ContentIndex Captions(params (IndexEntry Entry, string Caption)[] captions)
    {
        var contents = new ContentIndex(Path.GetTempPath());
        foreach (var (entry, caption) in captions)
        {
            contents.Set(entry.RelativePath, Stamp, ContentPass.Caption, [new ContentResult(caption, null)]);
        }

        return contents;
    }
}
