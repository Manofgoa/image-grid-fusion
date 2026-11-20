namespace ImageGridFusion.Composition;

/// <summary>
/// The transport's <b>All surfaces</b> checkbox: whether the preview plays the surfaces one after the other rather than the
/// active one alone (workfiles/20261120-surface-cascade-full-preview.md § The Checkbox).
/// </summary>
public static class SurfaceSequence
{
    /// <summary>
    /// The checkbox once the surfaces went from <paramref name="before"/> to <paramref name="after"/>: checked again each time
    /// they go from one to two or more, unchecked back at one, the user's choice kept otherwise.
    /// </summary>
    public static bool AfterCount(bool sequence, int before, int after) =>
        after <= 1 ? false
        : before <= 1 ? true
        : sequence;
}
