namespace ImageGridFusion.Composition;

/// <summary>
/// The auto output format (workfiles/20261207-auto-output-format.md): the canvas ratio — and, for the Format tab's
/// Auto button, the separators of both orientations with it — that shows the most of the images' content, every
/// image keeping its zoom. A cell's loss is the share of its image drawn outside it, weighted by the cell's area;
/// ties — every image whole — go to the fewest bands. Texts and empty cells are left out, as in the free format.
/// </summary>
public static class AutoFormat
{
    // The canvas the candidates are laid out on: its longer side, in pixels. Large enough for the gaps of the
    // borders and the rounding of the cells to weigh nothing.
    private const int ReferenceSide = 4000;

    // What a band costs against a share of content lost: small, so it only breaks the ties of the content shown.
    private const double BandWeight = 0.01;

    // How far the Custom fields' whole numbers may stand from the ratio found (Simplest).
    private const double SimplestTolerance = 0.002;

    // Rounds over the two orientations at one ratio: moving the vertical separators changes the best place of the
    // horizontal ones, and back.
    private const int Rounds = 3;

    /// <summary>
    /// One cell's content as the computation reads it: its size as shown (<see cref="ImageLook.Shown"/>, cropped then
    /// turned) and its look, whose zoom is kept.
    /// </summary>
    public sealed record Content(Size Shown, ImageLook Look);

    /// <summary>
    /// The ratio of the Auto format: between <see cref="OutputFormats.MinFreeRatio"/> and
    /// <see cref="OutputFormats.MaxFreeRatio"/>, the one showing the most of <paramref name="contents"/> — content i in
    /// cell i, <c>null</c> for a content left out — with the separators of <paramref name="layout"/> where they stand,
    /// each image at the zoom it has. <paramref name="cellsOf"/> gives the cells of a layout on a canvas
    /// (<see cref="Compositor.Cells"/>, the borders' gap included). With nothing to weigh, <paramref name="fallback"/>.
    /// </summary>
    public static double Ratio(GridLayout layout, IReadOnlyList<Content?> contents, Func<GridLayout, Size, Rectangle[]> cellsOf, double fallback)
    {
        if (!contents.Any(c => c is { Shown: { Width: > 0, Height: > 0 } }))
        {
            return fallback;
        }

        return BestRatio(ratio => Cost(layout, ratio, contents, cellsOf, refitsArrival: false));
    }

    /// <summary>
    /// The Auto button's result: the ratio and the separators — both orientations, each within its range — searched
    /// together for the most of <paramref name="contents"/> shown. An image still on its arrival zoom
    /// (<see cref="ImageLook.ZoomOnArrival"/>) is judged shown whole in its new cell, as the button shows it; every
    /// other image keeps its zoom. With nothing to weigh, <paramref name="fallback"/> and the layout as it is.
    /// </summary>
    public static (double Ratio, GridLayout Layout) Fitted(GridLayout layout, IReadOnlyList<Content?> contents, Func<GridLayout, Size, Rectangle[]> cellsOf, double fallback)
    {
        if (!contents.Any(c => c is { Shown: { Width: > 0, Height: > 0 } }))
        {
            return (fallback, layout);
        }

        double CostOf(GridLayout candidate, double ratio) => Cost(candidate, ratio, contents, cellsOf, refitsArrival: true);

        // Each ratio is judged with the separators at their best for it: searched one after the other, the ratio
        // first, the separators would stay where a ratio fitted to them holds them (a saddle, not the best).
        GridLayout FittedAt(double ratio)
        {
            var fitted = layout;
            for (int round = 0; round < Rounds; round++)
            {
                var before = fitted;
                foreach (bool vertical in new[] { true, false })
                {
                    fitted = LayoutAutoSize.Fitted(fitted, vertical, candidate => CostOf(candidate, ratio));
                }

                if (fitted.SameAs(before))
                {
                    break;
                }
            }

            return fitted;
        }

        double best = BestRatio(r => CostOf(FittedAt(r), r));
        return (best, FittedAt(best));
    }

    /// <summary>
    /// What a candidate loses, over the canvas's area: per cell, the share of its image drawn outside it times the
    /// cell's area, plus the cell's area the image leaves empty times <see cref="BandWeight"/>.
    /// </summary>
    internal static double Cost(GridLayout layout, double ratio, IReadOnlyList<Content?> contents, Func<GridLayout, Size, Rectangle[]> cellsOf, bool refitsArrival)
    {
        var canvas = ratio >= 1
            ? new Size(ReferenceSide, Math.Max(1, (int)Math.Round(ReferenceSide / ratio)))
            : new Size(Math.Max(1, (int)Math.Round(ReferenceSide * ratio)), ReferenceSide);
        var cells = cellsOf(layout, canvas);
        double lost = 0, bands = 0;
        for (int i = 0; i < cells.Length && i < contents.Count; i++)
        {
            if (contents[i] is not { Shown: { Width: > 0, Height: > 0 } shown } content || cells[i].Width <= 0 || cells[i].Height <= 0)
            {
                continue;
            }

            var cell = cells[i];
            double zoom = refitsArrival && content.Look.ZoomOnArrival
                ? FitCalculator.FitZoom(cell, shown, ZoomFit.Contain)
                : content.Look.ZoomIn(cell, shown);
            double scale = FitCalculator.Scale(cell.Width, cell.Height, shown) * zoom;
            double drawnWidth = shown.Width * scale, drawnHeight = shown.Height * scale;
            double covered = Math.Min(drawnWidth, cell.Width) * Math.Min(drawnHeight, cell.Height);
            double area = (double)cell.Width * cell.Height;
            lost += area * (1 - (covered / (drawnWidth * drawnHeight)));
            bands += area - covered;
        }

        double canvasArea = (double)canvas.Width * canvas.Height;
        return (lost + (BandWeight * bands)) / canvasArea;
    }

    /// <summary>
    /// <paramref name="ratio"/> as the Custom format's fields hold it: the two smallest whole numbers within 0.2 % of it —
    /// <c>25:12</c> rather than <c>2083:1000</c> — else the closest with a height up to 1000.
    /// </summary>
    public static Size Simplest(double ratio)
    {
        var best = new Size(Math.Max(1, (int)Math.Round(ratio * 1000)), 1000);
        double bestError = double.MaxValue;
        for (int height = 1; height <= 1000; height++)
        {
            int width = Math.Max(1, (int)Math.Round(ratio * height));
            double error = Math.Abs((width / (double)height / ratio) - 1);
            if (error <= SimplestTolerance)
            {
                return new Size(width, height);
            }

            if (error < bestError)
            {
                bestError = error;
                best = new Size(width, height);
            }
        }

        return best;
    }

    /// <summary>The ratio within the free format's bounds where <paramref name="cost"/> is lowest, searched on a log scale.</summary>
    private static double BestRatio(Func<double, double> cost) =>
        Math.Exp(LayoutAutoSize.Best(log => cost(Math.Exp(log)), Math.Log(OutputFormats.MinFreeRatio), Math.Log(OutputFormats.MaxFreeRatio)));
}
