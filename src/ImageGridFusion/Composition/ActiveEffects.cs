using ImageGridFusion.Resources;

namespace ImageGridFusion.Composition;

/// <summary>An effect an effects strip shows: on, or off — its icon then struck through.</summary>
public readonly record struct ActiveEffect(ImageEffect Effect, bool On);

/// <summary>
/// The effects a target's look shows in its effects strip over the preview — every effect on, and the effects off away
/// from their default (workfiles/20261120-active-effects-visible.md § Which Effects Show): one definition for a cell, a
/// layer and the Grid background's image, each read against its own default look.
/// </summary>
public static class ActiveEffects
{
    /// <summary>
    /// The effects <paramref name="look"/> shows, in the toolbar's order, read against <paramref name="defaults"/> —
    /// <c>null</c> for a cell's, <see cref="ImageLook.None"/>. <b>On</b>: every effect on, at its default settings too
    /// (Iteration 8). <b>Off</b>: off while its default is on (a cell's Background turned off by the user, never by the
    /// Grid background), or keeping settings that differ from the default's, so it can be turned on again (Iteration 7).
    /// </summary>
    public static IReadOnlyList<ActiveEffect> Of(ImageLook look, ImageLook? defaults)
    {
        var baseline = defaults ?? ImageLook.None;
        var shown = new List<ActiveEffect>();
        foreach (var effect in Enum.GetValues<ImageEffect>())
        {
            if (look.IsActive(effect))
            {
                shown.Add(new ActiveEffect(effect, On: true));
                continue;
            }

            bool defaultOn = baseline.IsActive(effect) && !(effect == ImageEffect.Background && look.BackgroundForced);
            if (defaultOn || !Equals(State(look.TurnOn(effect), effect), State(baseline.TurnOn(effect), effect)))
            {
                shown.Add(new ActiveEffect(effect, On: false));
            }
        }

        return shown;
    }

    /// <summary>
    /// The tooltip of <paramref name="effect"/>'s icon, <c>Crop — 16:9</c>: its line as an effect preset describes it, the
    /// Background read as the user left it; an effect off reads the settings it keeps, marked off.
    /// </summary>
    public static string Describe(ImageLook look, ImageEffect effect) =>
        look.IsActive(effect)
            ? LookPreset.Line(look.UnforcedBackground(), effect)
            : Texts.Format(Strings.UiEffectsStripOff, LookPreset.Line(look.TurnOn(effect), effect));

    /// <summary>An effect's state compared with the default's: nothing while it is off, its settings while it is on.</summary>
    private static object? State(ImageLook look, ImageEffect effect) => !look.IsActive(effect) ? null : effect switch
    {
        ImageEffect.Background => look.Background,
        ImageEffect.Crop => look.Crop,
        ImageEffect.Cutout => look.Cutout,
        ImageEffect.Upscale => look.Upscale,
        ImageEffect.Zoom => (look.Zoom, look.ZoomFit, look.Focus),
        ImageEffect.Animations => look.Motion,
        ImageEffect.Rotate => (look.Rotation, look.FineAngle),
        ImageEffect.Flip => (look.FlipX, look.FlipY),
        ImageEffect.Frames => look.Frames,
        ImageEffect.Colors => look.Colors,
        ImageEffect.Blur => look.Blur,
        ImageEffect.Volume => look.Volume,
        _ => true,
    };
}
