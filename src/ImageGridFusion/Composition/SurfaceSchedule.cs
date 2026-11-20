namespace ImageGridFusion.Composition;

/// <summary>
/// How long a surface plays in the surface cascade (workfiles/20261106-surface-cascade.md § Surface Duration):
/// <see cref="Auto"/> — its own grid length, its cell cascade included, the soundtrack and the multi-surface layers
/// left out; <see cref="StillsLength"/> for a surface of stills — or the <see cref="Fixed"/> duration.
/// </summary>
public sealed record SurfaceDuration(bool Auto, TimeSpan Fixed)
{
    /// <summary>What a surface of stills lasts in Auto: it has no loop of its own.</summary>
    public static readonly TimeSpan StillsLength = TimeSpan.FromSeconds(3);

    /// <summary>The shortest and longest fixed duration.</summary>
    public static readonly TimeSpan MinFixed = TimeSpan.FromSeconds(0.5);
    public static readonly TimeSpan MaxFixed = TimeSpan.FromSeconds(60);

    /// <summary>A new surface's: Auto, its fixed duration ready at 3 s.</summary>
    public static readonly SurfaceDuration Initial = new(true, StillsLength);

    /// <summary>What the surface lasts, its grid's loop being <paramref name="gridLength"/>; never zero.</summary>
    public TimeSpan Resolve(TimeSpan gridLength) =>
        !this.Auto ? this.Fixed : gridLength > TimeSpan.Zero ? gridLength : StillsLength;

    /// <summary>A fixed duration of <paramref name="duration"/>, brought within <see cref="MinFixed"/> and <see cref="MaxFixed"/>.</summary>
    public SurfaceDuration WithFixed(TimeSpan duration) =>
        new(false, duration < MinFixed ? MinFixed : duration > MaxFixed ? MaxFixed : duration);

    /// <summary>Auto, or the fixed duration kept, as <paramref name="auto"/> says.</summary>
    public SurfaceDuration WithAuto(bool auto) => this with { Auto = auto };
}

/// <summary>
/// The surfaces played one after the other (workfiles/20261106-surface-cascade.md § Timing and Sound): from the
/// durations of the surfaces in their order, the grid's time maps to a surface and the time inside it. Past the
/// <see cref="Total"/>, the sequence starts over from the first surface — as the contents loop past the grid's loop.
/// </summary>
public sealed class SurfaceSchedule
{
    private readonly TimeSpan[] _starts;

    /// <param name="durations">Each surface's duration, in their order; a duration under one tick counts as one tick.</param>
    public SurfaceSchedule(IEnumerable<TimeSpan> durations)
    {
        this.Durations = [.. durations.Select(d => d > TimeSpan.Zero ? d : TimeSpan.FromTicks(1))];
        if (this.Durations.Count == 0)
        {
            throw new ArgumentException("A sequence holds one surface at least.", nameof(durations));
        }

        this._starts = new TimeSpan[this.Durations.Count];
        var start = TimeSpan.Zero;
        for (int i = 0; i < this.Durations.Count; i++)
        {
            this._starts[i] = start;
            start += this.Durations[i];
        }

        this.Total = start;
    }

    /// <summary>Each surface's duration, in their order.</summary>
    public IReadOnlyList<TimeSpan> Durations { get; }

    public int Count => this.Durations.Count;

    /// <summary>The whole sequence: every surface played once.</summary>
    public TimeSpan Total { get; }

    /// <summary>Where surface <paramref name="index"/> begins in the first play of the sequence.</summary>
    public TimeSpan StartOf(int index) => this._starts[index];

    /// <summary>The surface playing at <paramref name="time"/> of the grid, the sequence starting over past its end.</summary>
    public int IndexAt(TimeSpan time)
    {
        var wrapped = Animation.LoopTime(time < TimeSpan.Zero ? TimeSpan.Zero : time, this.Total);
        for (int i = this._starts.Length - 1; i > 0; i--)
        {
            if (wrapped >= this._starts[i])
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>The time inside the surface playing at <paramref name="time"/>: from 0 where its play began.</summary>
    public TimeSpan LocalAt(TimeSpan time)
    {
        var wrapped = Animation.LoopTime(time < TimeSpan.Zero ? TimeSpan.Zero : time, this.Total);
        return wrapped - this._starts[this.IndexAt(time)];
    }

    /// <summary>Where the play of the surface playing at <paramref name="time"/> began on the grid's timeline.</summary>
    public TimeSpan OriginAt(TimeSpan time) => (time < TimeSpan.Zero ? TimeSpan.Zero : time) - this.LocalAt(time);

    /// <summary>The boundaries between surfaces from 0 up to <paramref name="length"/> excluded, the sequence repeating: the timeline's ticks.</summary>
    public IReadOnlyList<TimeSpan> Boundaries(TimeSpan length)
    {
        var marks = new List<TimeSpan>();
        for (var lap = TimeSpan.Zero; lap < length; lap += this.Total)
        {
            for (int i = lap == TimeSpan.Zero ? 1 : 0; i < this._starts.Length && lap + this._starts[i] < length; i++)
            {
                marks.Add(lap + this._starts[i]);
            }
        }

        return marks;
    }
}
