namespace ImageGridFusion.Composition;

/// <summary>The H.264 encoder an MP4 export asks for (workfiles/20261120-long-video-export-speed.md § Choices).</summary>
public enum VideoEncoderChoice
{
    /// <summary>The GPU's when there is one, the CPU's otherwise — and the CPU's when the GPU's fails to open.</summary>
    Auto,

    /// <summary>Windows' software encoder: the file every export wrote before.</summary>
    Cpu,

    /// <summary>The GPU's hardware encoder; the CPU's when it fails to open.</summary>
    Gpu,
}

/// <summary>What an MP4 export trades for speed (workfiles/20261120-long-video-export-speed.md § Choices).</summary>
public enum ExportLevel
{
    /// <summary>The file every export wrote before: 30 fps, the encoder's own balance, the composition in high quality.</summary>
    Quality,

    /// <summary>The source's frame rate and a faster encoder; the composition still in high quality.</summary>
    Balanced,

    /// <summary>The source's frame rate, the fastest encoder and the composition's fast path (bilinear).</summary>
    Fast,
}

/// <summary>A content that plays, as the export's frame rate reads it: its own rate, its speed, and whether a motion moves it.</summary>
public readonly record struct PlayingContent(double? Rate, double Speed, bool Moves);

/// <summary>
/// The encoder and the level of an MP4 export, the user's choices in the Copy ▾ and Save ▾ menus, and what
/// each level gives up (workfiles/20261120-long-video-export-speed.md § Choices). A GIF ignores them.
/// </summary>
public sealed record ExportChoice(VideoEncoderChoice Encoder, ExportLevel Level)
{
    /// <summary>Today's file: the encoder resolved by Auto, the Quality level.</summary>
    public static readonly ExportChoice Default = new(VideoEncoderChoice.Auto, ExportLevel.Quality);

    /// <summary>Whether the composition takes its fast path — bilinear, <c>HighSpeed</c> — the Fast level only.</summary>
    public bool FastComposition => this.Level == ExportLevel.Fast;

    /// <summary>
    /// The encoder's quality-vs-speed (<c>CODECAPI_AVEncCommonQualityVsSpeed</c>, 0 the fastest, 100 the best);
    /// <c>null</c> at the Quality level, the encoder left to its own balance as before.
    /// </summary>
    public int? QualityVsSpeed => this.Level switch
    {
        ExportLevel.Balanced => 33,
        ExportLevel.Fast => 0,
        _ => null,
    };

    /// <summary>Whether the GPU encoder is asked for, <paramref name="gpuAvailable"/> resolving Auto.</summary>
    public bool UsesGpu(bool gpuAvailable) => this.Encoder switch
    {
        VideoEncoderChoice.Gpu => true,
        VideoEncoderChoice.Auto => gpuAvailable,
        _ => false,
    };

    /// <summary>
    /// The exported video's frame rate at <paramref name="level"/>: 30 fps at the Quality level; at the others, the
    /// fastest playing video's own rate at its speed, 30 fps at most — 30 fps as soon as a playing content has no rate
    /// of its own (a GIF, a PDF, a text) or a motion moves it, and for a grid without one.
    /// </summary>
    public static FrameRate FrameRateFor(ExportLevel level, IEnumerable<PlayingContent> playing)
    {
        if (level == ExportLevel.Quality)
        {
            return FrameRate.Default;
        }

        double fastest = 0;
        foreach (var content in playing)
        {
            if (content.Moves || content.Rate is not { } rate || rate <= 0)
            {
                return FrameRate.Default;
            }

            fastest = Math.Max(fastest, rate * content.Speed);
        }

        return fastest <= 0 || fastest >= FrameRate.Default.PerSecond ? FrameRate.Default : FrameRate.From(fastest);
    }
}
