using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.UI;

/// <summary>What a tile's picture is made from: a file's thumbnail, a folder's, or a face cut out of its file.</summary>
internal enum ThumbnailKind
{
    File,
    Folder,
    Face,
}

/// <summary>A tile the grid wants a picture for, where it stands from the view.</summary>
internal readonly record struct ThumbnailRequest(string Key, ThumbnailKind Kind, ThumbnailBand Band, int Position);

/// <summary>
/// The file explorer's tiles' pictures, keyed by path or face key, climbing their steps — fractions of the tile's
/// size, the last its own — in the order <see cref="ThumbnailSchedule"/> gives, loaded by the shared
/// <see cref="ThumbnailWorkers"/> and handed back on the UI thread. A file's steps below the last are read from
/// the app's disk cache (<see cref="ThumbnailStore"/>) then Windows' cache only; a folder's below its last from the
/// disk cache only; a face's lowest is its disk cache entry, else a cut of its file's thumbnail. A tile's lowest step is
/// kept apart from the others until a sharper one shows, then released. The tile size changing keeps every picture,
/// stale, until a sharper one arrives. See workfiles/20261120-explorer-progressive-thumbnails.md and
/// workfiles/20261120-explorer-faster-thumbnails.md.
/// </summary>
internal sealed class ThumbnailCache : IDisposable
{
    private const int MaxCached = 200;
    private const int MinCached = 16;
    private const long Budget = 64L << 20;

    // The lowest steps' own cache: small pictures, many of them.
    private const int MinLowCached = 200;
    private const int MaxLowCached = 4000;
    private const long LowBudget = 32L << 20;

    private readonly Control _owner;
    private readonly int _maxCached;
    private readonly Dictionary<string, LinkedListNode<Entry>> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> _order = new();
    private readonly Dictionary<string, LinkedListNode<Entry>> _lowEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> _lowOrder = new();

    // Under _lock: the schedule, and what a worker reads of the box when it takes a step.
    private readonly object _lock = new();
    private readonly ThumbnailSchedule _schedule = new();
    private Size _box;
    private int _side;
    private int[] _steps = [.. ThumbnailSteps.Default];
    private int[] _sides = [1];
    private int _capacity = MaxCached;
    private int _lowCapacity = MaxLowCached;
    private volatile bool _disposed;

    /// <param name="maxCached">The most pictures kept, the byte budget allowing — more for the Details view's small strip thumbnails.</param>
    public ThumbnailCache(Control owner, int maxCached = MaxCached)
    {
        this._owner = owner;
        this._maxCached = maxCached;
        this._capacity = maxCached;
        ThumbnailWorkers.Register(this);
    }

    /// <summary>A picture arrived for a key — or it has none; on the UI thread.</summary>
    public event Action<string>? Loaded;

    /// <summary>Whether a step waits to be loaded, or is being loaded; safe from any thread.</summary>
    public bool Busy
    {
        get
        {
            lock (this._lock)
            {
                return this._schedule.Busy;
            }
        }
    }

    /// <summary>
    /// The box the pictures are fitted to and the side asked from the Shell at the last step: the pictures held are
    /// kept, stale, and every tile climbs its steps again; the cap follows — as many 32-bit bitmaps of the box as the
    /// budget holds, within bounds.
    /// </summary>
    public void SetBox(Size box, int side)
    {
        lock (this._lock)
        {
            if (box == this._box && side == this._side)
            {
                return;
            }

            this._box = box;
            this._side = side;
            this.UpdateSides();
        }

        this._capacity = (int)Math.Clamp(Budget / Math.Max(1L, (long)box.Width * box.Height * 4), MinCached, this._maxCached);
        this.MarkStale();
        this.TrimMain();
        ThumbnailWorkers.Kick();
    }

