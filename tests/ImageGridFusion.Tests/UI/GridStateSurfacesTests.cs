using ImageGridFusion.Composition;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;
using ImageGridFusion.UI;

namespace ImageGridFusion.Tests.UI;

/// <summary>
/// The surfaces in a step of the undo history (workfiles/20261106-surface-cascade.md § Composed State and Undo): two steps
/// are equal when their surfaces are, whichever is active; every surface's images are the step's.
/// </summary>
[TestClass]
public sealed class GridStateSurfacesTests
{
    private static readonly PeopleState People = new([], 0, "");
    private static readonly GridBorders Borders = GridBorders.Initial(Color.HotPink, rounded: true);

    private static GlobalState Global(GridLayers? layers = null) => new(
        null, false, 1, SoundFade.Initial, false, Borders, false, SeamFade.Initial, false, VideoCascade.Initial, false, layers ?? GridLayers.Initial, false, GridBackground.Initial, false, null, false);

    private static SurfaceState Surface(SourceImage? image = null, SurfaceDuration? duration = null) => new(
        image is null ? [] : [new CellState(image, image.Look)],
        null,
        Borders,
        false,
        SeamFade.Initial,
        false,
        VideoCascade.Initial,
        false,
        GridLayers.Initial,
        false,
        GridBackground.Initial,
        false,
        duration ?? SurfaceDuration.Initial);

    /// <summary>A step standing on surface <paramref name="active"/> of <paramref name="surfaces"/>.</summary>
    private static GridState Step(IReadOnlyList<SurfaceState> surfaces, int active, bool on = true, GridLayers? layers = null)
    {
        var live = surfaces[active];
        var others = surfaces.Select((s, i) => i == active ? null : s).ToList();
        return new GridState(live.Cells, live.Layout, OutputFormat.Twitter, null, Global(layers), People, new SurfaceDeck(others, active, on, live.Duration));
    }

    [TestMethod]
    public void SwitchingTheActiveSurfaceIsNoStep()
    {
        using var image = new SourceImage(new Bitmap(4, 4), null);
        SurfaceState[] surfaces = [Surface(), Surface(image)];

        Assert.AreEqual(Step(surfaces, 0), Step(surfaces, 1));
    }

    [TestMethod]
    public void ADurationChangedIsAStep()
    {
        using var image = new SourceImage(new Bitmap(4, 4), null);
        var before = Step([Surface(), Surface(image)], 0);
        var after = Step([Surface(), Surface(image, SurfaceDuration.Initial.WithFixed(TimeSpan.FromSeconds(8)))], 0);

        Assert.AreNotEqual(before, after);
        Assert.AreEqual(Strings.UiHistSurfaces, GridHistory.Describe(before, after));
    }

    [TestMethod]
    public void TurningTheEffectOnOrAddingASurfaceIsAStep()
    {
        SurfaceState[] one = [Surface()];

        Assert.AreNotEqual(Step(one, 0, on: false), Step(one, 0, on: true));
        Assert.AreNotEqual(Step(one, 0), Step([Surface(), Surface()], 0));
        Assert.AreEqual(Strings.UiHistSurfaces, GridHistory.Describe(Step(one, 0), Step([Surface(), Surface()], 1)));
    }

    [TestMethod]
    public void EveryWaitingSurfaceImagesAreTheStepImages()
    {
        using var waiting = new SourceImage(new Bitmap(4, 4), null);
        var step = Step([Surface(), Surface(waiting)], 0);

        Assert.IsTrue(step.Holds(waiting));
        Assert.AreSame(waiting, step.SurfaceAt(1).Cells[0].Image);
        Assert.AreEqual(2, step.AllSurfaces.Count);
    }

    [TestMethod]
    public void AStepWithoutSurfacesHoldsOne()
    {
        var step = new GridState([], null, OutputFormat.Twitter, null, Global(), People);

        Assert.AreEqual(1, step.Deck.Count);
        Assert.IsFalse(step.Deck.On);
        Assert.AreEqual(1, step.AllSurfaces.Count);
    }

    [TestMethod]
    public void AWaitingSurfaceKeepsTheLengthReadWhenPutAside()
    {
        using var still = new SourceImage(new Bitmap(4, 4), null);
        var put = new SurfaceState([new CellState(still, still.Look)], null, Borders, false, SeamFade.Initial, false, VideoCascade.Initial, false, GridLayers.Initial, false, GridBackground.Initial, false, SurfaceDuration.Initial, TimeSpan.FromSeconds(7));

        Assert.AreEqual(TimeSpan.FromSeconds(7), put.Length);
        Assert.AreEqual(SurfaceDuration.StillsLength, Surface(still).Length);
        Assert.AreEqual(TimeSpan.FromSeconds(7), put.WithDuration(SurfaceDuration.Initial.WithAuto(true)).Length);
    }

    [TestMethod]
    public void AnOwnLayerSwappedWithAMultiSurfaceOneIsAStep()
    {
        using var own = new SourceImage(new Bitmap(4, 4), null);
        using var shared = new SourceImage(new Bitmap(4, 4), null);
        var place = new LayerPlacement(0.5, 0.5, 0.4, 0);
        var ownLayer = new Layer(own, Layer.DefaultLook, place);
        var sharedLayer = new Layer(shared, Layer.DefaultLook, place) { OnEverySurface = true };

        Assert.AreNotEqual(Step([Surface()], 0, layers: new GridLayers([ownLayer, sharedLayer])), Step([Surface()], 0, layers: new GridLayers([sharedLayer, ownLayer])));
    }

    [TestMethod]
    public void MultiSurfaceLayersAreCarriedApart()
    {
        using var own = new SourceImage(new Bitmap(4, 4), null);
        using var shared = new SourceImage(new Bitmap(4, 4), null);
        var place = new LayerPlacement(0.5, 0.5, 0.4, 0);
        var ownLayer = new Layer(own, Layer.DefaultLook, place);
        var sharedLayer = new Layer(shared, Layer.DefaultLook, place) { OnEverySurface = true };
        var layers = new GridLayers([sharedLayer, ownLayer]);

        CollectionAssert.AreEqual(new[] { ownLayer }, layers.Own.Items.ToArray());
        CollectionAssert.AreEqual(new[] { sharedLayer }, layers.OnEverySurface.ToArray());
        CollectionAssert.AreEqual(new[] { ownLayer, sharedLayer }, GridLayers.Joined(layers.Own, layers.OnEverySurface).Items.ToArray());
        Assert.IsTrue(layers.Own.SameAs(new GridLayers([ownLayer])));

        // The active surface's own layers leave the multi-surface one out; the step carries it apart.
        var step = Step([Surface()], 0, layers: layers);
        Assert.AreEqual(1, step.ActiveSurface.Layers.Count);
        CollectionAssert.AreEqual(new[] { sharedLayer }, step.SharedLayers.ToArray());
    }
}
