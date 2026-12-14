using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using ImageGridFusion.Composition;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.UI;

/// <summary>
/// One menu entry's icon (workfiles/20261029-menu-icons.md): drawn at the size asked for, kept per size.
/// </summary>
internal sealed class UiIcon
{
    // The emoji icons not drawn yet while drawing is deferred, each with the copies handed out meanwhile — filled in place
    // once drawn (workfiles/20261105-initial-load-speed.md § C).
    private static readonly Lock DeferredLock = new();
    private static readonly List<(UiIcon Icon, int Size)> Deferred = [];

    private readonly Func<int, Bitmap> _draw;
    private readonly string? _glyph;
    private readonly Dictionary<int, Bitmap> _drawn = [];
    private readonly Dictionary<int, List<WeakReference<Bitmap>>> _blankCopies = [];

    private UiIcon(Func<int, Bitmap> draw, string? glyph = null)
    {
        this._draw = draw;
        this._glyph = glyph;
    }

    /// <summary>
    /// While set — the main window not shown yet —, an emoji icon the cache does not hold is handed out blank and drawn
    /// by <see cref="DrawDeferred"/>, so its drawing never delays the window (workfiles/20261105-initial-load-speed.md § C).
    /// </summary>
    public static bool Deferring { get; set; }

    /// <summary>The icon at <paramref name="size"/> device pixels, a copy the caller owns.</summary>
    public Bitmap Copy(int size)
    {
        var copy = new Bitmap(this.At(size));
        lock (DeferredLock)
        {
            if (this._blankCopies.TryGetValue(size, out var copies))
            {
                copies.Add(new WeakReference<Bitmap>(copy));
            }
        }

        return copy;
    }

    /// <summary>A Segoe UI Emoji glyph in its own colors, which only Direct2D draws (RULES.md § Layers).</summary>
    public static UiIcon Emoji(string glyph) => new(size => DrawEmoji(glyph, size), glyph);

    /// <summary>An icon the app already draws for that meaning.</summary>
    public static UiIcon Drawn(Func<int, Bitmap> draw) => new(draw);

    /// <summary>
    /// The icon at <paramref name="size"/> device pixels, shared: the caller copies it. An emoji is read from the
    /// <see cref="IconCache"/> when it holds it, else drawn and kept there — or, while <see cref="Deferring"/>, handed out
    /// blank and drawn later.
    /// </summary>
    public Bitmap At(int size)
    {
        if (this._drawn.TryGetValue(size, out var bitmap))
        {
            return bitmap;
        }

        if (this._glyph is null)
        {
            bitmap = this._draw(size);
        }
        else if (IconCache.Default.TryRead(this._glyph, size) is { } cached)
        {
            bitmap = cached;
        }
        else if (Deferring)
        {
            bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            lock (DeferredLock)
            {
                Deferred.Add((this, size));
                this._blankCopies[size] = [];
            }
        }
        else
        {
            bitmap = this._draw(size);
            _ = IconCache.Default.Write(this._glyph, size, bitmap);
        }

        this._drawn[size] = bitmap;
        return bitmap;
    }

    /// <summary>
    /// Ends <see cref="Deferring"/>: every emoji icon handed out blank is drawn, kept in the cache, and painted into the
    /// shared bitmap and every copy still alive — the controls showing them repaint them as they are. Returns how many were
    /// drawn; the caller repaints its window, and gives again the icons a control copied for itself (a split button's list).
    /// </summary>
    public static int DrawDeferred()
    {
        List<(UiIcon Icon, int Size)> deferred;
        lock (DeferredLock)
        {
            Deferring = false;
            deferred = [.. Deferred];
            Deferred.Clear();
        }

        foreach (var (icon, size) in deferred)
        {
            using var drawn = icon._draw(size);
            _ = IconCache.Default.Write(icon._glyph!, size, drawn);
            List<WeakReference<Bitmap>> copies;
            lock (DeferredLock)
            {
                copies = icon._blankCopies.Remove(size, out var list) ? list : [];
            }

            PaintOver(icon._drawn[size], drawn);
            foreach (var reference in copies)
            {
                if (reference.TryGetTarget(out var copy))
                {
                    PaintOver(copy, drawn);
                }
            }
        }

        return deferred.Count;
    }

