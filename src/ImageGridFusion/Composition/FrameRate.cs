namespace ImageGridFusion.Composition;

/// <summary>
/// The frame rate of an exported video, a fraction so a source at 29.97 fps is written at its own rate
/// (workfiles/20261120-long-video-export-speed.md § Choices). <see cref="Default"/> is the app's 30 fps,
/// <see cref="Animation.FramesPerSecond"/>.
/// </summary>
public readonly record struct FrameRate(int Numerator, int Denominator)
{
    /// <summary>The app's own rate, 30 fps: what every export wrote before the speed / quality levels.</summary>
    public static readonly FrameRate Default = new(Animation.FramesPerSecond, 1);

    /// <summary>Frames a second.</summary>
    public double PerSecond => this.Numerator / (double)this.Denominator;

    /// <summary>
    /// The rate closest to <paramref name="perSecond"/>: a whole number when within a hundredth of one,
    /// else in thousandths (29.97 → 29970 / 1000).
    /// </summary>
    public static FrameRate From(double perSecond)
    {
        double whole = Math.Round(perSecond);
        return Math.Abs(perSecond - whole) < 0.01 && whole >= 1
            ? new FrameRate((int)whole, 1)
            : new FrameRate(Math.Max(1, (int)Math.Round(perSecond * 1000)), 1000);
    }

    /// <summary>Number of frames of a video of <paramref name="length"/>, the last one possibly shown shorter.</summary>
    public int FrameCount(TimeSpan length) => Math.Max(1, (int)Math.Ceiling(length.TotalSeconds * this.PerSecond - 1e-6));

    /// <summary>Time of frame <paramref name="frame"/> of the video.</summary>
    public TimeSpan FrameTime(int frame) => TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond * this.Denominator / this.Numerator);
}
