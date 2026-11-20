using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ImageGridFusion.Composition;

/// <summary>
/// What a cell shows: a bitmap, what colors its bands, the actions on the image, if any, and the
/// <see cref="Time"/> on the clock of the grid the motion of its Animations effect is drawn at — 0, its
/// starting state, for a still export. <see cref="Sharpening"/> is how many times its unzoomed
/// resolution the bitmap was rendered at (<see cref="PageSource.Sharpening"/>); <see cref="Sharpens"/>,
/// whether its content renders again at any resolution (<see cref="PageSource.Sharpens"/>).
/// </summary>
public readonly record struct Frame(Bitmap Bitmap, BandColor BandColor, ImageLook? Look = null, TimeSpan Time = default, double Sharpening = 1, bool Sharpens = false)
{
    /// <summary>Size of the image as drawn: its crop's kept part, rotated by its look — what the fitting rule reads.</summary>
    public Size Size => (Look ?? ImageLook.None).Shown(Bitmap.Size);

    /// <summary>What the canvas sizing reads: <see cref="Size"/> at the unzoomed resolution, so a sharper page never widens the export on its own.</summary>
    public SizedImage Sizing => new(Unsharpened(this.Size, this.Sharpening), this.Look ?? ImageLook.None, this.Sharpens);

    public static Size Unsharpened(Size size, double sharpening) => sharpening <= 1
        ? size
        : new Size(Math.Max(1, (int)Math.Round(size.Width / sharpening)), Math.Max(1, (int)Math.Round(size.Height / sharpening)));
}

/// <summary>A layer as drawn: its frame, and where it stands on the grid (workfiles/20261029-layers.md).</summary>
public readonly record struct LayerFrame(Frame Frame, LayerPlacement Place);

/// <summary>Draws the images into their cells, at full resolution or at any preview size.</summary>
public static class Compositor
{
    [ThreadStatic]
    private static ImageAttributes? _tileFlip;

    /// <summary>
    /// Attributes mirroring the edges (TileFlipXY avoids the semi-transparent halo GDI+ leaves on the
    /// edges of scaled images), one per thread — GDI+ objects are used from one thread at a time — so a
    /// cell drawn at every frame allocates none (workfiles/20261010-optimisation-lack-of-memory.md § 4.1).
    /// </summary>
    internal static ImageAttributes TileFlipAttributes
    {
        get
        {
            if (_tileFlip is null)
            {
                _tileFlip = new ImageAttributes();
                _tileFlip.SetWrapMode(WrapMode.TileFlipXY);
            }

            return _tileFlip;
        }
    }

    /// <summary>Renders the final image at <paramref name="ratio"/>, at the size given by <see cref="CanvasSizer"/> — <paramref name="exact"/>'s with the Custom format's exact pixels.</summary>
    public static Bitmap Render(IReadOnlyList<SourceImage> images, GridLayout? layout, double ratio, GridBorders? borders = null, SeamFade? seams = null, int maxLongSide = CanvasSizer.MaxLongSide, GridLayers? layers = null, GridBackground? background = null, Size? exact = null) =>
        Render(
            images.Select(i => new Frame(i.DrawnBitmap, i.BandColor, i.DrawnLook, Sharpening: i.Sharpening, Sharpens: i.Sharpens)).ToList(),
            layout,
            ratio,
            borders,
            seams,
            maxLongSide,
            layers?.Items.Select(l => new LayerFrame(l.FrameAt(TimeSpan.Zero), l.Place)).ToList(),
            background,
            background?.Image?.FrameAt(TimeSpan.Zero),
            exact);

