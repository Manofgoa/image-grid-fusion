using ImageGridFusion.Resources;

namespace ImageGridFusion.Composition;

/// <summary>
/// What a surface's thumbnail in the Surfaces tab shows (workfiles/20261120-surface-thumbnails.md): its first image,
/// animated at the interval the strip's menu sets, and its tooltip.
/// </summary>
public static class SurfacePreview
{
    /// <summary>The intervals the strip's menu offers, in milliseconds; 0 is Not animated.</summary>
    public static readonly int[] Intervals = [100, 250, 500, 1000, 0];

    /// <summary>The interval at first: 0.25 s.</summary>
    public const int DefaultInterval = 250;

    /// <summary>The most frames a preview keeps: past it, the preview loops on the beginning of its content.</summary>
    public const int MaxFrames = 600;

    /// <summary>The times of the loop — from the starting point — a preview shows its frames at, one per interval.</summary>
    /// <remarks>Not animated, or a content that does not play: its starting point alone.</remarks>
    public static IReadOnlyList<TimeSpan> Times(TimeSpan loop, int intervalMs)
    {
        if (loop <= TimeSpan.Zero || intervalMs <= 0)
        {
            return [TimeSpan.Zero];
        }

        var interval = TimeSpan.FromMilliseconds(intervalMs);
        int count = (int)Math.Clamp(Math.Ceiling(loop / interval), 1, MaxFrames);
        return [.. Enumerable.Range(0, count).Select(i => interval * i)];
    }

    /// <summary>The frame a preview of <paramref name="count"/> frames shows at the animation's <paramref name="tick"/>.</summary>
    public static int FrameAt(long tick, int count) => count <= 1 ? 0 : (int)(tick % count);

    /// <summary>The tooltip of a surface's thumbnail, its lines in the UI language, each one left out when it does not apply.</summary>
    public static string Tip(Summary summary)
    {
        var lines = new List<string>
        {
            Texts.Format(summary.Auto ? Strings.SurfaceTipTitleAuto : Strings.SurfaceTipTitle, summary.Number, summary.Duration),
        };

        string images = summary.ImageCount switch
        {
            0 => Strings.SurfaceTipNoImage,
            1 => Strings.SurfaceTipOneImage,
            _ => Texts.Format(Strings.SurfaceTipImages, summary.ImageCount),
        };
        lines.Add(summary.LayoutName is { } layout ? $"{images} · {layout}" : images);

        var effects = new List<string>();
        if (summary.Cascade)
        {
            effects.Add(Strings.MainGlobalCascade);
        }

        if (summary.Borders)
        {
            effects.Add(Strings.MainGlobalBorders);
        }

        if (summary.Seams)
        {
            effects.Add(Strings.MainGlobalSeams);
        }

        if (summary.GridBackground)
        {
            effects.Add(Strings.MainGlobalGridBackground);
        }

        if (summary.Layers > 0)
        {
            effects.Add(summary.Layers == 1 ? Strings.SurfaceTipOneLayer : Texts.Format(Strings.SurfaceTipLayers, summary.Layers));
        }

        if (effects.Count > 0)
        {
            lines.Add(string.Join(" · ", effects));
        }

        if (summary.Names.Count > 0)
        {
            string names = string.Join(", ", summary.Names.Take(NamesShown));
            lines.Add(summary.Names.Count > NamesShown ? $"{names} {Texts.Format(Strings.SurfaceTipMoreNames, summary.Names.Count - NamesShown)}" : names);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>How many of a surface's contents the tooltip names.</summary>
    public const int NamesShown = 3;

    /// <summary>
    /// What the tooltip says of a surface: its number, its duration as the schedule gives it and whether it is Auto, its
    /// cells' contents and layout, its own global effects on and its own layers, its contents' names in cell order.
    /// </summary>
    public sealed record Summary(
        int Number,
        string Duration,
        bool Auto,
        int ImageCount,
        string? LayoutName,
        bool Cascade,
        bool Borders,
        bool Seams,
        bool GridBackground,
        int Layers,
        IReadOnlyList<string> Names);
}