    // The blank bitmap given the icon's pixels; a copy its control disposed meanwhile is left.
    private static void PaintOver(Bitmap blank, Bitmap drawn)
    {
        try
        {
            using var g = Graphics.FromImage(blank);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(drawn, 0, 0);
        }
        catch (ArgumentException)
        {
            // Disposed: its control holds another one now.
        }
    }

    private static readonly LayerTextStyle EmojiStyle = new("Segoe UI Emoji", false, Color.Black, false, Color.Black, 0, false, Color.Black, 0);

    /// <summary>
    /// How many times the icon's side the glyph is drawn at before it is scaled down: enough for a smooth reduction, far
    /// fewer pixels than a text layer's <see cref="TextRaster.EmSize"/> (workfiles/20261105-initial-load-speed.md § A).
    /// </summary>
    public const int Oversampling = 4;

    /// <summary>The em size an icon of <paramref name="size"/> device pixels is drawn at.</summary>
    public static float EmFor(int size) => Math.Max(48, size * Oversampling);

    /// <summary>The glyph drawn by <see cref="TextRaster"/> at <see cref="EmFor"/>, its ink fitted into a square of <paramref name="size"/>.</summary>
    internal static Bitmap DrawEmoji(string glyph, int size, float? em = null)
    {
        var (large, _) = TextRaster.Render(glyph, EmojiStyle, em: em ?? EmFor(size));
        using (large)
        {
            var ink = InkBounds(large);
            var bitmap = new Bitmap(size, size);
            using var g = Graphics.FromImage(bitmap);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            float scale = size / (float)Math.Max(ink.Width, ink.Height);
            float w = ink.Width * scale, h = ink.Height * scale;
            g.DrawImage(large, new RectangleF((size - w) / 2, (size - h) / 2, w, h), ink, GraphicsUnit.Pixel);
            return bitmap;
        }
    }

    /// <summary>The smallest rectangle holding every pixel of <paramref name="bitmap"/> that is not transparent.</summary>
    private static Rectangle InkBounds(Bitmap bitmap)
    {
        var whole = new Rectangle(Point.Empty, bitmap.Size);
        var data = bitmap.LockBits(whole, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int left = whole.Width, top = whole.Height, right = -1, bottom = -1;
            var row = new int[whole.Width];
            for (int y = 0; y < whole.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < row.Length; x++)
                {
                    if ((row[x] >>> 24) > 8)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                }
            }

            return right < 0 ? whole : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}

/// <summary>
/// The icons of the menus' entries, the tabs, the buttons and the drop-downs (workfiles/20261029-menu-icons.md,
/// RULES.md § Icons): one per action, shared by every control showing it — an emoji in full color, the app's
/// drawing kept where no emoji says the thing. A menu entry gets its icon with <see cref="Set"/>, drawn at the
/// menu's size in device pixels each time a menu given to <see cref="Attach"/> opens; a button with
/// <see cref="SetImage"/>, a drop-down's entry with <see cref="DrawItem"/> — so they stay crisp at any DPI.
/// </summary>
internal static class UiIcons
{
    // An icon's side in logical pixels, Windows' own.
    public const int LogicalSize = 16;

    public static readonly UiIcon Language = UiIcon.Emoji("\U0001F310");
    public static readonly UiIcon StartWithWindows = UiIcon.Emoji("\U0001F680");
    public static readonly UiIcon TwitterCorners = UiIcon.Drawn(EffectIcons.Borders);
    public static readonly UiIcon Video = UiIcon.Emoji("\U0001F3AC");
    public static readonly UiIcon Guides = UiIcon.Emoji("\U0001F4CF");
    public static readonly UiIcon GapBars = UiIcon.Emoji("\U0001F4D0");
    public static readonly UiIcon Folder = UiIcon.Emoji("\U0001F4C1");

