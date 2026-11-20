using ImageGridFusion.Composition;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>One cell as a step of the undo history holds it: its image, and the look that image had then.</summary>
internal readonly record struct CellState(SourceImage Image, ImageLook Look);

/// <summary>
/// The global effects as a step holds them, the borders' color among their settings, and the video range with its
/// Keep range checkbox (workfiles/20261106-video-range.md).
/// </summary>
internal sealed record GlobalState(
    Soundtrack? Soundtrack,
    bool SoundtrackOn,
    double SoundtrackLevel,
    SoundFade Fade,
    bool FadeOn,
    GridBorders Borders,
    bool BordersOn,
    SeamFade Seams,
    bool SeamsOn,
    VideoCascade Cascade,
    bool CascadeOn,
    GridLayers Layers,
    bool LayersOn,
    GridBackground GridBackground,
    bool GridBackgroundOn,
    VideoRange? Range,
    bool KeepRange);

/// <summary>
/// One surface of the surface cascade as it stands while it is not the active one (workfiles/20261106-surface-cascade.md
/// § What a Surface Holds): its cells, its layout, its Borders, Seams, cell Cascade, own layers — the multi-surface
/// ones aside — and Grid background, each with its on / off, and its duration. Only references and immutable values.
/// </summary>
internal sealed class SurfaceState(
    IReadOnlyList<CellState> cells,
    GridLayout? layout,
    GridBorders borders,
    bool bordersOn,
    SeamFade seams,
    bool seamsOn,
    VideoCascade cascade,
    bool cascadeOn,
    GridLayers layers,
    bool layersOn,
    GridBackground gridBackground,
    bool gridBackgroundOn,
    SurfaceDuration duration,
    TimeSpan? gridLength = null) : IEquatable<SurfaceState>
{
    // Its grid's loop as read when it was put aside, with its own looks: its images may be shared with another surface.
    private readonly TimeSpan? _gridLength = gridLength;

    public IReadOnlyList<CellState> Cells { get; } = cells;

    public GridLayout? Layout { get; } = layout;

    public GridBorders Borders { get; } = borders;

    public bool BordersOn { get; } = bordersOn;

    public SeamFade Seams { get; } = seams;

    public bool SeamsOn { get; } = seamsOn;

    public VideoCascade Cascade { get; } = cascade;

    public bool CascadeOn { get; } = cascadeOn;

    /// <summary>The surface's own layers, the multi-surface ones never among them.</summary>
    public GridLayers Layers { get; } = layers;

    public bool LayersOn { get; } = layersOn;

    public GridBackground GridBackground { get; } = gridBackground;

    public bool GridBackgroundOn { get; } = gridBackgroundOn;

    public SurfaceDuration Duration { get; } = duration;

    /// <summary>An empty surface: no cell, every effect of its own at its initial state, its borders' as given.</summary>
    public static SurfaceState Empty(GridBorders borders) => new(
        [], null, borders, false, SeamFade.Initial, false, VideoCascade.Initial, false, GridLayers.Initial, false, GridBackground.Initial, false, SurfaceDuration.Initial);

    /// <summary>The same surface, its duration replaced.</summary>
    public SurfaceState WithDuration(SurfaceDuration duration) => new(
        this.Cells, this.Layout, this.Borders, this.BordersOn, this.Seams, this.SeamsOn, this.Cascade, this.CascadeOn, this.Layers, this.LayersOn, this.GridBackground, this.GridBackgroundOn, duration, this._gridLength);

    /// <summary>The same surface, its own layers replaced: its grid length read again from its images.</summary>
    public SurfaceState WithLayers(GridLayers layers) => new(
        this.Cells, this.Layout, this.Borders, this.BordersOn, this.Seams, this.SeamsOn, this.Cascade, this.CascadeOn, layers, this.LayersOn, this.GridBackground, this.GridBackgroundOn, this.Duration);

    /// <summary>Every image it holds: its cells', its own layers', its Grid background's image, kept while it is off too.</summary>
    public IEnumerable<SourceImage> Images
    {
        get
        {
            var images = this.Cells.Select(c => c.Image).Concat(this.Layers.Items.Select(l => l.Image));
            return this.GridBackground.Image is { } background ? images.Append(background.Image) : images;
        }
    }

    /// <summary>
    /// What it plays beside its cells as the export and the preview take them: its own visible layers while they are on,
    /// its Grid background's image while it is on.
    /// </summary>
    public IReadOnlyList<SourceImage> PlayedBesideCells
    {
        get
        {
            var beside = new List<SourceImage>();
            if (this.LayersOn && this.Layers.Shown is { } shown)
            {
                beside.AddRange(shown.Items.Select(l => l.Image));
            }

            if (this.GridBackgroundOn && this.GridBackground.Image is { } background)
            {
                beside.Add(background.Image);
            }

            return beside;
        }
    }

    /// <summary>Whether it holds anything to draw: a cell, a layer shown, a Grid background's image shown.</summary>
    public bool HasContent => this.Cells.Count > 0 || this.PlayedBesideCells.Count > 0;

    /// <summary>
    /// Its grid's loop — its longest playing content, its whole cell cascade while its Cascade is on, its layers' and
    /// background image's loops beside them —: what its Auto duration takes (§ Surface Duration).
    /// </summary>
    /// <remarks>As read when it was put aside, with its own looks, else from its images.</remarks>
    public TimeSpan GridLength => this._gridLength ?? Animation.GridLength(this.Cells.Select(c => c.Image), this.CascadeOn ? this.Cascade : null, this.PlayedBesideCells);

    /// <summary>What it lasts in the surface cascade.</summary>
    public TimeSpan Length => this.Duration.Resolve(this.GridLength);

    /// <summary>The borders' color is no part of a step (<see cref="GridState"/>): compared without it.</summary>
    public bool Equals(SurfaceState? other) =>
        other is not null
        && this.Cells.SequenceEqual(other.Cells)
        && (this.Layout is null ? other.Layout is null : this.Layout.SameAs(other.Layout))
        && (this.Borders with { Color = Color.Empty }) == (other.Borders with { Color = Color.Empty })
        && this.BordersOn == other.BordersOn
        && this.Seams == other.Seams
        && this.SeamsOn == other.SeamsOn
        && this.Cascade == other.Cascade
        && this.CascadeOn == other.CascadeOn
        && this.Layers.SameAs(other.Layers)
        && this.LayersOn == other.LayersOn
        && this.GridBackground == other.GridBackground
        && this.GridBackgroundOn == other.GridBackgroundOn
        && this.Duration == other.Duration;

    public override bool Equals(object? obj) => this.Equals(obj as SurfaceState);

    public override int GetHashCode() => HashCode.Combine(this.Cells.Count, this.BordersOn, this.Duration);
}