    /// <summary>The steps below 100 %, in percent: every tile climbs them again, its pictures kept meanwhile.</summary>
    public void SetSteps(IReadOnlyList<int> steps)
    {
        lock (this._lock)
        {
            int[] normalized = ThumbnailSteps.Normalize(steps);
            if (normalized.SequenceEqual(this._steps))
            {
                return;
            }

            this._steps = normalized;
            this.UpdateSides();
        }

        this.MarkStale();
        ThumbnailWorkers.Kick();
    }

    /// <summary>
    /// The tiles now wanted — the loaded ones, where each stands from the view — replacing the previous ones; a tile
    /// whose picture was dropped from the main cache climbs again from what it still shows. On the UI thread.
    /// </summary>
    public void SetView(IReadOnlyList<ThumbnailRequest> wanted)
    {
        lock (this._lock)
        {
            int levels = this._sides.Length;
            this._schedule.SetView(
                wanted.Select(request => new ThumbnailWant(request.Key, request.Band, request.Position, LevelsOf(request.Kind, levels))),
                Math.Max(1, this._capacity * 3 / 4));
            foreach (var request in wanted)
            {
                if (!this._entries.ContainsKey(request.Key))
                {
                    this._schedule.Lower(request.Key, this._lowEntries.ContainsKey(request.Key) ? 0 : -1);
                }
            }
        }

        ThumbnailWorkers.Kick();
    }

    /// <summary>
    /// True when the key is known — <paramref name="image"/> then its sharpest picture held, or null when it has
    /// none; false while its first step is on its way.
    /// </summary>
    public bool TryGet(string key, out Bitmap? image)
    {
        if (this._entries.TryGetValue(key, out var node))
        {
            this._order.Remove(node);
            this._order.AddLast(node);
            image = node.Value.Image;
            return true;
        }

        if (this._lowEntries.TryGetValue(key, out var low))
        {
            this._lowOrder.Remove(low);
            this._lowOrder.AddLast(low);
            image = low.Value.Image;
            return true;
        }

        image = null;
        return false;
    }

    /// <summary>
    /// Whether the key's picture was loaded for a cloud placeholder (<see cref="CloudFiles"/>), as the file stood then:
    /// its tile's ☁ badge. False while it is not loaded.
    /// </summary>
    public bool IsCloud(string key) =>
        (this._entries.TryGetValue(key, out var node) || this._lowEntries.TryGetValue(key, out node)) && node.Value.Cloud;

    /// <summary>Forgets the steps still to load; the ones in flight still land, refused.</summary>
    public void DropPending()
    {
        lock (this._lock)
        {
            this._schedule.SetView([], 0);
        }
    }

    /// <summary>Forgets every picture and every step to load.</summary>
    public void Clear()
    {
        this.DropPending();
        foreach (var entry in this._order.Concat(this._lowOrder))
        {
            entry.Image?.Dispose();
        }

        this._order.Clear();
        this._entries.Clear();
        this._lowOrder.Clear();
        this._lowEntries.Clear();
    }

    public void Dispose()
    {
        this._disposed = true;
        ThumbnailWorkers.Unregister(this);
        this.Clear();
    }

    /// <summary>The priority of the step this cache would load next — lower first — null when none waits; for the workers.</summary>
    internal (int Level, int Band, int Position)? NextPriority()
    {
        lock (this._lock)
        {
            return this._disposed ? null : this._schedule.PeekRanked()?.Priority;
        }
    }

    /// <summary>The step to load next, as work to run off the UI thread; null when none waits. For the workers.</summary>
    internal Action? Take()
    {
        ThumbnailJob job;
        Size box;
        int[] sides;
        lock (this._lock)
        {
            if (this._disposed || this._schedule.Take() is not { } taken)
            {
                return null;
            }

            job = taken;
            box = this._box;
            sides = this._sides;
        }

        return () => this.Run(job, box, sides);
    }

    /// <summary>
    /// How many steps a tile climbs: a file and a folder all of them — a folder's below its last from the disk cache
    /// only —, a face its cut below the last then its full decode.
    /// </summary>
    private static int LevelsOf(ThumbnailKind kind, int levels) => kind switch
    {
        ThumbnailKind.Face => levels > 1 ? 2 : 1,
        _ => levels,
    };