    // The ⚙ menu's subject submenus (RULES.md § Settings Menu); File explorer takes Folder, the base folder its own.
    public static readonly UiIcon SettingsGrid = UiIcon.Emoji("\U0001F5BC️");
    public static readonly UiIcon BaseFolder = UiIcon.Emoji("\U0001F3E0");
    public static readonly UiIcon Analysis = UiIcon.Emoji("\U0001F50E");
    public static readonly UiIcon OnlineServices = UiIcon.Emoji("\U0001F4E1");

    // The secondary sources (workfiles/20261105-secondary-file-sources.md): the ⚙ menu's entry, its window's buttons.
    public static readonly UiIcon SecondarySources = UiIcon.Emoji("\U0001F5C4️");
    public static readonly UiIcon AddSource = UiIcon.Emoji("➕");
    public static readonly UiIcon RemoveSource = UiIcon.Emoji("➖");

    // The download history (workfiles/20261120-download-history.md): its view and ⚙ submenu, a tile's removal, the clearing.
    public static readonly UiIcon DownloadHistory = UiIcon.Emoji("🕘");
    public static readonly UiIcon RemoveDownload = UiIcon.Emoji("➖");
    public static readonly UiIcon ClearDownloads = UiIcon.Emoji("🧹");

    // Save to <folder> (workfiles/20261121-save-to-default-folder.md): the entry and the ⚙ submenu, a kind's choice and
    // its forgetting, the kinds without an icon of their own (Video and Gif are shared).
    public static readonly UiIcon SaveToDefault = UiIcon.Emoji("📥");
    public static readonly UiIcon ChooseDownloadFolder = UiIcon.Emoji("📂");
    public static readonly UiIcon ForgetDownloadFolder = UiIcon.Emoji("🧹");
    public static readonly UiIcon KindGifVideo = UiIcon.Emoji("📼");
    public static readonly UiIcon KindImage = UiIcon.Emoji("🖼️");
    public static readonly UiIcon KindAudio = UiIcon.Emoji("🎵");
    public static readonly UiIcon Pages = UiIcon.Emoji("\U0001F4C4");

    // The tiles' progressive pictures (workfiles/20261120-explorer-progressive-thumbnails.md): their steps, their workers.
    public static readonly UiIcon ThumbnailSteps = UiIcon.Emoji("\U0001FA9C");
    public static readonly UiIcon ThumbnailWorkers = UiIcon.Emoji("\U0001F477");

    // The Thumbnails pass (workfiles/20261120-explorer-faster-thumbnails.md): the tiles' pictures made ahead.
    public static readonly UiIcon ThumbnailsPass = UiIcon.Emoji("\U0001F3B4");
    public static readonly UiIcon Download = UiIcon.Emoji("⬇️");
    public static readonly UiIcon ComponentUpdates = UiIcon.Emoji("\U0001F4E6");

