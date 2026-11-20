namespace ImageGridFusion.Composition;

/// <summary>
/// The effects a target's look carries away from its default state — what its effects strip shows over the preview
/// (workfiles/20261120-active-effects-visible.md § Which Effects Show): one definition for a cell, a layer and the Grid
/// background's image, each read against its own default look.
/// </summary>
public static class ActiveEffects
{
    /// <summary>
    /// The effects of <paramref name="look"/> that differ from <paramref name="defaults"/>, in the toolbar's order. For a
    /// cell (<paramref name="defaults"/> <c>null</c>), exactly what an effect preset saves (<see cref="LookPreset.Saved"/>):
    /// the Background when it differs from its default, never turned off by the Grid background, and the Zoom once changed
    /// since the image arrived. For another target, an effect whose state — its settings while on, nothing while off —
    /// differs from the default's: a Background off by default shows only when on, whatever its kept settings.
    /// </summary>
    public static IReadOnlyList<ImageEffect> Of(ImageLook look, ImageLook? defaults) =>
        defaults is null
            ? LookPreset.Saved(look)
            : Enum.GetValues<ImageEffect>().Where(effect => !Equals(State(look, effect), State(defaults, effect))).ToList();

    /// <summary>
    /// The tooltip of <paramref name="effect"/>'s icon, <c>Crop — 16:9</c>: its line as an effect preset describes it,
    /// the Background read as the user left it.
    /// </summary>
    public static string Describe(ImageLook look, ImageEffect effect) => LookPreset.Line(look.UnforcedBackground(), effect);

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
