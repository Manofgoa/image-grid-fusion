using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The file explorer's history of places (workfiles/20261120-explorer-back-navigation.md § History).
[TestClass]
public sealed class ExplorerHistoryTests
{
    // A place: its identity, the search typed in it, the tile selected when it was left.
    private sealed record Place(string Id, string Search = "", string? Selected = null);

    private static ExplorerHistory<Place> New(int capacity = ExplorerHistory.DefaultCapacity) =>
        new((a, b) => a.Id == b.Id, capacity);

    [TestMethod]
    public void BackAndForwardWalkThePlacesShown()
    {
        var history = New();
        history.Push(new Place("a"));
        history.Push(new Place("b"));
        history.Push(new Place("c"));

        Assert.AreEqual("b", history.Back()?.Id);
        Assert.AreEqual("a", history.Back()?.Id);
        Assert.AreEqual("b", history.Forward()?.Id);
        Assert.AreEqual("b", history.Current?.Id);
    }

    [TestMethod]
    public void APushAfterBackDropsTheForwardSteps()
    {
        var history = New();
        history.Push(new Place("a"));
        history.Push(new Place("b"));
        history.Push(new Place("c"));
        history.Back();
        history.Back();

        history.Push(new Place("d"));

        Assert.IsFalse(history.CanGoForward);
        Assert.AreEqual(2, history.Count);
        Assert.AreEqual("a", history.Back()?.Id);
    }

    [TestMethod]
    public void BackAndForwardAtTheEndsDoNothing()
    {
        var history = New();
        Assert.IsFalse(history.CanGoBack);
        Assert.IsFalse(history.CanGoForward);
        Assert.IsNull(history.Back());
        Assert.IsNull(history.Forward());

        history.Push(new Place("a"));
        Assert.IsFalse(history.CanGoBack);
        Assert.IsNull(history.Back());
        Assert.IsNull(history.Forward());
        Assert.AreEqual("a", history.Current?.Id);

        history.Push(new Place("b"));
        Assert.IsTrue(history.CanGoBack);
        Assert.IsFalse(history.CanGoForward);
        history.Back();
        Assert.IsTrue(history.CanGoForward);
    }

    [TestMethod]
    public void PushingTheCurrentPlaceAddsNoStep()
    {
        var history = New();
        history.Push(new Place("a"));
        history.Push(new Place("a", Search: "cat"));

        Assert.AreEqual(1, history.Count);
        Assert.AreEqual("cat", history.Current?.Search);
    }

    [TestMethod]
    public void TheCapKeepsTheNewestPlaces()
    {
        var history = New();
        for (int i = 0; i < 60; i++)
        {
            history.Push(new Place(i.ToString()));
        }

        Assert.AreEqual(ExplorerHistory.DefaultCapacity, history.Count);
        Assert.AreEqual("59", history.Current?.Id);
        Place? oldest = null;
        while (history.Back() is { } place)
        {
            oldest = place;
        }

        Assert.AreEqual("10", oldest?.Id);
    }

    [TestMethod]
    public void UpdatingTheCurrentPlaceAddsNoStepAndIsGivenBack()
    {
        var history = New();
        history.Push(new Place("a"));
        history.Push(new Place("b"));
        history.Replace(new Place("b", Search: "dog"));

        Assert.AreEqual(2, history.Count);
        history.Back();
        Assert.AreEqual("dog", history.Forward()?.Search);
    }

    [TestMethod]
    public void APlaceLeftKeepsItsSelectionForBack()
    {
        var history = New();
        history.Push(new Place("a"));
        history.Replace(history.Current! with { Selected = "photo.jpg" });
        history.Push(new Place("b"));

        Assert.AreEqual("photo.jpg", history.Back()?.Selected);
    }

    [TestMethod]
    public void MapChangesEveryPlaceKept()
    {
        var history = New();
        history.Push(new Place("a", Search: "x"));
        history.Push(new Place("b", Search: "y"));

        history.Map(place => place with { Search = "" });

        Assert.AreEqual("", history.Current?.Search);
        Assert.AreEqual("", history.Back()?.Search);
    }
}