    // The memory readout and the ⚙ Memory submenu (workfiles/20261120-engines-memory-unload.md).
    public static readonly UiIcon Memory = UiIcon.Emoji("\U0001F9E0");
    public static readonly UiIcon UnloadEngines = UiIcon.Emoji("⏏️");
    public static readonly UiIcon ComponentInfo = UiIcon.Emoji("ℹ️");
    public static readonly UiIcon CheckComponents = UiIcon.Emoji("\U0001F504");
    public static readonly UiIcon UpdateComponent = UiIcon.Emoji("⬆️");
    public static readonly UiIcon BackToVersion = UiIcon.Emoji("↩️");
    public static readonly UiIcon Uninstall = UiIcon.Emoji("\U0001F5D1️");
    public static readonly UiIcon TextRead = UiIcon.Emoji("\U0001F4DD");
    public static readonly UiIcon Rebuild = UiIcon.Emoji("\U0001F504");
    public static readonly UiIcon OcrResultStyle = UiIcon.Emoji("↪️");
    public static readonly UiIcon CurvedArrow = UiIcon.Emoji("⤴️");
    public static readonly UiIcon Thickness = UiIcon.Emoji("➖");
    public static readonly UiIcon People = UiIcon.Emoji("\U0001F468‍\U0001F9B0");
    public static readonly UiIcon Group = UiIcon.Emoji("\U0001F465");
    public static readonly UiIcon Forget = UiIcon.Emoji("\U0001F5D1️");
    public static readonly UiIcon Tags = UiIcon.Emoji("\U0001F3F7️");
    public static readonly UiIcon Strictness = UiIcon.Emoji("\U0001F39A️");
    public static readonly UiIcon Caption = UiIcon.Emoji("\U0001F4A1");
    public static readonly UiIcon Translate = UiIcon.Emoji("\U0001F310");
    public static readonly UiIcon OpenFolder = UiIcon.Emoji("\U0001F4C2");
    public static readonly UiIcon Keyboard = UiIcon.Emoji("⌨️");
    public static readonly UiIcon Gif = UiIcon.Emoji("\U0001F39E️");
    public static readonly UiIcon Share = UiIcon.Emoji("\U0001F4E4");
    public static readonly UiIcon Png = UiIcon.Emoji("\U0001F5BC️");
    public static readonly UiIcon LastVideo = UiIcon.Emoji("\U0001F558");
    public static readonly UiIcon VideoEncoder = UiIcon.Emoji("\U0001F39B️");
    public static readonly UiIcon ExportSpeed = UiIcon.Emoji("⚡");
    public static readonly UiIcon FindSimilar = UiIcon.Emoji("\U0001F50D");
    public static readonly UiIcon Rename = UiIcon.Emoji("✏️");
    public static readonly UiIcon Hide = UiIcon.Emoji("\U0001F648");
    public static readonly UiIcon Unhide = UiIcon.Emoji("\U0001F441️");
    public static readonly UiIcon Unmerge = UiIcon.Emoji("✂️");
    public static readonly UiIcon NotThisPerson = UiIcon.Emoji("\U0001F6AB");
    public static readonly UiIcon Copy = UiIcon.Emoji("\U0001F4CB");
    public static readonly UiIcon CopyPath = UiIcon.Emoji("\U0001F517");
    public static readonly UiIcon ReplaceStyle = UiIcon.Emoji("\U0001F4E5");
    public static readonly UiIcon Quit = UiIcon.Emoji("\U0001F6AA");
    public static readonly UiIcon DuplicateLayer = UiIcon.Drawn(size => EffectIcons.Layer(size, EffectIcons.LayerAction.Duplicate));
    public static readonly UiIcon DeleteLayer = UiIcon.Emoji("❌");

    // The tabs (Iteration 8): an emoji where one says the effect, its drawing kept otherwise.
    public static readonly UiIcon Background = UiIcon.Emoji("\U0001F5BC️");
    public static readonly UiIcon Crop = UiIcon.Drawn(EffectIcons.Crop);
    public static readonly UiIcon Cutout = UiIcon.Emoji("✂️");
    public static readonly UiIcon Upscale = UiIcon.Emoji("\U0001F199");
    public static readonly UiIcon Zoom = UiIcon.Emoji("\U0001F50D");
    public static readonly UiIcon Animations = UiIcon.Emoji("✨");
    public static readonly UiIcon Rotate = UiIcon.Emoji("\U0001F503");
    public static readonly UiIcon Flip = UiIcon.Emoji("\U0001FA9E");
    public static readonly UiIcon Frames = UiIcon.Emoji("\U0001F39E️");
    public static readonly UiIcon Colors = UiIcon.Emoji("\U0001F3A8");
    public static readonly UiIcon Blur = UiIcon.Emoji("\U0001F4A7");
    public static readonly UiIcon Volume = UiIcon.Emoji("\U0001F50A");
    public static readonly UiIcon Soundtrack = UiIcon.Emoji("\U0001F3B5");
    public static readonly UiIcon GridBackground = UiIcon.Emoji("\U0001F304");
    public static readonly UiIcon Cascade = UiIcon.Emoji("⏭️");
    public static readonly UiIcon Layers = UiIcon.Emoji("\U0001F4D1");

