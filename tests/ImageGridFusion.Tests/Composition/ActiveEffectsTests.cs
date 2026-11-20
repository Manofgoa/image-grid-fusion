using ImageGridFusion.Composition;
using ImageGridFusion.Resources;

namespace ImageGridFusion.Tests.Composition;

/// <summary>The effects a strip shows, each target read against its own default (workfiles/20261120-active-effects-visible.md).</summary>
[TestClass]
public sealed class ActiveEffectsTests
{
    /// <summary>A background image's default look for a video with sound: no Background, Fill pressed, muted.</summary>
    private static readonly ImageLook BackgroundDefault =
        ImageLook.None.TurnOff(ImageEffect.Background).WithZoomFit(ZoomFit.Fill).WithVolume(VolumeEffect.Default.WithLevel(0));

    [TestMethod]
    public void UntouchedCellShowsNothing()
    {
        Assert.AreEqual(0, ActiveEffects.Of(ImageLook.None, defaults: null).Count);
    }

    [TestMethod]
    public void CellShowsWhatAPresetSaves()
    {
        var look = ImageLook.None.WithBlur(BlurEffect.Default).TurnOff(ImageEffect.Background).WithZoom(1.5);

        CollectionAssert.AreEqual(LookPreset.Saved(look).ToList(), ActiveEffects.Of(look, defaults: null).ToList());
    }

    [TestMethod]
    public void CellBackgroundTurnedOffShows()
    {
        CollectionAssert.AreEqual(
            new[] { ImageEffect.Background },
            ActiveEffects.Of(ImageLook.None.TurnOff(ImageEffect.Background), defaults: null).ToList());
    }

    [TestMethod]
    public void CellBackgroundForcedOffByTheGridBackgroundDoesNotShow()
    {
        Assert.AreEqual(0, ActiveEffects.Of(ImageLook.None.ForceBackgroundOff(), defaults: null).Count);
    }

    [TestMethod]
    public void ArrivalZoomDoesNotShowAndAWheelZoomDoes()
    {
        Assert.AreEqual(0, ActiveEffects.Of(ImageLook.None.WithArrivalZoomCentered(0.6), defaults: null).Count);
        CollectionAssert.AreEqual(
            new[] { ImageEffect.Zoom },
            ActiveEffects.Of(ImageLook.None.WithArrivalZoomCentered(0.6).WithZoom(0.8), defaults: null).ToList());
    }

    [TestMethod]
    public void LayerDefaultShowsNothing()
    {
        Assert.AreEqual(0, ActiveEffects.Of(Layer.DefaultLook, Layer.DefaultLook).Count);
    }

    [TestMethod]
    public void LayerBackgroundShowsOnlyWhenOn()
    {
        var on = Layer.DefaultLook.WithBackground(BackgroundEffect.Default);
        var offChanged = on.WithBackground(BackgroundEffect.Default.WithOpacity(0.5)).TurnOff(ImageEffect.Background);

        CollectionAssert.AreEqual(new[] { ImageEffect.Background }, ActiveEffects.Of(on, Layer.DefaultLook).ToList());
        Assert.AreEqual(0, ActiveEffects.Of(offChanged, Layer.DefaultLook).Count);
    }

    [TestMethod]
    public void BackgroundImageDefaultShowsNothing()
    {
        Assert.AreEqual(0, ActiveEffects.Of(BackgroundDefault, BackgroundDefault).Count);
    }

    [TestMethod]
    public void BackgroundImageContainOrAHeardVolumeShows()
    {
        CollectionAssert.AreEqual(
            new[] { ImageEffect.Zoom },
            ActiveEffects.Of(BackgroundDefault.WithZoomFit(ZoomFit.Contain), BackgroundDefault).ToList());
        CollectionAssert.AreEqual(
            new[] { ImageEffect.Volume },
            ActiveEffects.Of(BackgroundDefault.WithVolume(VolumeEffect.Default.WithLevel(0.8)), BackgroundDefault).ToList());
        CollectionAssert.AreEqual(
            new[] { ImageEffect.Volume },
            ActiveEffects.Of(BackgroundDefault.TurnOff(ImageEffect.Volume), BackgroundDefault).ToList());
    }

    [TestMethod]
    public void EffectsComeInTheToolbarOrder()
    {
        var look = Layer.DefaultLook.WithVolume(VolumeEffect.Default).WithBlur(BlurEffect.Default).WithZoom(2).WithBackground(BackgroundEffect.Default);

        CollectionAssert.AreEqual(
            new[] { ImageEffect.Background, ImageEffect.Zoom, ImageEffect.Blur, ImageEffect.Volume },
            ActiveEffects.Of(look, Layer.DefaultLook).ToList());
    }

    [TestMethod]
    public void EffectTurnedOffAwayFromItsDefaultIsDescribedOff()
    {
        Assert.AreEqual(
            Texts.Format(Strings.UiDescLine, Strings.UiEffectNameVolume, Strings.UiDescOff),
            ActiveEffects.Describe(BackgroundDefault.TurnOff(ImageEffect.Volume), ImageEffect.Volume));
    }

    [TestMethod]
    public void LayerBackgroundOnIsDescribed()
    {
        string line = ActiveEffects.Describe(Layer.DefaultLook.WithBackground(BackgroundEffect.Default), ImageEffect.Background);

        StringAssert.StartsWith(line, Texts.Format(Strings.UiDescLine, Strings.UiEffectNameBackground, ""));
        Assert.AreNotEqual(Texts.Format(Strings.UiDescLine, Strings.UiEffectNameBackground, Strings.UiDescOffNoFill), line);
    }
}