    private void UpdateSides()
    {
        this._sides = ThumbnailSteps.Sides(this._steps, Math.Max(1, this._side));
        this._schedule.Reset();
        long lowBytes = Math.Max(1L, (long)this._sides[0] * (this._sides[0] * 3 / 4) * 4);
        this._lowCapacity = (int)Math.Clamp(LowBudget / lowBytes, MinLowCached, MaxLowCached);
    }

    private void MarkStale()
    {
        foreach (var entry in this._order)
        {
            entry.Stale = true;
        }
    }

    /// <summary>
    /// One step loaded on a worker — a file's, a folder's or a face's. Below the last step, the app's disk cache first
    /// (<see cref="ThumbnailStores"/>): its level for the step when it holds it — a file's then from Windows' cache only
    /// when the step is past the largest level —, else Windows' cache, else a smaller level kept. Every picture the
    /// Shell or a face's decode gives is written to the disk cache. A cloud placeholder — or a folder holding one — from
    /// Windows' cache only at every step, never downloaded for its picture (workfiles/20261105-cloud-placeholders.md
    /// § Tiles and Tooltip). See workfiles/20261120-explorer-faster-thumbnails.md.
    /// </summary>
    private void Run(ThumbnailJob job, Size box, int[] sides)
    {
        Bitmap? image = null;
        bool missed = false;
        bool cloud = false;
        int side = sides[^1];
        int stepSide = job.Final ? side : sides[Math.Min(job.Level, sides.Length - 1)];
        var stepBox = job.Final ? box : Scale(box, (double)stepSide / side);
        try
        {
            if (FaceCrops.TryParse(job.Key, out string file, out var face))
            {
                cloud = CloudFiles.IsPlaceholder(file);
                var store = ThumbnailStores.For(file, out string relative);
                var stamp = store is null ? null : ThumbnailStamp.OfFile(file);
                string storeKey = ThumbnailStore.FaceKey(relative, job.Key[file.Length..]);
                if (job.Final)
                {
                    image = FaceCrops.Load(file, face, box, cloud);
                    if (image is not null && stamp is { } loaded)
                    {
                        store!.Write(storeKey, loaded, image);
                    }
                }
                else
                {
                    using var kept = stamp is { } known ? store!.Read(storeKey, known, Math.Max(stepBox.Width, stepBox.Height), out _) : null;
                    image = kept is not null ? Fit(kept, stepBox) : FaceCrops.FromThumbnail(file, face, box);
                    missed = image is null;
                }
            }
            else if (Directory.Exists(job.Key))
            {
                bool holdsCloud = CloudFiles.HoldsPlaceholder(job.Key);
                var store = ThumbnailStores.For(job.Key, out string relative);
                var stamp = store is null ? null : ThumbnailStamp.OfFolder(job.Key);
                string storeKey = ThumbnailStore.FolderKey(relative);
                if (job.Final)
                {
                    using var folder = ShellThumbnail.TryLoadFolder(job.Key, holdsCloud);
                    if (folder is not null && stamp is { } loaded)
                    {
                        store!.Write(storeKey, loaded, folder);
                    }

                    image = folder is null ? null : Fit(folder, box);
                }
                else
                {
                    using var kept = stamp is { } known ? store!.Read(storeKey, known, stepSide, out _) : null;
                    image = kept is null ? null : Fit(kept, stepBox);
                    missed = image is null;
                }
            }
            else
            {
                cloud = CloudFiles.IsPlaceholder(job.Key);
                var store = ThumbnailStores.For(job.Key, out string relative);
                var stamp = store is null ? null : ThumbnailStamp.OfFile(job.Key);
                string storeKey = ThumbnailStore.FileKey(relative);
                Bitmap? kept = null;
                try
                {
                    // Below the last step, the disk cache's level for the step answers at once — the lowest step whatever its size.
                    int wanted = ThumbnailStore.LevelFor(stepSide);
                    if (!job.Final && stamp is { } known)
                    {
                        kept = store!.Read(storeKey, known, stepSide, out int level);
                        if (kept is not null && level == wanted && (job.Level == 0 || stepSide <= ThumbnailStore.Levels[^1]))
                        {
                            image = Fit(kept, stepBox);
                        }
                    }

                    if (image is null)
                    {
                        using var thumbnail = ShellThumbnail.TryLoad(job.Key, stepSide, cacheOnly: cloud || !job.Final);
                        if (thumbnail is not null)
                        {
                            if (stamp is { } loaded)
                            {
                                store!.Write(storeKey, loaded, thumbnail);
                            }

                            image = Fit(thumbnail, stepBox);
                        }
                        else if (kept is not null)
                        {
                            image = Fit(kept, stepBox);
                        }
                    }
                }
                finally
                {
                    kept?.Dispose();
                }

                missed = !job.Final && image is null;
            }
        }
        catch (Exception ex) when (ex is ExternalException or ArgumentException or OutOfMemoryException or IOException or UnauthorizedAccessException)
        {
            missed = !job.Final;
        }

        bool shown;
        lock (this._lock)
        {
            shown = !this._disposed && this._schedule.Complete(job.Key, job.Level, missed);
        }

        if (!shown)
        {
            image?.Dispose();
            return;
        }

        try
        {
            this._owner.BeginInvoke(() => this.Store(job, image, cloud));
        }
        catch (InvalidOperationException)
        {
            image?.Dispose();
        }
    }