    // The Surfaces tab and its buttons (workfiles/20261106-surface-cascade.md § UI).
    public static readonly UiIcon Surfaces = UiIcon.Emoji("\U0001F5C2️");
    public static readonly UiIcon AddSurface = UiIcon.Emoji("➕");
    public static readonly UiIcon DuplicateSurface = UiIcon.Emoji("\U0001F4CB");
    public static readonly UiIcon DeleteSurface = UiIcon.Emoji("\U0001F5D1️");
    public static readonly UiIcon SurfaceEarlier = UiIcon.Emoji("◀️");
    public static readonly UiIcon SurfaceLater = UiIcon.Emoji("▶️");
    public static readonly UiIcon SurfacePreviewAnimation = UiIcon.Emoji("\U0001F39E️");
    public static readonly UiIcon Preset = UiIcon.Emoji("⭐");
    public static readonly UiIcon Reset = UiIcon.Emoji("↩️");

    /// <summary>
    /// The icon of <paramref name="effect"/>: its tab's, and its icon in the effects strip
    /// (workfiles/20261120-active-effects-visible.md § The Strip). Emoji first; Crop's drawing kept, no emoji saying it.
    /// </summary>
    public static UiIcon Effect(ImageEffect effect) => effect switch
    {
        ImageEffect.Background => Background,
        ImageEffect.Crop => Crop,
        ImageEffect.Cutout => Cutout,
        ImageEffect.Upscale => Upscale,
        ImageEffect.Zoom => Zoom,
        ImageEffect.Animations => Animations,
        ImageEffect.Rotate => Rotate,
        ImageEffect.Flip => Flip,
        ImageEffect.Frames => Frames,
        ImageEffect.Colors => Colors,
        ImageEffect.Volume => Volume,
        _ => Blur,
    };

    // The layer list's buttons.
    public static readonly UiIcon AddImage = UiIcon.Emoji("\U0001F5BC️");
    public static readonly UiIcon AddText = UiIcon.Emoji("\U0001F524");
    public static readonly UiIcon CopyLayer = UiIcon.Emoji("\U0001F4C4");
    public static readonly UiIcon Edit = UiIcon.Emoji("✏️");
    public static readonly UiIcon Done = UiIcon.Emoji("✅");
    public static readonly UiIcon ToBack = UiIcon.Emoji("⏬");
    public static readonly UiIcon Lower = UiIcon.Emoji("\U0001F53D");
    public static readonly UiIcon Raise = UiIcon.Emoji("\U0001F53C");
    public static readonly UiIcon ToFront = UiIcon.Emoji("⏫");

    // The buttons of the bottom bar, the transport and the file explorer.
    public static readonly UiIcon ClearAll = UiIcon.Emoji("\U0001F9F9");
    public static readonly UiIcon Settings = UiIcon.Emoji("⚙️");
    public static readonly UiIcon Save = UiIcon.Emoji("\U0001F4BE");
    public static readonly UiIcon SaveUpscaled = UiIcon.Emoji("\U0001F4BE");
    public static readonly UiIcon Play = UiIcon.Emoji("▶️");
    public static readonly UiIcon Pause = UiIcon.Emoji("⏸️");
    public static readonly UiIcon FitToSoundtrack = UiIcon.Emoji("\U0001F3BC");
    public static readonly UiIcon RangeAuto = UiIcon.Emoji("\U0001F501");
    public static readonly UiIcon FormatAutoFit = UiIcon.Emoji("\U0001FA84");
    public static readonly UiIcon ByName = UiIcon.Emoji("\U0001F520");
    public static readonly UiIcon Rescan = UiIcon.Emoji("\U0001F504");
    public static readonly UiIcon Collapse = UiIcon.Emoji("⏩");
    public static readonly UiIcon Expand = UiIcon.Emoji("⏪");
    public static readonly UiIcon Clear = UiIcon.Emoji("✖️");
    public static readonly UiIcon Thumbnails = UiIcon.Emoji("\U0001F533");
    public static readonly UiIcon Details = UiIcon.Emoji("\U0001F4C3");
    public static readonly UiIcon FolderGroups = UiIcon.Emoji("🗂️");
    public static readonly UiIcon SearchGroups = UiIcon.Emoji("🗃️");