/// <summary>
/// The surfaces as a step holds them (workfiles/20261106-surface-cascade.md § Composed State and Undo): every surface
/// but the active one — its slot <c>null</c>, the active surface standing in the step's own cells, layout and global
/// effects —, which one is active, the Surfaces effect's on / off and the active surface's duration.
/// </summary>
internal sealed record SurfaceDeck(IReadOnlyList<SurfaceState?> Others, int Active, bool On, SurfaceDuration ActiveDuration)
{
    /// <summary>A grid of one surface, the effect off.</summary>
    public static readonly SurfaceDeck Single = new([null], 0, false, SurfaceDuration.Initial);

    public int Count => this.Others.Count;
}

/// <summary>
/// Everything the user composes, as it stood after an action: the cells' images and looks, the layout
/// with its separators, the output format and the Custom format's fields, the global effects, and the decisions on the people
/// (workfiles/20261028-open-people-from-image.md § Undo). Only references and immutable values: a step
/// never copies a bitmap.
/// </summary>
/// <remarks>
/// With several surfaces (workfiles/20261106-surface-cascade.md § Composed State and Undo), the cells, the layout and the
/// per-surface global effects are the <b>active</b> surface's, the others in <see cref="Deck"/>. Two steps are equal
/// when their surfaces are, whichever is active: switching the active surface is no step.
/// </remarks>
internal sealed class GridState(IReadOnlyList<CellState> cells, GridLayout? layout, OutputFormat format, CustomFormat? custom, GlobalState global, PeopleState people, SurfaceDeck? deck = null)
    : IEquatable<GridState>
{
    public SurfaceDeck Deck { get; } = deck ?? SurfaceDeck.Single;

    public PeopleState People { get; } = people;

    public IReadOnlyList<CellState> Cells { get; } = cells;

    public GridLayout? Layout { get; } = layout;

    public OutputFormat Format { get; } = format;

    /// <summary>The Custom format's fields; <c>null</c> while unset (workfiles/20261104-custom-output-format.md).</summary>
    public CustomFormat? Custom { get; } = custom;

    public GlobalState Global { get; } = global;

    public bool Equals(GridState? other)
    {
        if (other is null || this.Format != other.Format || this.Custom != other.Custom || !ReferenceEquals(this.People, other.People))
        {
            return false;
        }

        var (g, o) = (this.Global, other.Global);
        if (g.Soundtrack != o.Soundtrack || g.SoundtrackOn != o.SoundtrackOn || g.SoundtrackLevel != o.SoundtrackLevel
            || g.Fade != o.Fade || g.FadeOn != o.FadeOn || g.Range != o.Range || g.KeepRange != o.KeepRange
            || this.Deck.On != other.Deck.On)
        {
            return false;
        }

        // The surfaces whichever is active, and the multi-surface layers carried from one to the other.
        // On the same surface, the layers' whole order too: an own layer and a multi-surface one swapped is a step.
        return this.SharedLayers.SequenceEqual(other.SharedLayers)
            && (this.Deck.Active != other.Deck.Active || this.Global.Layers.SameAs(other.Global.Layers))
            && this.AllSurfaces.SequenceEqual(other.AllSurfaces);
    }

    public override bool Equals(object? obj) => this.Equals(obj as GridState);

    public override int GetHashCode() => HashCode.Combine(this.Deck.Count, this.Format, this.Custom, this.Global.Soundtrack);

    /// <summary>The active surface as a <see cref="SurfaceState"/>: the step's cells, layout and per-surface global effects.</summary>
    public SurfaceState ActiveSurface => new(
        this.Cells,
        this.Layout,
        this.Global.Borders,
        this.Global.BordersOn,
        this.Global.Seams,
        this.Global.SeamsOn,
        this.Global.Cascade,
        this.Global.CascadeOn,
        this.Global.Layers.Own,
        this.Global.LayersOn,
        this.Global.GridBackground,
        this.Global.GridBackgroundOn,
        this.Deck.ActiveDuration);

    /// <summary>Every surface in its order, the active one included.</summary>
    public IReadOnlyList<SurfaceState> AllSurfaces =>
        [.. this.Deck.Others.Select((s, i) => i == this.Deck.Active ? this.ActiveSurface : s!)];

    /// <summary>Surface <paramref name="index"/>, the active one included; the active one past the last.</summary>
    public SurfaceState SurfaceAt(int index) =>
        index == this.Deck.Active || index < 0 || index >= this.Deck.Count ? this.ActiveSurface : this.Deck.Others[index]!;

    /// <summary>The multi-surface layers, in their order: in the active surface's layers, carried to the others.</summary>
    public IReadOnlyList<Layer> SharedLayers => this.Global.Layers.OnEverySurface;

    /// <summary>
    /// Every image the step holds: the cells', the layers' contents (workfiles/20261029-layers.md), then the Grid
    /// background's image, kept while it is off too (workfiles/20261104-grid-background-image.md § State); then every
    /// other surface's (workfiles/20261106-surface-cascade.md).
    /// </summary>
    public IEnumerable<SourceImage> Images
    {
        get
        {
            var images = this.Cells.Select(c => c.Image).Concat(this.Global.Layers.Items.Select(l => l.Image));
            if (this.Global.GridBackground.Image is { } background)
            {
                images = images.Append(background.Image);
            }

            return images.Concat(this.Deck.Others.Where(s => s is not null).SelectMany(s => s!.Images));
        }
    }

    public bool Holds(SourceImage image) => this.Images.Contains(image);

    /// <summary>The same state, the people's replaced by <paramref name="people"/>.</summary>
    public GridState WithPeople(PeopleState people) => new(this.Cells, this.Layout, this.Format, this.Custom, this.Global, people, this.Deck);
}