    private void Store(ThumbnailJob job, Bitmap? image, bool cloud)
    {
        if (this._disposed)
        {
            image?.Dispose();
            return;
        }

        // A lowest step below the last goes apart: the main cache keeps the sharper ones.
        if (job.Level == 0 && !job.Final)
        {
            if (image is not null)
            {
                this.StoreLow(job.Key, image, cloud);
            }

            this.Loaded?.Invoke(job.Key);
            return;
        }

        if (this._entries.TryGetValue(job.Key, out var existing))
        {
            // A stale picture sharper than the step arrived stays until a sharper one, or the last, comes.
            if (existing.Value.Stale && !job.Final && image is not null && existing.Value.Image is { } held && image.Width < held.Width)
            {
                image.Dispose();
                return;
            }

            this._order.Remove(existing);
            existing.Value.Image?.Dispose();
        }

        this._entries[job.Key] = this._order.AddLast(new Entry(job.Key, image, cloud));

        // The lowest step released once a sharper one shows: a tile the main cache drops reads it again from the disk cache.
        if (image is not null && this._lowEntries.Remove(job.Key, out var low))
        {
            this._lowOrder.Remove(low);
            low.Value.Image?.Dispose();
        }

        this.TrimMain();
        this.Loaded?.Invoke(job.Key);
    }

    private void StoreLow(string key, Bitmap image, bool cloud)
    {
        if (this._lowEntries.TryGetValue(key, out var existing))
        {
            this._lowOrder.Remove(existing);
            existing.Value.Image?.Dispose();
        }

        this._lowEntries[key] = this._lowOrder.AddLast(new Entry(key, image, cloud));
        while (this._lowOrder.Count > this._lowCapacity)
        {
            var oldest = this._lowOrder.First!.Value;
            this._lowOrder.RemoveFirst();
            this._lowEntries.Remove(oldest.Key);
            oldest.Image?.Dispose();
            if (!this._entries.ContainsKey(oldest.Key))
            {
                lock (this._lock)
                {
                    this._schedule.Lower(oldest.Key, -1);
                }
            }
        }
    }