    // The file explorer's name groups, in the ⚙ menu's groups submenu.
    public static readonly UiIcon Series = UiIcon.Emoji("\U0001F4DA");
    public static readonly UiIcon Camera = UiIcon.Emoji("\U0001F4F7");
    public static readonly UiIcon Screenshots = UiIcon.Emoji("🖥️");
    public static readonly UiIcon Messaging = UiIcon.Emoji("\U0001F4AC");
    public static readonly UiIcon Ai = UiIcon.Emoji("\U0001F916");
    public static readonly UiIcon Sources = UiIcon.Emoji("\U0001F310");
    public static readonly UiIcon DetectedSources = UiIcon.Emoji("\U0001F52D");
    public static readonly UiIcon GenericNames = UiIcon.Emoji("🗒️");
    public static readonly UiIcon Identifiers = UiIcon.Emoji("\U0001F194");
    public static readonly UiIcon ShortCodes = UiIcon.Emoji("\U0001F523");
    public static readonly UiIcon DateStamps = UiIcon.Emoji("🗓️");
    public static readonly UiIcon Timestamps = UiIcon.Emoji("⏱️");
    public static readonly UiIcon Numbers = UiIcon.Emoji("\U0001F522");

    // The online libraries (workfiles/20261105-online-library-giphy.md, workfiles/20261105-giphy-gif-sticker-views.md):
    // the GIPHY views and their ⚙ submenu, their trending, their key and their content rating.
    public static readonly UiIcon OnlineLibrary = UiIcon.Emoji("\U0001F30D");
    public static readonly UiIcon Trending = UiIcon.Emoji("\U0001F525");
    public static readonly UiIcon ApiKey = UiIcon.Emoji("\U0001F511");
    public static readonly UiIcon ContentRating = UiIcon.Emoji("\U0001F51E");

    // The X account (workfiles/20261114-x-account-login.md § ⚙ Menu): its submenu, signing in, signing out.
    public static readonly UiIcon XAccount = UiIcon.Emoji("\U0001F464");
    public static readonly UiIcon XSignIn = UiIcon.Emoji("\U0001F510");
    public static readonly UiIcon XSignOut = UiIcon.Emoji("\U0001F6AA");

    // The drop-downs' entries.
    public static readonly UiIcon Favorites = UiIcon.Emoji("❤️");
    public static readonly UiIcon Date = UiIcon.Emoji("\U0001F4C5");
    public static readonly UiIcon FileSize = UiIcon.Emoji("\U0001F4E6");

    /// <summary>The app's own icon, at the size's frame.</summary>
    public static readonly UiIcon App = UiIcon.Drawn(size =>
    {
        using var icon = AppIcon.Load();
        using var sized = new Icon(icon, size, size);
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawIcon(sized, new Rectangle(0, 0, size, size));
        return bitmap;
    });

    /// <summary>
    /// Shows <paramref name="icon"/> on <paramref name="button"/> at <paramref name="size"/> device pixels, before its
    /// text when it has one — its own copy, the previous image disposed. A button sized to its content showing its
    /// icon alone stretches to its row's height (Iteration 12).
    /// </summary>
    public static void SetImage(ButtonBase button, UiIcon icon, int size)
    {
        var previous = button.Image;
        button.Image = icon.Copy(size);
        button.ImageAlign = string.IsNullOrEmpty(button.Text) ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
        button.TextImageRelation = string.IsNullOrEmpty(button.Text) ? TextImageRelation.Overlay : TextImageRelation.ImageBeforeText;
        previous?.Dispose();
        if (button.AutoSize && string.IsNullOrEmpty(button.Text))
        {
            // As tall as its row, as the split buttons' arrows were: its neighbours' text sets the height.
            button.Anchor |= AnchorStyles.Top | AnchorStyles.Bottom;
        }
    }

