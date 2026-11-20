using System.Globalization;

namespace ImageGridFusion.Composition;

/// <summary>
/// How long an MP4 export will take (workfiles/20261120-long-video-export-speed.md § The Estimate): a throughput —
/// canvas pixels times frames, a second — measured per encoder and level, by the exports and by the trial renders
/// standing in while there is none, kept in the settings; the duration it gives for a canvas and a frame count.
/// </summary>
public static class ExportDuration
{
    /// <summary>The key of a throughput: the encoder actually used and the level, <c>gpu.balanced</c>.</summary>
    public static string Key(bool gpu, ExportLevel level) => $"{(gpu ? "gpu" : "cpu")}.{level.ToString().ToLowerInvariant()}";

    /// <summary>Canvas pixels times frames, a second, of <paramref name="frames"/> frames of <paramref name="canvas"/> rendered in <paramref name="elapsed"/>; <c>null</c> when nothing can be read.</summary>
    public static double? Throughput(Size canvas, int frames, TimeSpan elapsed) =>
        frames <= 0 || elapsed <= TimeSpan.Zero || canvas.Width <= 0 || canvas.Height <= 0
            ? null
            : canvas.Width * (double)canvas.Height * frames / elapsed.TotalSeconds;

    /// <summary>The time <paramref name="frames"/> frames of <paramref name="canvas"/> take at <paramref name="throughput"/>; <c>null</c> without one.</summary>
    public static TimeSpan? Of(Size canvas, int frames, double? throughput) =>
        throughput is > 0 && frames > 0
            ? TimeSpan.FromSeconds(Math.Min(canvas.Width * (double)canvas.Height * frames / throughput.Value, TimeSpan.FromDays(1).TotalSeconds))
            : null;

    /// <summary>
    /// The time left of an export <paramref name="done"/> (0 to 1) through after <paramref name="elapsed"/>: <c>null</c>
    /// before 2 % and 2 s, too early to say.
    /// </summary>
    public static TimeSpan? Left(TimeSpan elapsed, double done) =>
        done < 0.02 || elapsed < TimeSpan.FromSeconds(2)
            ? null
            : TimeSpan.FromSeconds(elapsed.TotalSeconds * Math.Max(0, 1 - done) / done);

    /// <summary>The throughputs kept in the settings, <c>key=value;key=value</c>; a part it cannot read is left out.</summary>
    public static Dictionary<string, double> Parse(string? text)
    {
        var throughputs = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int equal = part.IndexOf('=');
            if (equal > 0 && double.TryParse(part[(equal + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value > 0 && double.IsFinite(value))
            {
                throughputs[part[..equal]] = value;
            }
        }

        return throughputs;
    }

    /// <summary>The throughputs as the settings keep them, sorted by key.</summary>
    public static string Format(IReadOnlyDictionary<string, double> throughputs) =>
        string.Join(';', throughputs.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value.ToString("R", CultureInfo.InvariantCulture)}"));
}