    /// <summary>The least recently used pictures dropped past the cap; their tiles fall back to their lowest step.</summary>
    private void TrimMain()
    {
        while (this._order.Count > this._capacity)
        {
            var oldest = this._order.First!.Value;
            this._order.RemoveFirst();
            this._entries.Remove(oldest.Key);
            oldest.Image?.Dispose();
            lock (this._lock)
            {
                this._schedule.Lower(oldest.Key, this._lowEntries.ContainsKey(oldest.Key) ? 0 : -1);
            }
        }
    }

    private static Size Scale(Size box, double scale) =>
        new(Math.Max(1, (int)Math.Round(box.Width * scale)), Math.Max(1, (int)Math.Round(box.Height * scale)));

    /// <summary>The thumbnail within the box, its proportions kept; a smaller one is copied as is.</summary>
    private static Bitmap Fit(Bitmap source, Size box)
    {
        double scale = Math.Min((double)box.Width / source.Width, (double)box.Height / source.Height);
        if (scale >= 1 || box.IsEmpty)
        {
            return new Bitmap(source);
        }

        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var fitted = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(fitted);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(source, new Rectangle(0, 0, width, height), new Rectangle(0, 0, source.Width, source.Height), GraphicsUnit.Pixel);
        return fitted;
    }

    private sealed class Entry(string key, Bitmap? image, bool cloud = false)
    {
        public string Key { get; } = key;

        public Bitmap? Image { get; } = image;

        /// <summary>Loaded for a cloud placeholder: its tile shows the ☁ badge.</summary>
        public bool Cloud { get; } = cloud;

        /// <summary>Loaded for another tile size: replaced only by a sharper step, or the last.</summary>
        public bool Stale { get; set; }
    }
}

/// <summary>
/// The workers loading every <see cref="ThumbnailCache"/>'s steps: as many at once as the ⚙ menu's setting says,
/// each taking the step that comes first across the caches. See
/// workfiles/20261120-explorer-progressive-thumbnails.md § Scheduling.
/// </summary>
internal static class ThumbnailWorkers
{
    private static readonly object Lock = new();
    private static readonly List<ThumbnailCache> Caches = [];
    private static int _running;
    private static int _limit = ThumbnailSteps.DefaultWorkers;

    /// <summary>How many steps load at once, <see cref="ThumbnailSteps.MinWorkers"/> to <see cref="ThumbnailSteps.MaxWorkers"/>; the steps in flight finish.</summary>
    public static int Limit
    {
        get
        {
            lock (Lock)
            {
                return _limit;
            }
        }

        set
        {
            lock (Lock)
            {
                _limit = Math.Clamp(value, ThumbnailSteps.MinWorkers, ThumbnailSteps.MaxWorkers);
            }

            Kick();
        }
    }

    public static void Register(ThumbnailCache cache)
    {
        lock (Lock)
        {
            Caches.Add(cache);
        }
    }

    public static void Unregister(ThumbnailCache cache)
    {
        lock (Lock)
        {
            Caches.Remove(cache);
        }
    }

    /// <summary>Starts workers up to the limit; each stops once no step waits.</summary>
    public static void Kick()
    {
        int start;
        lock (Lock)
        {
            start = Math.Max(0, _limit - _running);
            _running += start;
        }

        for (int i = 0; i < start; i++)
        {
            Task.Run(Work);
        }
    }

    private static void Work()
    {
        while (true)
        {
            Action? job = null;
            lock (Lock)
            {
                if (_running <= _limit)
                {
                    ThumbnailCache? best = null;
                    (int, int, int)? first = null;
                    foreach (var cache in Caches)
                    {
                        if (cache.NextPriority() is { } priority && (first is null || priority.CompareTo(first.Value) < 0))
                        {
                            (best, first) = (cache, priority);
                        }
                    }

                    job = best?.Take();
                }

                if (job is null)
                {
                    _running--;

                    // The faces' last file decoded: its memory given back once nothing loads.
                    if (_running == 0)
                    {
                        FaceCrops.Release();
                    }

                    return;
                }
            }

            job();
        }
    }
}