    /// <summary>
    /// Renders frames at <paramref name="ratio"/>, at the size given by <see cref="CanvasSizer"/>, its longer
    /// side at most <paramref name="maxLongSide"/>; frame i goes into cell i, the <paramref name="layers"/>
    /// over them — they never size the canvas. With an alpha channel, transparent where a cell, or the gap
    /// between the cells, has no fill — none while the Grid <paramref name="background"/> is on: a PNG keeps it.
    /// With the Custom format's <paramref name="exact"/> pixels, the canvas is that size, reduced to the cap.
    /// </summary>
    public static Bitmap Render(IReadOnlyList<Frame> frames, GridLayout? layout, double ratio, GridBorders? borders = null, SeamFade? seams = null, int maxLongSide = CanvasSizer.MaxLongSide, IReadOnlyList<LayerFrame>? layers = null, GridBackground? background = null, BackgroundFrame? backgroundImage = null, Size? exact = null)
    {
        // A grid holding layers only is sized by them, transparent around them (workfiles/20261029-layers.md, Iteration 12);
        // one holding the Grid background's image alone, by it (workfiles/20261104-grid-background-image.md § Drawing).
        var canvas = CanvasSizer.For(frames, layout, ratio, borders, maxLongSide, layers, background is null ? null : backgroundImage, exact);
        var bitmap = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        Draw(g, frames, layout, canvas, borders, seams, layers: layers, background: background, backgroundImage: backgroundImage);
        return bitmap;
    }

    /// <summary>The cells as drawn on <paramref name="canvas"/>: the layout's, shrunk by the gap of <paramref name="borders"/>.</summary>
    public static Rectangle[] Cells(GridLayout layout, Size canvas, GridBorders? borders)
    {
        var slots = layout.Cells(canvas);
        return borders?.Inset(slots, canvas) ?? slots;
    }

    /// <summary>What an output without alpha shows of <paramref name="image"/>: its transparency flattened on white.</summary>
    public static Bitmap Flattened(Bitmap image)
    {
        var flat = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(flat);
        g.Clear(Color.White);
        g.DrawImageUnscaled(image, 0, 0);
        return flat;
    }