    /// <summary>
    /// An owner-drawn drop-down's entry: <paramref name="icon"/> then <paramref name="text"/>, the icon at the control's
    /// DPI, greyed while it is disabled.
    /// </summary>
    public static void DrawItem(ComboBox box, DrawItemEventArgs e, UiIcon icon, string text)
    {
        e.DrawBackground();
        bool disabled = (e.State & DrawItemState.Disabled) != 0 || !box.Enabled;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var textColor = disabled ? SystemColors.GrayText : selected ? SystemColors.HighlightText : e.ForeColor;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        int size = box.LogicalToDeviceUnits(LogicalSize), gap = box.LogicalToDeviceUnits(3);
        var bounds = e.Bounds;
        int x = bounds.X + gap;
        DrawIcon(e.Graphics, icon.At(size), new Point(x, bounds.Y + (bounds.Height - size) / 2), disabled);
        x += size + gap;
        TextRenderer.DrawText(e.Graphics, text, e.Font ?? box.Font, new Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x), bounds.Height), textColor, flags);

        e.DrawFocusRectangle();
    }

    private static void DrawIcon(Graphics g, Image icon, Point at, bool disabled)
    {
        if (disabled)
        {
            ControlPaint.DrawImageDisabled(g, icon, at.X, at.Y, Color.Transparent);
        }
        else
        {
            g.DrawImage(icon, new Rectangle(at, icon.Size));
        }
    }

    // Each entry's icon, and the size its image was drawn at.
    private static readonly ConditionalWeakTable<ToolStripItem, Shown> Entries = new();

    private sealed class Shown(UiIcon icon)
    {
        public UiIcon Icon { get; } = icon;

        public int Size { get; set; }
    }

    /// <summary>Gives <paramref name="item"/> its icon, drawn when its menu opens.</summary>
    public static void Set(ToolStripItem item, UiIcon icon)
    {
        var shown = new Shown(icon);
        Entries.AddOrUpdate(item, shown);
        item.ImageScaling = ToolStripItemImageScaling.None;
        item.Disposed += (_, _) =>
        {
            if (shown.Size != 0)
            {
                item.Image?.Dispose();
            }
        };
    }

    /// <summary>Draws the icons of <paramref name="menu"/>'s entries, its submenus' included, as it opens.</summary>
    public static void Attach(ToolStripDropDown menu) => menu.Opening += (_, _) => Apply(menu.Items, SizeFor(menu));

    // The size in device pixels on the screen the menu opens on: its source control's, else its own.
    private static int SizeFor(ToolStripDropDown menu)
    {
        int dpi = (menu as ContextMenuStrip)?.SourceControl?.DeviceDpi ?? menu.DeviceDpi;
        return (int)Math.Round(LogicalSize * dpi / 96.0);
    }

    private static void Apply(ToolStripItemCollection items, int size)
    {
        foreach (ToolStripItem item in items)
        {
            if (Entries.TryGetValue(item, out var shown) && shown.Size != size)
            {
                // A copy per entry: an entry disposed may take its image with it.
                DropImage(item);
                item.Image = shown.Icon.Copy(size);
                shown.Size = size;
            }

            if (item is ToolStripDropDownItem { HasDropDownItems: true } parent)
            {
                Apply(parent.DropDownItems, size);
            }
        }
    }

    private static void DropImage(ToolStripItem item)
    {
        if (Entries.TryGetValue(item, out var shown) && shown.Size != 0)
        {
            var image = item.Image;
            item.Image = null;
            image?.Dispose();
            shown.Size = 0;
        }
    }
}
