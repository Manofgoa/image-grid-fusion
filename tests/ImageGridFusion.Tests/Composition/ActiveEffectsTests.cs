using ImageGridFusion.Composition;
using ImageGridFusion.Resources;

namespace ImageGridFusion.Tests.Composition;

/// <summary>
/// The effects a strip shows — every effect on, and the effects off away from their target's default, struck through
/// (workfiles/20261120-active-effects-visible.md, Iterations 7 and 8).
/// </summary>
[TestClass]
public sealed class ActiveEffectsTests
{
    /// <summary>A background image's default look for a video with sound: no Background, Fill pressed, muted.</summary>
    private static readonly ImageLook BackgroundDefault =
        ImageLook.None.TurnOff(ImageEffect.Background).WithZoomFit(ZoomFit.Fill).WithVolume(VolumeEffect.Default.WithLevel(0));

    private static readonly BlurEffect TunedBlur = BlurEffect.Default.WithIntensity(0.9);

    private static ActiveEffect On(ImageEffect effect) => new(effect, On: true);

    private static ActiveEffect Off(ImageEffect effect) => new(effect, On: false);

    private static void AssertShows(ImageLook look, ImageLook? defaults, params ActiveEffect[] expected) =>
        CollectionAssert.AreEqual(expected, ActiveEffects.Of(look, defaults).ToList());

    [TestMethod]
    public void UntouchedCellShowsItsBackgroundOn()
    {
        AssertShows(ImageLook.None, defaults: null, On(ImageEffect.Background));
    }

    [TestMethod]
    public void EveryEffectOnShowsAtItsDefaultsToo()
    {
        AssertShows(ImageLook.None.WithBlur(BlurEffect.Default), defaults: null, On(ImageEffect.Background), On(ImageEffect.Blur));
    }

    [TestMethod]
    public void ArrivalZoomShowsOn()
    {
        AssertShows(ImageLook.None.WithArrivalZoomCentered(0.6), defaults: null, On(ImageEffect.Background), On(ImageEffect.Zoom));
    }

    [TestMethod]
    public void CellBackgroundTurnedOffShowsOff()
    {
        AssertShows(ImageLook.None.TurnOff(ImageEffect.Background), defaults: null, Off(ImageEffect.Background));
    }

    [TestMethod]
    public void CellBackgroundForcedOffShowsNothingUnlessItKeepsSettings()
    {
        AssertShows(ImageLook.None.ForceBackgroundOff(), defaults: null);
        AssertShows(
            ImageLook.None.WithBackground(BackgroundEffect.Default.WithOpacity(0.5)).ForceBackgroundOff(),
            defaults: null,
            Off(ImageEffect.Background));
    }

    [TestMethod]
    public void EffectTurnedOffWithItsSettingsShowsOff()
    {
        AssertShows(ImageLook.None.WithBlur(TunedBlur).TurnOff(ImageEffect.Blur), defaults: null, On(ImageEffect.Background), Off(ImageEffect.Blur));
    }

    [TestMethod]
    public void EffectTurnedOffAtItsDefaultsShowsNothing()
    {
        AssertShows(ImageLook.None.WithBlur(BlurEffect.Default).TurnOff(ImageEffect.Blur), defaults: null, On(ImageEffect.Background));
    }

    [TestMethod]
    public void LayerDefaultShowsNothing()
    {
        AssertShows(Layer.DefaultLook, Layer.DefaultLook);
    }

    [TestMethod]
    public void LayerBackgroundShowsOnWhenOnAndOffWhenItKeepsSettings()
    {
        var on = Layer.DefaultLook.WithBackground(BackgroundEffect.Default);
        var offTuned = on.WithBackground(BackgroundEffect.Default.WithOpacity(0.5)).TurnOff(ImageEffect.Background);

        AssertShows(on, Layer.DefaultLook, On(ImageEffect.Background));
        AssertShows(offTuned, Layer.DefaultLook, Off(ImageEffect.Background));
    }

    [TestMethod]
    public void BackgroundImageDefaultShowsItsEffectsOn()
    {
        AssertShows(BackgroundDefault, BackgroundDefault, On(ImageEffect.Zoom), On(ImageEffect.Volume));
    }

    [TestMethod]
    public void BackgroundImageVolumeTurnedOffShowsOff()
    {
        AssertShows(BackgroundDefault.TurnOff(ImageEffect.Volume), BackgroundDefault, On(ImageEffect.Zoom), Off(ImageEffect.Volume));
    }

    [TestMethod]
    public void EffectsComeInTheToolbarOrder()
    {
        var look = Layer.DefaultLook.WithVolume(VolumeEffect.Default).WithBlur(TunedBlur).TurnOff(ImageEffect.Blur).WithZoom(2).WithBackground(BackgroundEffect.Default);

        AssertShows(look, Layer.DefaultLook, On(ImageEffect.Background), On(ImageEffect.Zoom), Off(ImageEffect.Blur), On(ImageEffect.Volume));
    }

    [TestMethod]
    public void EffectOffIsDescribedWithItsKeptSettingsMarkedOff()
    {
        var look = ImageLook.None.WithBlur(TunedBlur).TurnOff(ImageEffect.Blur);

        Assert.AreEqual(
            Texts.Format(Strings.UiEffectsStripOff, LookPreset.Line(look.TurnOn(ImageEffect.Blur), ImageEffect.Blur)),
            ActiveEffects.Describe(look, ImageEffect.Blur));
    }

    [TestMethod]
    public void EffectOnIsDescribedAsAPresetLine()
    {
        var look = ImageLook.None.WithBlur(TunedBlur);

        Assert.AreEqual(LookPreset.Line(look, ImageEffect.Blur), ActiveEffects.Describe(look, ImageEffect.Blur));
    }
}