/// <summary>The composed state seen changing: the state it was in, and the one it is in now.</summary>
internal sealed record GridChange(GridState From, GridState To)
{
    /// <summary>Whether the grid changed — anything but the decisions on the people, which are the file explorer's.</summary>
    public bool ChangesGrid => !this.To.WithPeople(this.From.People).Equals(this.From);
}

/// <summary>
/// The undo history (see RULES.md § Undo History): a step is committed once the composed state has
/// settled — unchanged for <see cref="SettleDelay"/>, no mouse button held, no gesture running — so a
/// drag, a wheel burst or a slider moved is one step, and every route changing the grid is covered
/// without committing its own. Keeps <see cref="Depth"/> steps; the images only its steps reference
/// stay alive until they drop off it.
/// </summary>
internal sealed class GridHistory : IDisposable
{
    public const int Depth = 50;

    /// <summary>
    /// What the images only the history holds — parked, gone from the grid — may weigh all together:
    /// past it, the oldest steps are dropped first (RULES.md § Undo History,
    /// workfiles/20261010-optimisation-lack-of-memory.md § 2.4).
    /// </summary>
    public const long MaxParkedBytes = 512L << 20;
    private const int SettleDelay = 300;
    private const int PollInterval = 100;

    private readonly Func<GridState> _capture;
    private readonly Func<bool> _busy;
    private readonly List<GridState> _undo = [];
    private readonly List<GridState> _redo = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = PollInterval };
    private GridState? _committed;

    // The state seen changing, and since when it holds: committed once it held long enough.
    private GridState? _pending;
    private long _pendingSince;

    /// <param name="capture">The composed state as it stands.</param>
    /// <param name="busy">Whether a gesture runs, so nothing is committed before it ends.</param>
    public GridHistory(Func<GridState> capture, Func<bool> busy)
    {
        this._capture = capture;
        this._busy = busy;
        this._timer.Tick += (_, _) => this.OnTick();
    }

    /// <summary>
    /// Raised as soon as the composed state is seen changing — at most once a poll, a gesture raising it while it lasts —,
    /// before any step is committed; never for a step put back, which the history sets itself
    /// (workfiles/20261120-surface-cascade-full-preview.md § Editing While Checked).
    /// </summary>
    public event EventHandler<GridChange>? Changing;

    /// <summary>Whether <see cref="Start"/> was called: before, the keys do nothing.</summary>
    public bool Started => this._committed is not null;

    public int UndoCount => this._undo.Count;

    public int RedoCount => this._redo.Count;

    /// <summary>Takes the state as it stands as the initial one, history empty, and starts watching it.</summary>
    public void Start()
    {
        this._committed = this._capture();
        this._timer.Start();
    }

    /// <summary>
    /// Commits the state as it stands if it differs from the last step, without waiting for it to
    /// settle: called before an undo or a redo, so a change just made is never lost.
    /// </summary>
    public void Commit()
    {
        if (this._committed is null)
        {
            return;
        }

        var state = this._capture();
        this._pending = null;
        if (!state.Equals(this._committed))
        {
            this.Push(state);
        }
    }

    /// <summary>
    /// The last step takes the people as they stand without a new step: they changed by no decision of
    /// the user's — loaded, or forgotten — so nothing undoes it.
    /// </summary>
    public void Rebase(PeopleState people)
    {
        if (this._committed is not null)
        {
            this._committed = this._committed.WithPeople(people);
        }
    }

    /// <summary>Steps back: returns the state left and the one to restore, or <c>null</c> with nothing to undo.</summary>
    public (GridState From, GridState To)? Undo() => this.Step(this._undo, this._redo);

    /// <summary>Steps forward again: returns the state left and the one to restore, or <c>null</c> with nothing to redo.</summary>
    public (GridState From, GridState To)? Redo() => this.Step(this._redo, this._undo);

    /// <summary>
    /// An image left the grid: disposed at once unless a step still holds it, else kept until the
    /// last step holding it drops off the history.
    /// </summary>
    public void Release(SourceImage image)
    {
        if (!this.Referenced(image))
        {
            image.Dispose();
        }
    }

    /// <summary>
    /// What changed from <paramref name="older"/> to <paramref name="newer"/>, named for the status line:
    /// the action that took the grid from one to the other.
    /// </summary>
    public static string Describe(GridState older, GridState newer)
    {
        var labels = new List<string>();

        // The surfaces added, removed, moved, timed or turned on or off; the rest compared on the surface the newer step
        // stands on, whichever the older one stood on (workfiles/20261106-surface-cascade.md § Composed State and Undo).
        bool surfaces = older.Deck.Count != newer.Deck.Count || older.Deck.On != newer.Deck.On
            || older.AllSurfaces.Select(s => s.Duration).SequenceEqual(newer.AllSurfaces.Select(s => s.Duration)) is false;
        if (surfaces)
        {
            labels.Add(Strings.UiHistSurfaces);
        }

        if (older.Deck.Count != newer.Deck.Count)
        {
            return labels[0];
        }

        var olderSurface = older.SurfaceAt(newer.Deck.Active);
        var olderCells = olderSurface.Cells;
        var before = olderCells.Select(c => c.Image).ToList();
        var after = newer.Cells.Select(c => c.Image).ToList();
        bool globals = older.Global != newer.Global || older.Format != newer.Format || older.Custom != newer.Custom;
        if (after.Count == 0 && before.Count > 0 && (before.Count > 1 || globals))
        {
            return Strings.UiHistClearAll;
        }

        if (!before.SequenceEqual(after))
        {
            int added = after.Count(i => !before.Contains(i));
            int removed = before.Count(i => !after.Contains(i));
            labels.Add(
                added == 0 && removed == 0 ? Strings.UiHistCellsSwapped
                : removed == 0 ? (added == 1 ? Strings.UiHistImageAdded : Strings.UiHistImagesAdded)
                : added == 0 ? (removed == 1 ? Strings.UiHistImageDeleted : Strings.UiHistImagesDeleted)
                : added == 1 && removed == 1 ? Strings.UiHistImageReplaced
                : Strings.UiHistImages);
        }
        else
        {
            var effects = olderCells.Zip(newer.Cells, (o, n) => o.Look.ChangedEffects(n.Look)).SelectMany(e => e).Distinct().ToList();
            if (effects.Count > 0)
            {
                labels.Add(effects.Count == 1 ? MainForm.EffectTitle(effects[0]) : Strings.UiHistEffects);
            }

            if (olderSurface.Layout is { } layout && !layout.SameAs(newer.Layout))
            {
                labels.Add(layout.Id == newer.Layout?.Id && layout.IsMirrored == newer.Layout.IsMirrored ? Strings.UiHistSeparators : Strings.UiHistLayout);
            }
        }

        if (older.Format != newer.Format || older.Custom != newer.Custom)
        {
            labels.Add(Strings.UiHistFormat);
        }

        // The per-surface global effects as the older step had them on that surface.
        var (o, n) = (older.Global with
        {
            Borders = olderSurface.Borders,
            BordersOn = olderSurface.BordersOn,
            Seams = olderSurface.Seams,
            SeamsOn = olderSurface.SeamsOn,
            Cascade = olderSurface.Cascade,
            CascadeOn = olderSurface.CascadeOn,
            Layers = older.Deck.Active == newer.Deck.Active ? older.Global.Layers : GridLayers.Joined(olderSurface.Layers, older.SharedLayers),
            LayersOn = olderSurface.LayersOn,
            GridBackground = olderSurface.GridBackground,
            GridBackgroundOn = olderSurface.GridBackgroundOn,
        }, newer.Global);
        if (o.Soundtrack != n.Soundtrack || o.SoundtrackOn != n.SoundtrackOn || o.SoundtrackLevel != n.SoundtrackLevel)
        {
            labels.Add(Strings.UiHistGlobalSoundtrack);
        }

        if (o.Fade != n.Fade || o.FadeOn != n.FadeOn)
        {
            labels.Add(Strings.UiHistGlobalFade);
        }

        if ((o.Borders with { Color = Color.Empty }) != (n.Borders with { Color = Color.Empty }) || o.BordersOn != n.BordersOn)
        {
            labels.Add(Strings.UiHistGlobalBorders);
        }

        if (o.Seams != n.Seams || o.SeamsOn != n.SeamsOn)
        {
            labels.Add(Strings.UiHistGlobalSeams);
        }

        if (o.GridBackground != n.GridBackground || o.GridBackgroundOn != n.GridBackgroundOn)
        {
            labels.Add(Strings.UiHistGridBackground);
        }

        if (o.Cascade != n.Cascade || o.CascadeOn != n.CascadeOn)
        {
            labels.Add(Strings.UiHistGlobalCascade);
        }

        if (!o.Layers.SameAs(n.Layers) || o.LayersOn != n.LayersOn)
        {
            labels.Add(Strings.UiHistGlobalLayers);
        }

        // A range reset by the images that changed the loop is theirs: named only when the cells stayed.
        if ((o.Range != n.Range || o.KeepRange != n.KeepRange) && before.SequenceEqual(after))
        {
            labels.Add(Strings.UiHistRange);
        }

        // A decision on the people, named by its own text; one of another generation is never restored.
        if (!ReferenceEquals(older.People, newer.People) && older.People.Generation == newer.People.Generation)
        {
            labels.Add(newer.People.Done.Length > 0 ? newer.People.Done : Strings.UiHistPeople);
        }

        return labels.Count switch
        {
            0 => Strings.UiHistNoChange,
            1 => labels[0],
            _ => Strings.UiHistSeveral,
        };
    }

    /// <summary>Disposes every image only the history still holds; the grid disposes its own.</summary>
    public void Dispose()
    {
        this._timer.Dispose();
        HashSet<SourceImage> shown = this._committed is null ? [] : this._capture().Images.ToHashSet();
        foreach (var image in this.AllStates().SelectMany(s => s.Images).Distinct())
        {
            if (!shown.Contains(image))
            {
                image.Dispose();
            }
        }

        this._undo.Clear();
        this._redo.Clear();
        this._committed = null;
    }

    private void OnTick()
    {
        if (this._committed is null)
        {
            return;
        }

        var state = this._capture();
        if (state.Equals(this._committed))
        {
            this._pending = null;
            return;
        }

        long now = Environment.TickCount64;
        if (!state.Equals(this._pending))
        {
            var from = this._pending ?? this._committed;
            this._pending = state;
            this.Changing?.Invoke(this, new GridChange(from, state));
            this._pendingSince = now;
            return;
        }

        if (now - this._pendingSince >= SettleDelay && Control.MouseButtons == MouseButtons.None && !this._busy())
        {
            this._pending = null;
            this.Push(state);
        }
    }

    /// <summary>Makes <paramref name="state"/> the last step: the previous one goes onto undo, redo is emptied.</summary>
    private void Push(GridState state)
    {
        this._undo.Add(this._committed!);
        this._committed = state;
        var dropped = new List<GridState>(this._redo);
        this._redo.Clear();
        if (this._undo.Count > Depth)
        {
            dropped.Add(this._undo[0]);
            this._undo.RemoveAt(0);
        }

        // The parked images kept within their budget: the oldest steps go first, until it is met or none is left.
        while (this._undo.Count > 0 && this.ParkedBytes() > MaxParkedBytes)
        {
            dropped.Add(this._undo[0]);
            this._undo.RemoveAt(0);
        }

        this.DisposeDropped(dropped);
    }

    /// <summary>Bytes of the images the steps still hold that the grid no longer shows.</summary>
    private long ParkedBytes()
    {
        var shown = this._committed!.Images.ToHashSet();
        return this._undo.Concat(this._redo)
            .SelectMany(s => s.Images)
            .Distinct()
            .Where(image => !shown.Contains(image))
            .Sum(image => image.MemoryBytes);
    }

    private (GridState From, GridState To)? Step(List<GridState> from, List<GridState> to)
    {
        if (this._committed is null)
        {
            return null;
        }

        this.Commit();
        if (from.Count == 0)
        {
            return null;
        }

        var left = this._committed;
        to.Add(left);
        this._committed = from[^1];
        from.RemoveAt(from.Count - 1);
        return (left, this._committed);
    }

    /// <summary>The images of steps gone from the history, disposed unless the grid or another step still holds them.</summary>
    private void DisposeDropped(List<GridState> dropped)
    {
        if (dropped.Count == 0)
        {
            return;
        }

        var shown = this._capture().Images.ToHashSet();
        foreach (var image in dropped.SelectMany(s => s.Images).Distinct())
        {
            if (!shown.Contains(image) && !this.Referenced(image))
            {
                image.Dispose();
            }
        }
    }

    private bool Referenced(SourceImage image) => this.AllStates().Any(s => s.Holds(image));

    private IEnumerable<GridState> AllStates() =>
        this._committed is null ? [.. this._undo, .. this._redo] : [this._committed, .. this._undo, .. this._redo];
}