    /// <summary>
    /// <see cref="Flattened(Bitmap)"/>, downscaled so that its long edge is at most
    /// <paramref name="maxEdge"/> px, aspect ratio kept; never upscaled.
    /// </summary>
    public static Bitmap Flattened(Bitmap image, int maxEdge)
    {
        double scale = Math.Min(1.0, (double)maxEdge / Math.Max(image.Width, image.Height));
        if (scale >= 1.0)
        {
            return Flattened(image);
        }

        var size = new Size(Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
        var flat = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(flat);
        g.Clear(Color.White);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        // Edge pixels mirrored rather than blended with the outside, which would darken the borders.
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
        return flat;
    }

    /// <summary>
    /// The automatic background color of <paramref name="frame"/> in <paramref name="cell"/>: the band
    /// color of the part of the image shown, as <see cref="DrawCell"/> computes it, before black &amp; white.
    /// </summary>
    public static Color AutomaticBackground(Frame frame, Rectangle cell)
    {
        var look = frame.Look ?? ImageLook.None;
        var turned = FitCalculator.ComputeTurned(cell, frame.Size, look.ZoomAt(frame.Time, cell, frame.Size), look.FocusAt(frame.Time, cell, frame.Size), look.FineAngle);
        using var turn = turned.Transform();
        var source = Uncropped(turn is null ? turned.Fit.Source : TurnedPart(cell, turned.Fit, frame.Size, turn).Source, frame.Bitmap.Size, look);
        bool oriented = look is not { Rotation: 0, FlipX: false, FlipY: false };
        return frame.BandColor.For(oriented ? BitmapPart(frame.Bitmap.Size, look, source) : source, frame.Bitmap.Size);
    }

    /// <summary>
    /// Draws the grid in the rectangle (0, 0, canvas) of <paramref name="g"/>; image i goes into cell i of
    /// the layout, its motion at <paramref name="time"/> on the clock of the grid; <paramref name="fast"/> as
    /// <see cref="DrawCell"/> takes it. The preview's: each image from <see cref="SourceImage.ShownBitmap"/>, an
    /// enlargement reduced; the exports draw their own frames, at full resolution.
    /// </summary>
    public static void Draw(Graphics g, IReadOnlyList<SourceImage> images, GridLayout? layout, Size canvas, GridBorders? borders = null, TimeSpan time = default, SeamFade? seams = null, bool fast = false, GridLayers? layers = null, GridBackground? background = null) =>
        Draw(
            g,
            images.Select(i => new Frame(i.ShownBitmap, i.BandColor, i.DrawnLook, time, i.Sharpening, i.Sharpens)).ToList(),
            layout,
            canvas,
            borders,
            seams,
            fast,
            layers?.Items.Select(l => new LayerFrame(l.FrameAt(time), l.Place)).ToList(),
            background,
            background?.Image?.ShownFrameAt(time));

    /// <summary>
    /// Draws the grid in the rectangle (0, 0, canvas) of <paramref name="g"/>; frame i goes into cell i of
    /// the layout. The Grid background, the borders, the seams and the layers, global effects, are drawn here
    /// too, at the grid level — the Grid background first, under everything: its fill, then its image
    /// <paramref name="backgroundImage"/> —, the layers last, over everything.
    /// </summary>
    public static void Draw(Graphics g, IReadOnlyList<Frame> frames, GridLayout? layout, Size canvas, GridBorders? borders = null, SeamFade? seams = null, bool fast = false, IReadOnlyList<LayerFrame>? layers = null, GridBackground? background = null, BackgroundFrame? backgroundImage = null)
    {
        // No cell: the layers alone, over the Grid background or nothing.
        if (layout is null)
        {
            background?.Paint(g, new Rectangle(Point.Empty, canvas), (null, null));
            if (background is not null && backgroundImage is { } lone)
            {
                DrawBackgroundImage(g, lone, canvas, fast);
            }

            if (layers is not null)
            {
                DrawLayers(g, layers, canvas, fast);
            }

            return;
        }

        var slots = layout.Cells(canvas);
        var cells = borders?.Inset(slots, canvas) ?? slots;
        background?.Paint(g, new Rectangle(Point.Empty, canvas), GridColors(frames, cells));
        if (background is not null && backgroundImage is { } image)
        {
            DrawBackgroundImage(g, image, canvas, fast);
        }

        var field = SeamField.Of(frames, cells, seams, borders);
        for (int i = 0; i < frames.Count; i++)
        {
            DrawCell(g, frames[i], cells[i], fast, field);
        }

        borders?.Draw(g, slots, canvas);
        if (layers is not null)
        {
            DrawLayers(g, layers, canvas, fast);
        }
    }

    /// <summary>
    /// The Grid background's image over the canvas (workfiles/20261104-grid-background-image.md § Fitting), at its
    /// opacity: the canvas its cell, fitted by its Zoom effect; stretched to the canvas, drawn into a cell of its
    /// own shape covering it; or repeated from the canvas's top-left corner, a tile being the image fitted whole
    /// into the canvas, scaled by its zoom. Every cell effect shows, drawn by <see cref="DrawCell"/>.
    /// </summary>
    public static void DrawBackgroundImage(Graphics g, BackgroundFrame background, Size canvas, bool fast = false)
    {
        var shown = background.Frame.Size;
        if (background.Opacity <= 0 || canvas.Width < 1 || canvas.Height < 1 || shown.Width < 1 || shown.Height < 1)
        {
            return;
        }

        if (background.Opacity >= 1)
        {
            DrawPlaced(g, background, canvas, fast);
            return;
        }

        // At an opacity: drawn alone, then blended.
        using var alone = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
        using (var ag = Graphics.FromImage(alone))
        {
            DrawPlaced(ag, background, canvas, fast);
        }

        using var faded = new ImageAttributes();
        faded.SetColorMatrix(new ColorMatrix { Matrix33 = (float)background.Opacity });
        g.DrawImage(alone, new Rectangle(Point.Empty, canvas), 0, 0, canvas.Width, canvas.Height, GraphicsUnit.Pixel, faded);
    }

    /// <summary>The image placed on the canvas, fully opaque.</summary>
    private static void DrawPlaced(Graphics g, BackgroundFrame background, Size canvas, bool fast)
    {
        var frame = background.Frame;
        var shown = frame.Size;
        switch (background.Placement)
        {
            case BackgroundPlacement.Stretch:
            {
                // A cell of the image's own shape covering the canvas, scaled down onto it: the blur's small
                // bitmap reads the scale as at most 1 on each axis.
                double cover = Math.Max(canvas.Width / (double)shown.Width, canvas.Height / (double)shown.Height);
                var cell = new Rectangle(0, 0, Math.Max(1, (int)Math.Ceiling(shown.Width * cover)), Math.Max(1, (int)Math.Ceiling(shown.Height * cover)));
                var state = g.Save();
                g.ScaleTransform(canvas.Width / (float)cell.Width, canvas.Height / (float)cell.Height);
                DrawCell(g, frame, cell, fast);
                g.Restore(state);
                break;
            }

            case BackgroundPlacement.Tile:
                DrawTiled(g, frame, canvas, fast);
                break;

            default:
                DrawCell(g, frame, new Rectangle(Point.Empty, canvas), fast);
                break;
        }
    }

    /// <summary>The smallest a tile may be, in pixels of the canvas: a zoom out to the minimum still draws a bounded number of them.</summary>
    private const int MinTileSide = 8;

    /// <summary>A tile's size on <paramref name="canvas"/>: the image fitted whole into it, scaled by its zoom.</summary>
    public static Size TileSize(Frame frame, Size canvas)
    {
        var shown = frame.Size;
        var look = frame.Look ?? ImageLook.None;
        double contain = Math.Min(canvas.Width / (double)shown.Width, canvas.Height / (double)shown.Height);
        var fitted = new Rectangle(0, 0, Math.Max(1, (int)Math.Round(shown.Width * contain)), Math.Max(1, (int)Math.Round(shown.Height * contain)));
        double zoom = look.ZoomIn(fitted, shown);
        return new Size(Math.Max(MinTileSide, (int)Math.Round(fitted.Width * zoom)), Math.Max(MinTileSide, (int)Math.Round(fitted.Height * zoom)));
    }

    /// <summary>
    /// The image drawn once into a tile — its zoom read as the tile's scale, so drawn at 1 there —, the tile then
    /// repeated over what <paramref name="g"/> shows of the canvas.
    /// </summary>
    private static void DrawTiled(Graphics g, Frame frame, Size canvas, bool fast)
    {
        var tile = TileSize(frame, canvas);
        var look = (frame.Look ?? ImageLook.None).WithZoom(1).WithFocus(new PointF(0.5f, 0.5f));
        using var one = new Bitmap(tile.Width, tile.Height, PixelFormat.Format32bppPArgb);
        using (var tg = Graphics.FromImage(one))
        {
            DrawCell(tg, frame with { Look = look }, new Rectangle(Point.Empty, tile), fast);
        }

        var reached = Rectangle.Intersect(new Rectangle(Point.Empty, canvas), Rectangle.Ceiling(g.VisibleClipBounds));
        for (int y = reached.Top / tile.Height * tile.Height; y < reached.Bottom; y += tile.Height)
        {
            for (int x = reached.Left / tile.Width * tile.Width; x < reached.Right; x += tile.Width)
            {
                g.DrawImageUnscaled(one, x, y);
            }
        }
    }

    /// <summary>
    /// The automatic colors the Grid background reads: the first cell holding an image's, for its color while
    /// it follows the first cell, and the last one's, for a gradient's Auto second color; <c>null</c> without
    /// an image.
    /// </summary>
    public static (Color? First, Color? Last) GridColors(IReadOnlyList<Frame> frames, Rectangle[] cells)
    {
        int count = Math.Min(frames.Count, cells.Length);
        return count == 0 ? (null, null) : (AutomaticBackground(frames[0], cells[0]), AutomaticBackground(frames[count - 1], cells[count - 1]));
    }

    /// <summary>
    /// Draws <paramref name="layers"/> over the grid, the first one first: each a floating cell drawn by
    /// <see cref="DrawCell"/> into its box, turned by its angle — so every cell effect shows on a layer
    /// too (workfiles/20261029-layers.md § Cell Effects on a Layer).
    /// </summary>
    public static void DrawLayers(Graphics g, IReadOnlyList<LayerFrame> layers, Size canvas, bool fast = false)
    {
        foreach (var layer in layers)
        {
            DrawLayer(g, layer, canvas, fast);
        }
    }

    /// <summary>One layer into its box; <paramref name="upright"/> leaves its angle aside — the preview's edit view of its bars.</summary>
    public static void DrawLayer(Graphics g, LayerFrame layer, Size canvas, bool fast = false, bool upright = false)
    {
        var box = LayerCell(layer, canvas);
        if (box.Width < 1 || box.Height < 1)
        {
            return;
        }

        var state = g.Save();
        var center = layer.Place.Center(canvas);
        g.TranslateTransform(center.X, center.Y);
        if (!upright)
        {
            g.RotateTransform((float)layer.Place.Angle);
        }

        DrawCell(g, layer.Frame, box, fast);
        g.Restore(state);
    }

    /// <summary>The cell a layer is drawn into, in its own space: its box, centered on the origin.</summary>
    public static Rectangle LayerCell(LayerFrame layer, Size canvas)
    {
        var size = layer.Place.BoxSize(layer.Frame.Size, canvas);
        int width = (int)Math.Round(size.Width), height = (int)Math.Round(size.Height);
        return new Rectangle(-width / 2, -height / 2, width, height);
    }

    /// <summary>
    /// Draws one frame into its cell, leaving the rest of <paramref name="g"/> untouched.
    /// <paramref name="fast"/> trades smoothing for speed, the frame landing at the same place;
    /// <paramref name="seams"/>, the grid's, fade its flat fill into its neighbours'.
    /// </summary>
    public static void DrawCell(Graphics g, Frame frame, Rectangle cell, bool fast = false, SeamField? seams = null)
    {
        g.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = fast ? CompositingQuality.HighSpeed : CompositingQuality.HighQuality;

        var look = frame.Look ?? ImageLook.None;

        // The Colors effect needs attributes of its own; neutral, the thread's shared ones serve.
        using var colored = look.Colors is { IsNeutral: false } colors ? ColoredAttributes(colors) : null;
        var attributes = colored ?? TileFlipAttributes;

        var turned = FitCalculator.ComputeTurned(cell, frame.Size, look.ZoomAt(frame.Time, cell, frame.Size), look.FocusAt(frame.Time, cell, frame.Size), look.FineAngle);
        var fit = turned.Fit;
        using var turn = turned.Transform();
        var (source, shown) = turn is null ? (fit.Source, fit.Destination) : TurnedPart(cell, fit, frame.Size, turn);
        source = Uncropped(source, frame.Bitmap.Size, look);
        bool oriented = look is not { Rotation: 0, FlipX: false, FlipY: false };
        var bitmapPart = oriented ? BitmapPart(frame.Bitmap.Size, look, source) : source;

        var destination = Rectangle.Round(shown);
        void DrawImage(Graphics target)
        {
            // The clip stays in the cell: it is not turned with the drawing.
            var state = target.Save();
            target.SetClip(cell, CombineMode.Intersect);
            if (turn is not null)
            {
                target.MultiplyTransform(turn);
            }

            if (!oriented)
            {
                target.DrawImage(
                    frame.Bitmap,
                    destination,
                    source.X, source.Y, source.Width, source.Height,
                    GraphicsUnit.Pixel,
                    attributes);
            }
            else
            {
                DrawOriented(target, frame.Bitmap, look, source, bitmapPart, destination, attributes);
            }

            target.Restore(state);
        }

        // Bands, and transparent pixels, show the background: the band color of the part shown, or the
        // chosen one, at its opacity, the image's edges extended over the bands in an extending mode;
        // none while the effect is off, the cell left transparent — but for the seams fading into it.
        // The image alone at the cell's size, drawn for the Background's extended edges, is the image drawn over them
        // too when it holds no transparency and nothing turns it: copied rather than scaled again
        // (workfiles/20261120-long-video-export-speed.md § 2 D).
        Bitmap? drawn = null;
        try
        {
            if (look.Background is { } background)
            {
                // Read only when the source or a gradient's To is Auto: white stands for it, unused, otherwise.
                var automatic = background.NeedsAutomatic ? frame.BandColor.For(bitmapPart, frame.Bitmap.Size) : Color.White;
                bool reusable = turn is null && !Image.IsAlphaPixelFormat(frame.Bitmap.PixelFormat);
                drawn = DrawBackground(g, background, automatic, look.Colors, cell, EdgeExtension.Covered(fit.Destination, cell, turn is not null), DrawImage, fast, seams, reusable);
            }
            else
            {
                seams?.Draw(g, cell);
            }

            if (drawn is not null)
            {
                DrawCopied(g, drawn, cell);
            }
            else
            {
                DrawImage(g);
            }
        }
        finally
        {
            drawn?.Dispose();
        }

        // Every effect is drawn here, so the preview, the exports and a playing video all show it. The
        // state is saved and restored rather than the clip read back: that getter allocates a Region.
        var blurState = g.Save();
        g.SetClip(cell, CombineMode.Intersect);
        BlurRenderer.Draw(g, frame, cell, fast, seams);
        g.Restore(blurState);
    }

    /// <summary>Attributes mirroring the edges and applying <paramref name="colors"/>: the caller's to dispose.</summary>
    private static ImageAttributes ColoredAttributes(ColorsEffect colors)
    {
        var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        attributes.SetColorMatrix(colors.Matrix());
        return attributes;
    }

    /// <summary>
    /// The scale <paramref name="g"/> draws at, 1 or below: the blur draws the cell into a smaller bitmap.
    /// Read from the axes' lengths, so a layer's turn does not count as a scale.
    /// </summary>
    private static (double X, double Y) DrawScale(Graphics g)
    {
        using var transform = g.Transform;
        var elements = transform.Elements;
        double x = Math.Sqrt(elements[0] * elements[0] + elements[1] * elements[1]);
        double y = Math.Sqrt(elements[2] * elements[2] + elements[3] * elements[3]);
        return (Math.Clamp(x, 0.01, 1), Math.Clamp(y, 0.01, 1));
    }

    /// <summary>
    /// The flat fill of <paramref name="frame"/>'s background in <paramref name="cell"/>, as
    /// <see cref="DrawCell"/> paints it — the one the seams fade: transparent while the effect is off,
    /// <c>null</c> when it extends the image's edges, which keeps its seams sharp.
    /// </summary>
    internal static Color? FlatFill(Frame frame, Rectangle cell)
    {
        var look = frame.Look ?? ImageLook.None;
        if (look.Background is not { } background)
        {
            return Color.Transparent;
        }

        // A gradient keeps its seams sharp too: the Seams fade solid fills only (workfiles/20260926-forced-background.md, Q&A #20).
        if (background.Extends || background.Style.IsGradient)
        {
            return null;
        }

        var fill = background.Fill(background.Automatic ? AutomaticBackground(frame, cell) : Color.White);
        return look.Colors?.Apply(fill) ?? fill;
    }

    /// <summary>
    /// The background of <paramref name="cell"/>: the flat fill — its source's color, <paramref name="automatic"/>
    /// for Auto, at the opacity, turned by <paramref name="colors"/> — or, in an extending
    /// mode with bands around the image's place <paramref name="covered"/>, the image's edges extended:
    /// read from the image alone, which <paramref name="drawImage"/> draws at the cell's size. The flat
    /// fill fades into the neighbours' along the <paramref name="seams"/>; an extending mode never does. The fill
    /// is the shared one: solid, or a gradient from it to the style's second color — <paramref name="automatic"/>
    /// for Auto —, under the extended edges too.
    /// </summary>
    /// <summary>
    /// <paramref name="image"/>, the cell's size, copied pixel for pixel onto <paramref name="cell"/>: no resampling,
    /// its transparent pixels leaving what lies under them.
    /// </summary>
    private static void DrawCopied(Graphics g, Bitmap image, Rectangle cell)
    {
        var interpolation = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(image, new Rectangle(cell.X, cell.Y, image.Width, image.Height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, TileFlipAttributes);
        g.InterpolationMode = interpolation;
    }

    /// <summary>
    /// Paints the Background; with <paramref name="reusable"/>, returns the image drawn alone at the cell's size for its
    /// extended edges when it is drawn 1:1 onto <paramref name="g"/> — the caller's, to draw over the background and
    /// dispose —, <c>null</c> otherwise.
    /// </summary>
    private static Bitmap? DrawBackground(Graphics g, BackgroundEffect background, Color automatic, ColorsEffect? colors, Rectangle cell, Rectangle? covered, Action<Graphics> drawImage, bool fast, SeamField? seams, bool reusable = false)
    {
        // The flat fill unturned: the style turns both of its colors itself.
        var flat = background.Fill(automatic);
        var fill = colors is null ? flat : colors.Apply(flat);
        Func<Color, Color>? adjust = colors is null ? null : colors.Apply;

        if (!background.Extends && !background.Style.IsGradient && seams?.Draw(g, cell) == true)
        {
            return null;
        }

        if (!background.Extends || covered is not { } place)
        {
            background.Style.Paint(g, cell, flat, automatic, adjust);
            return null;
        }

        // The image alone, at the cell's size — or at the scale g draws at: the blur's small bitmap gets
        // its extension computed at its own size rather than the cell's, then shrunk.
        var (scaleX, scaleY) = DrawScale(g);
        double cap = IntermediateCap(cell.Width * scaleX, cell.Height * scaleY);
        scaleX *= cap;
        scaleY *= cap;
        var size = new Size(Math.Max(1, (int)Math.Ceiling(cell.Width * scaleX)), Math.Max(1, (int)Math.Ceiling(cell.Height * scaleY)));
        var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using (var ig = Graphics.FromImage(image))
            {
                ig.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                ig.PixelOffsetMode = PixelOffsetMode.HighQuality;
                ig.CompositingQuality = fast ? CompositingQuality.HighSpeed : CompositingQuality.HighQuality;
                ig.ScaleTransform((float)scaleX, (float)scaleY);
                ig.TranslateTransform(-cell.X, -cell.Y);
                drawImage(ig);
            }

            EdgeExtension.Draw(g, image, cell, place, background, fill, flat, automatic, adjust);
            if (reusable && size == cell.Size && IsIdentity(g))
            {
                var kept = image;
                image = null;
                return kept;
            }

            return null;
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static bool IsIdentity(Graphics g)
    {
        using var transform = g.Transform;
        return transform.IsIdentity;
    }

    /// <summary>
    /// The factor, 1 or below, bringing an intermediate bitmap of <paramref name="width"/> by <paramref name="height"/>
    /// within <see cref="CanvasSizer.MaxLongSide"/> on its longer side: a layer's box may be much larger than the
    /// canvas, a cell never is (workfiles/20261107-layer-size-limits.md § A Large Layer Stays Within Memory).
    /// </summary>
    internal static double IntermediateCap(double width, double height)
    {
        double longer = Math.Max(width, height);
        return longer > CanvasSizer.MaxLongSide ? CanvasSizer.MaxLongSide / longer : 1;
    }

    /// <summary>
    /// Part of the oriented image of <paramref name="size"/> that lands in the cell once turned, and
    /// where it is drawn before the turn: the image within the cell turned back.
    /// </summary>
    private static (RectangleF Source, RectangleF Shown) TurnedPart(Rectangle cell, Fit fit, Size size, Matrix turn)
    {
        using var back = turn.Clone();
        back.Invert();
        PointF[] corners = [new(cell.Left, cell.Top), new(cell.Right, cell.Top), new(cell.Left, cell.Bottom), new(cell.Right, cell.Bottom)];
        back.TransformPoints(corners);
        var reached = RectangleF.FromLTRB(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
        var shown = RectangleF.Intersect(fit.Image, reached);
        float scale = fit.Image.Width / size.Width;
        var source = new RectangleF((shown.X - fit.Image.X) / scale, (shown.Y - fit.Image.Y) / scale, shown.Width / scale, shown.Height / scale);
        return (source, shown);
    }

    /// <summary>
    /// The crop's edit view of <paramref name="frame"/> in <paramref name="cell"/>, for the preview: the
    /// whole image, rotated and flipped but neither zoomed nor turned by a fine angle, fitted whole into
    /// the cell so every edge can be reached, over the background the cropped image gets there. Returns
    /// where the image lands.
    /// </summary>
    public static RectangleF DrawUncropped(Graphics g, Frame frame, Rectangle cell)
    {
        var look = frame.Look ?? ImageLook.None;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        var size = look.Oriented(frame.Bitmap.Size);
        var image = UncroppedBounds(size, cell);

        using var colored = look.Colors is { IsNeutral: false } colors ? ColoredAttributes(colors) : null;
        var attributes = colored ?? TileFlipAttributes;

        void DrawImage(Graphics target)
        {
            var state = target.Save();
            target.SetClip(cell, CombineMode.Intersect);
            DrawOriented(target, frame.Bitmap, look, new RectangleF(PointF.Empty, size), new RectangleF(PointF.Empty, frame.Bitmap.Size), Rectangle.Round(image), attributes);
            target.Restore(state);
        }

        // In an extending mode, the edges of the whole image the view shows are extended.
        if (look.Background is { } background)
        {
            var automatic = background.NeedsAutomatic ? AutomaticBackground(frame, cell) : Color.White;
            DrawBackground(g, background, automatic, look.Colors, cell, EdgeExtension.Covered(image, cell, turned: false), DrawImage, fast: false, seams: null);
        }

        DrawImage(g);
        return image;
    }

    /// <summary>Where <see cref="DrawUncropped"/> draws an oriented image of <paramref name="size"/>: fitted whole into <paramref name="cell"/>, centered.</summary>
    public static RectangleF UncroppedBounds(Size size, Rectangle cell)
    {
        double scale = Math.Min(cell.Width / (double)size.Width, cell.Height / (double)size.Height);
        float width = (float)(size.Width * scale);
        float height = (float)(size.Height * scale);
        return new RectangleF(cell.X + (cell.Width - width) / 2, cell.Y + (cell.Height - height) / 2, width, height);
    }

    /// <summary>
    /// The part <paramref name="source"/> of the cropped image, as the fitting rule gives it, in the
    /// oriented whole image of a bitmap of <paramref name="size"/>: moved by where the kept part lies in it.
    /// </summary>
    private static RectangleF Uncropped(RectangleF source, Size size, ImageLook look)
    {
        if (look.Crop is null)
        {
            return source;
        }

        var kept = look.Cropped(size);
        using var orientation = look.Orientation(size);
        PointF[] corners = [new(kept.Left, kept.Top), new(kept.Right, kept.Bottom)];
        orientation.TransformPoints(corners);
        source.Offset(Math.Min(corners[0].X, corners[1].X), Math.Min(corners[0].Y, corners[1].Y));
        return source;
    }

    /// <summary>Rectangle of a bitmap of <paramref name="size"/> that the part <paramref name="source"/> of the oriented image comes from.</summary>
    private static RectangleF BitmapPart(Size size, ImageLook look, RectangleF source)
    {
        using var inverse = look.Orientation(size);
        inverse.Invert();

        PointF[] corners = [new(source.Left, source.Top), new(source.Right, source.Top), new(source.Left, source.Bottom), new(source.Right, source.Bottom)];
        inverse.TransformPoints(corners);
        return RectangleF.FromLTRB(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
    }

    /// <summary>
    /// Draws the part <paramref name="source"/> of the oriented image, which comes from
    /// <paramref name="bitmapPart"/>, into <paramref name="destination"/>: the bitmap part goes to a
    /// parallelogram whose corners follow the rotation and flips.
    /// </summary>
    private static void DrawOriented(Graphics g, Bitmap bitmap, ImageLook look, RectangleF source, RectangleF bitmapPart, Rectangle destination, ImageAttributes attributes)
    {
        using var orientation = look.Orientation(bitmap.Size);

        // Upper-left, upper-right and lower-left corners of the bitmap part, as the cell shows them.
        PointF[] points = [new(bitmapPart.Left, bitmapPart.Top), new(bitmapPart.Right, bitmapPart.Top), new(bitmapPart.Left, bitmapPart.Bottom)];
        orientation.TransformPoints(points);
        float scaleX = destination.Width / source.Width;
        float scaleY = destination.Height / source.Height;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new PointF(destination.X + (points[i].X - source.X) * scaleX, destination.Y + (points[i].Y - source.Y) * scaleY);
        }

        g.DrawImage(bitmap, points, bitmapPart, GraphicsUnit.Pixel, attributes);
    }
}
