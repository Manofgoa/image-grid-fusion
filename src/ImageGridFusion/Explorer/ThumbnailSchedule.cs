namespace ImageGridFusion.Explorer;

/// <summary>Where a loaded tile stands from the view: in it, in the pages after it, or in those before.</summary>
internal enum ThumbnailBand
{
    Visible,
    Ahead,
    Behind,
}

/// <summary>A tile the explorer wants a picture for: its key, its band, how far from the view, and how many steps it climbs.</summary>
internal readonly record struct ThumbnailWant(string Key, ThumbnailBand Band, int Position, int Levels);

/// <summary>The next step to load: the tile's key, the step's index, whether it is the tile's last, and whether it lands in the main cache.</summary>
internal readonly record struct ThumbnailJob(string Key, int Level, bool Final, bool Climbs);

/// <summary>
/// The order the tiles' steps are loaded in (workfiles/20261120-explorer-progressive-thumbnails.md § Scheduling):
/// the lowest step of every loaded tile first — the visible ones, then the pages ahead, then those behind —; then
/// each step of the visible tiles alongside the step below of the tiles ahead, two below for those behind. A step
/// below the last one Windows has no thumbnail of in its cache sends the tile straight to its last step. Only the
/// tiles nearest the view climb past their lowest step — as many as the main cache holds —, so a picture loaded is
/// never evicted by the next. Not thread-safe: its owner locks.
/// </summary>
internal sealed class ThumbnailSchedule
{
    private readonly Dictionary<string, Item> _items = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a step waits to be loaded, or is being loaded.</summary>
    public bool Busy => this._items.Values.Any(item => item.InFlight >= 0 || item.Next >= 0);

    /// <summary>The tiles wanted, in no order.</summary>
    public int Count => this._items.Count;

    /// <summary>
    /// The tiles now wanted, replacing the previous ones: a tile still wanted keeps where it stands, one no longer
    /// wanted is forgotten — its step in flight still lands, refused. The <paramref name="climbing"/> nearest the view
    /// climb every step; the others their lowest only, or none when it is their last.
    /// </summary>
    public void SetView(IEnumerable<ThumbnailWant> wanted, int climbing)
    {
        var ranked = wanted.OrderBy(want => want.Band).ThenBy(want => want.Position).ToList();
        var items = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        for (int rank = 0; rank < ranked.Count; rank++)
        {
            var want = ranked[rank];
            if (items.ContainsKey(want.Key))
            {
                continue;
            }

            var item = this._items.TryGetValue(want.Key, out var kept) && kept.Levels == want.Levels ? kept : new Item(want.Levels);
            item.Band = want.Band;
            item.Position = want.Position;
            item.Cap = rank < climbing ? item.Levels : item.Levels > 1 ? 1 : 0;
            items[want.Key] = item;
        }

        this._items.Clear();
        foreach (var (key, item) in items)
        {
            this._items[key] = item;
        }
    }

    /// <summary>Every tile climbs its steps again — the tiles' size changed — what is in flight still landing.</summary>
    public void Reset()
    {
        foreach (var item in this._items.Values)
        {
            item.Shown = -1;
            item.Missed = false;
        }
    }

    /// <summary>A tile's picture was dropped from the main cache: it shows <paramref name="shown"/> again — its lowest step kept apart, or none.</summary>
    public void Lower(string key, int shown)
    {
        if (this._items.TryGetValue(key, out var item) && item.Shown > shown)
        {
            item.Shown = shown;
            item.Missed = false;
        }
    }

    /// <summary>The step that comes first, null when none waits: marked in flight.</summary>
    public ThumbnailJob? Take()
    {
        var best = this.Peek();
        if (best is not { } found)
        {
            return null;
        }

        var item = this._items[found.Key];
        item.InFlight = found.Level;
        return found;
    }

    /// <summary>The step that comes first, null when none waits; with its priority, lower first.</summary>
    public ThumbnailJob? Peek() => this.PeekRanked()?.Job;

    /// <summary>The step that comes first and its priority — its step relative to its band, its band, its distance from the view.</summary>
    public (ThumbnailJob Job, (int Level, int Band, int Position) Priority)? PeekRanked()
    {
        (ThumbnailJob Job, (int, int, int) Priority)? best = null;
        foreach (var (key, item) in this._items)
        {
            if (item.InFlight >= 0 || item.Next is not (>= 0 and var next))
            {
                continue;
            }

            // A tile Windows had no step of: its last step ranked as the next one would be — never before the
            // other tiles' lowest steps, which cost nothing.
            int ranked = item.Missed ? Math.Max(1, item.Shown + 1) : next;
            int effective = ranked == 0 ? 0 : ranked + (int)item.Band;
            var priority = (effective, (int)item.Band, item.Position);
            if (best is null || priority.CompareTo(best.Value.Priority) < 0)
            {
                best = (new ThumbnailJob(key, next, next == item.Levels - 1, item.Cap == item.Levels), priority);
            }
        }

        return best;
    }

    /// <summary>
    /// A step was loaded: whether its picture is to be shown — the tile still wanted and the step above the one shown,
    /// or the last. <paramref name="missed"/>: Windows had no thumbnail of it in its cache — the tile goes straight to
    /// its last step.
    /// </summary>
    public bool Complete(string key, int level, bool missed)
    {
        if (!this._items.TryGetValue(key, out var item))
        {
            return false;
        }

        if (item.InFlight == level)
        {
            item.InFlight = -1;
        }

        if (missed)
        {
            item.Missed = true;
            return false;
        }

        if (level <= item.Shown)
        {
            return false;
        }

        item.Shown = level;
        return true;
    }

    /// <summary>The step a tile shows, -1 for none; null when it is not wanted.</summary>
    public int? ShownOf(string key) => this._items.TryGetValue(key, out var item) ? item.Shown : null;

    private sealed class Item(int levels)
    {
        public int Levels { get; } = Math.Max(1, levels);

        public ThumbnailBand Band { get; set; }

        public int Position { get; set; }

        /// <summary>How many of its steps it may climb: all of them near the view, its lowest only farther.</summary>
        public int Cap { get; set; } = levels;

        public int Shown { get; set; } = -1;

        public int InFlight { get; set; } = -1;

        /// <summary>Windows had no thumbnail of it in its cache: its last step comes next.</summary>
        public bool Missed { get; set; }

        /// <summary>The step to load next, -1 when it has climbed as far as it may.</summary>
        public int Next
        {
            get
            {
                int next = this.Missed ? this.Levels - 1 : this.Shown + 1;
                return next < this.Cap && next > this.Shown ? next : -1;
            }
        }
    }
}
