using System.Drawing;

namespace ImageGridFusion.Composition;

/// <summary>The helper indicators showing a value over a cell (RULES.md § On-Cell Helper Indicators › Shown on Change).</summary>
[Flags]
public enum HelperIndicator
{
    None = 0,

    /// <summary>The zoom badge: the zoom percentage over the cell.</summary>
    Zoom = 1,

    /// <summary>The position readout: the image's offset from its cell's center.</summary>
    Position = 2,

    /// <summary>The blur bars, drawn without their grips.</summary>
    Blur = 4,

    /// <summary>The crop's kept-part edges, drawn without their grips.</summary>
    Crop = 8,
}

/// <summary>
/// What the value indicators of one image show, read in the pixels of the PNG export of the grid as it
/// stands — so a change of the preview's size alone changes none of them. Compared with the values last
/// painted, they say which indicators show (workfiles/20261120-helper-indicators-on-change.md).
/// </summary>
/// <param name="ZoomPercent">The zoom percentage the badge reads, rounded as painted.</param>
/// <param name="Cell">The image's cell's size in the export: a reshaped cell shows its badge, even with a free zoom keeping its percentage.</param>
/// <param name="Offset">The center of the box the image is drawn in, from the cell's center: the position readout.</param>
/// <param name="Blur">The blur's sharp rectangle, <c>null</c> while the blur is off.</param>
/// <param name="Crop">The kept part as drawn in the cell, <c>null</c> while the crop is off.</param>
public sealed record IndicatorValues(int ZoomPercent, Size Cell, Point Offset, Rectangle? Blur, Rectangle? Crop)
{
    /// <summary>
    /// The values of an image drawn in <paramref name="cell"/> of the export: its zoom read through
    /// <paramref name="look"/>, its place through <paramref name="drawnLook"/> — the look it is drawn with —,
    /// <paramref name="shown"/> its size as shown (cropped, then turned).
    /// </summary>
    public static IndicatorValues Of(Rectangle cell, ImageLook look, ImageLook drawnLook, Size shown)
    {
        var drawn = FitCalculator.ComputeTurned(cell, shown, drawnLook.ZoomIn(cell, shown), drawnLook.Focus, drawnLook.FineAngle).Bounds;
        var offset = new Point(
            (int)Math.Round(drawn.X + drawn.Width / 2 - (cell.X + cell.Width / 2.0)),
            (int)Math.Round(drawn.Y + drawn.Height / 2 - (cell.Y + cell.Height / 2.0)));
        Rectangle? crop = drawnLook.Crop is null ? null : Rectangle.Intersect(Rectangle.Round(drawn), cell);
        return new IndicatorValues(
            (int)Math.Round(look.ZoomIn(cell, shown) * 100),
            cell.Size,
            offset,
            drawnLook.Blur?.Area(cell),
            crop);
    }

    /// <summary>
    /// The indicators whose value differs from <paramref name="before"/>: the zoom badge when its percentage
    /// or the cell's size changed; a bar indicator only while its effect is on.
    /// </summary>
    public HelperIndicator ChangedFrom(IndicatorValues before)
    {
        var changed = HelperIndicator.None;
        if (this.ZoomPercent != before.ZoomPercent || this.Cell != before.Cell)
        {
            changed |= HelperIndicator.Zoom;
        }

        if (this.Offset != before.Offset)
        {
            changed |= HelperIndicator.Position;
        }

        if (this.Blur is not null && this.Blur != before.Blur)
        {
            changed |= HelperIndicator.Blur;
        }

        if (this.Crop is not null && this.Crop != before.Crop)
        {
            changed |= HelperIndicator.Crop;
        }

        return changed;
    }
}
