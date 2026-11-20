using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Composition;

namespace ImageGridFusion.UI;

/// <summary>
/// The previews of the Surfaces tab's thumbnails (workfiles/20261120-surface-thumbnails.md § The Preview): per first
/// image, look, cell size and interval, its frames drawn by <see cref="Compositor.DrawCell"/> at the thumbnail's size,
/// the Background aside. A still is drawn at once on the UI thread; a content that plays has its pages rendered and drawn
/// off the UI thread, one preview at a time, its current bitmap shown meanwhile. The window says which previews it still
/// wants (<see cref="Keep"/>); the others are released.
/// </summary>
internal sealed class SurfacePreviews : IDisposable
{
    private readonly Control _owner;
    private readonly Dictionary<Key, Entry> _entries = [];
    private readonly Queue<Entry> _queue = new();
    private readonly object _lock = new();
    private Task _worker = Task.CompletedTask;
    private bool _disposed;

    /// <param name="owner">The control a built frame repaints, on the UI thread.</param>
    public SurfacePreviews(Control owner) => this._owner = owner;

    /// <summary>A frame of a preview is built: the strip shows it at its next paint.</summary>
    public event EventHandler? FrameBuilt;

    /// <summary>One preview: an image, the look it is drawn with, the cell's size in device pixels, the interval in milliseconds.</summary>
    public readonly record struct Key(SourceImage Image, ImageLook Look, Size Cell, int Interval);

    /// <summary>
    /// The frame <paramref name="key"/>'s preview shows at <paramref name="tick"/>, created when first asked for;
    /// <c>null</c> when nothing can be drawn. Owned by the cache. UI thread only.
    /// </summary>
    public Bitmap? FrameAt(Key key, long tick)
    {
        if (key.Image.IsDisposed || key.Cell.Width < 1 || key.Cell.Height < 1)
        {
            return null;
        }

        if (!this._entries.TryGetValue(key, out var entry))
        {
            entry = this.Create(key);
            this._entries[key] = entry;
        }

        return entry.FrameAt(tick);
    }

    /// <summary>Releases every preview but those of <paramref name="wanted"/>, a preview still being built cancelled.</summary>
    public void Keep(IReadOnlyCollection<Key> wanted)
    {
        foreach (var key in this._entries.Keys.Where(k => !wanted.Contains(k)).ToList())
        {
            this._entries[key].Dispose();
            this._entries.Remove(key);
        }
    }

    public void Dispose()
    {
        this._disposed = true;
        foreach (var entry in this._entries.Values)
        {
            entry.Dispose();
        }

        this._entries.Clear();
    }

    /// <summary>
    /// The preview of <paramref name="key"/>: a still drawn now; a content that plays its current bitmap drawn now, its pages
    /// — one per time of <see cref="SurfacePreview.Times"/> from its starting point, within its played part at its speed —
    /// queued for the worker.
    /// </summary>
    private Entry Create(Key key)
    {
        var image = key.Image;
        var look = key.Look;
        var pages = image.DrawnPages ?? image.Pages;
        if (pages?.LayoutZoom is { } layoutZoom && look.Crop is null)
        {
            look = look.WithZoomLaidOut(layoutZoom);
        }

        look = look.WithBackground(null);
        Bitmap? now = null;
        try
        {
            now = Draw(image.ShownBitmap, image.BandColor, look, image.Sharpening, key.Cell);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ExternalException or OutOfMemoryException)
        {
            // A bitmap gone meanwhile: the preview stays empty until it is asked for again.
        }

        if (!image.IsAnimated || pages is null)
        {
            return new Entry(now, [], pages, image.BandColor, look, image.Sharpening, key.Cell);
        }

        int[] pageAt = image.Plays
            ? [.. SurfacePreview.Times(image.LoopLength, key.Interval).Select(t => pages.PageAt(image.ContentTime(image.StartTime + t)))]
            : [image.StartPage];
        var entry = new Entry(now, pageAt, pages, image.BandColor, look, image.Sharpening, key.Cell);
        lock (this._lock)
        {
            this._queue.Enqueue(entry);
            if (this._worker.IsCompleted)
            {
                this._worker = Task.Run(this.Work);
            }
        }

        return entry;
    }

    /// <summary>Builds the queued previews one after the other, each frame telling the owner.</summary>
    private void Work()
    {
        while (true)
        {
            Entry entry;
            lock (this._lock)
            {
                if (!this._queue.TryDequeue(out entry!))
                {
                    return;
                }
            }

            while (entry.BuildNext())
            {
                this.Tell();
            }
        }
    }

    private void Tell()
    {
        if (this._disposed || this._owner.IsDisposed || !this._owner.IsHandleCreated)
        {
            return;
        }

        try
        {
            this._owner.BeginInvoke(() =>
            {
                if (!this._disposed)
                {
                    this.FrameBuilt?.Invoke(this, EventArgs.Empty);
                }
            });
        }
        catch (InvalidOperationException)
        {
            // The window closing.
        }
    }

    /// <summary><paramref name="source"/> drawn with <paramref name="look"/> into a cell of <paramref name="cell"/>, transparent around the image.</summary>
    private static Bitmap Draw(Bitmap source, BandColor band, ImageLook look, double sharpening, Size cell)
    {
        var bitmap = new Bitmap(cell.Width, cell.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            Compositor.DrawCell(g, new Frame(source, band, look, TimeSpan.Zero, sharpening), new Rectangle(Point.Empty, cell));
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>
    /// One preview's frames: its bitmap when created, then the frames of its pages as the worker draws them, in order, a
    /// page shown at several times drawn once.
    /// </summary>
    private sealed class Entry(Bitmap? now, int[] pages, PageSource? source, BandColor band, ImageLook look, double sharpening, Size cell) : IDisposable
    {
        private readonly Bitmap?[] _frames = new Bitmap?[pages.Length];
        private readonly Dictionary<int, Bitmap> _byPage = [];
        private volatile int _built;
        private volatile bool _disposed;

        /// <summary>The frame at <paramref name="tick"/>: the last one built up to it, else the bitmap the preview was created with.</summary>
        public Bitmap? FrameAt(long tick)
        {
            if (pages.Length == 0)
            {
                return now;
            }

            int index = Math.Min(SurfacePreview.FrameAt(tick, pages.Length), this._built - 1);
            return index >= 0 ? this._frames[index] : now;
        }

        /// <summary>Draws the next frame, off the UI thread; <c>false</c> once every frame is drawn, the preview released or its source gone.</summary>
        public bool BuildNext()
        {
            int index = this._built;
            if (this._disposed || index >= pages.Length || source is null)
            {
                return false;
            }

            int page = pages[index];
            Bitmap frame;
            lock (this._byPage)
            {
                this._byPage.TryGetValue(page, out frame!);
            }

            if (frame is null)
            {
                try
                {
                    using var rendered = source.Render(page);
                    frame = Draw(rendered, band, look, sharpening, cell);
                }
                catch (Exception)
                {
                    // The content released meanwhile, or a page that cannot be read: the preview stops where it is.
                    return false;
                }

                lock (this._byPage)
                {
                    if (this._disposed)
                    {
                        frame.Dispose();
                        return false;
                    }

                    this._byPage[page] = frame;
                }
            }

            this._frames[index] = frame;
            this._built = index + 1;
            return true;
        }

        public void Dispose()
        {
            this._disposed = true;
            now?.Dispose();
            lock (this._byPage)
            {
                foreach (var frame in this._byPage.Values)
                {
                    frame.Dispose();
                }

                this._byPage.Clear();
            }
        }
    }
}
