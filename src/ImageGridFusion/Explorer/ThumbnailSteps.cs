namespace ImageGridFusion.Explorer;

/// <summary>
/// The steps a tile's thumbnail climbs before it is sharp — fractions of the size it is drawn at, chosen
/// among a few logical values, 100 % always last — and how many workers load them. See
/// workfiles/20261120-explorer-progressive-thumbnails.md § Steps.
/// </summary>
internal static class ThumbnailSteps
{
    /// <summary>The steps below 100 % the user may pick, in percent of the tile's size.</summary>
    public static readonly int[] Choices = [5, 10, 25, 33, 50];

    /// <summary>The steps in use when nothing was saved: 10 → 25 → 50, then 100 %.</summary>
    public static readonly int[] Default = [10, 25, 50];

    /// <summary>The last step, always in the ladder: the tile's own size.</summary>
    public const int Full = 100;

    /// <summary>The smallest side a step is asked at, in pixels: below it a thumbnail tells nothing.</summary>
    public const int MinSide = 32;

    public const int MinWorkers = 1;
    public const int MaxWorkers = 8;
    public const int DefaultWorkers = 4;

    /// <summary>
    /// The steps below 100 % from a saved list: its values among <see cref="Choices"/>, each once, ascending;
    /// <see cref="Default"/> when nothing was saved. An unknown value is ignored; an empty list means 100 % alone.
    /// </summary>
    public static int[] Normalize(IEnumerable<int>? percents) =>
        percents is null ? [.. Default] : [.. percents.Where(Choices.Contains).Distinct().Order()];

    /// <summary>The workers' count from a saved value: clamped to <see cref="MinWorkers"/>–<see cref="MaxWorkers"/>, <see cref="DefaultWorkers"/> when nothing was saved.</summary>
    public static int Workers(int? saved) => saved is int value ? Math.Clamp(value, MinWorkers, MaxWorkers) : DefaultWorkers;

    /// <summary>
    /// The sides asked for a tile of <paramref name="side"/> pixels, ascending, the side itself last: each step's
    /// share of it, floored at <see cref="MinSide"/>; a step not below the next one is dropped, so every step is
    /// sharper than the one before.
    /// </summary>
    public static int[] Sides(IReadOnlyList<int> steps, int side)
    {
        var sides = new List<int>();
        foreach (int percent in Normalize(steps))
        {
            int stepSide = Math.Max(MinSide, (int)Math.Round(side * percent / 100.0));
            if (stepSide < side && (sides.Count == 0 || stepSide > sides[^1]))
            {
                sides.Add(stepSide);
            }
        }

        sides.Add(side);
        return [.. sides];
    }
}
