using System.ComponentModel;
using System.Drawing.Drawing2D;
using ImageGridFusion.Composition;

namespace ImageGridFusion.UI;

/// <summary>
/// The layers laid over the grid (workfiles/20261029-layers.md): drawn over everything while their effect
/// is on, taking the mouse only while the Layers tab of the Global toolbar is selected — the cells
/// behave as ever otherwise. A layer is selected first, then dragged to move it, the wheel over it
/// resizing it, Shift + wheel turning it.
/// </summary>
internal sealed partial class GridPreview
{
    /// <summary>A notch of the wheel grows or shrinks the selected layer by 5 %, like a resizable zone.</summary>
    private const double LayerNotch = 1.05;

    /// <summary>A notch of Shift + wheel turns the selected layer by 5°.</summary>
    private const double LayerTurnNotch = 5;

    /// <summary>
    /// The least side, in logical px, of the area around the selected layer's center taking the wheel and a press:
    /// a layer shrunk to a speck can still be grown back (workfiles/20261107-layer-size-limits.md).
    /// </summary>
    private const int SelectedLayerReach = 24;

    private const int LayerOutlineWidth = 2;
    private const int LayerHaloWidth = 5;

    // The rotation handle: a knob above the middle of the top edge, at the end of a stem; Shift snaps its turn.
    private const int RotationStem = 24;
    private const int RotationKnob = 7;
    private const double RotationSnap = 15;

    // A text box's side handles: a square on the middle of its left and right edges (workfiles/20261029-text-layer-alignment.md).
    private const int BoxHandle = 5;

    private GridLayers _layers = GridLayers.Initial;
    private bool _layersShown;
    private bool _layersActive;
    private int _selectedLayer = -1;

    // The selected layer pressed to be moved, and where the mouse last was; a layer pressed while not
    // selected is only selected, and does not move.
    private int _pressedLayer = -1;
    private Point _layerPoint;
    private int _layerWheelDelta;

    // The wheel resized or turned the selected layer, drawn fast: drawn in full once its burst rests.
    private bool _layerWheeled;

    // The rotation handle hovered, or dragged.
    private bool _hoveringRotation;
    private bool _rotatingLayer;
    private static readonly Dictionary<int, Cursor> RotationCursors = [];

    // The text box's side hovered, or dragged: -1 the left, 1 the right, 0 none.
    private int _hoveredBoxSide;
    private int _resizingBox;

    // A Ctrl + drag of the selected layer: the layer as it stood at the press, and where, until the drag starts
    // and its copy is asked for; then whether the copy is still being made — the gesture lasting until it is laid
    // (workfiles/20261029-duplicate-layer.md § Ctrl + Drag).
    private CopyDrag? _copyDrag;
    private bool _layerCopyPending;
    private static readonly Dictionary<int, Cursor> LayerCopyCursors = [];

    private sealed record CopyDrag(Layer Original, Point Start);

    // A layer's edit view: the grid set aside meanwhile, the layer shown alone as its one cell.
    private EditState? _edit;

    /// <summary>What a layer's edit view sets aside, given back when it closes.</summary>
    // Layer is -1 while the view edits the Grid background's image (workfiles/20261104-grid-background-image.md § Background Edit View).
    private sealed record EditState(int Layer, List<SourceImage> Images, GridLayout? Layout, double Ratio, double FreeRatio, GridBorders? Borders, SeamFade? Seams, GridBackground? Background, bool EditsBackground = false);

    /// <summary>Raised when a layer's edit view opens or closes.</summary>
    public event EventHandler? LayerEditChanged;

    /// <summary>
    /// Raised before an edit view — a layer's or the background's — is opened: the layers given from outside
    /// meanwhile would close it, so the form puts a text being drawn in place first
    /// (workfiles/20261105-text-layer-typing-refresh.md § Pending Text and Style).
    /// </summary>
    public event EventHandler? EditOpening;

    /// <summary>Whether a layer's edit view shows (workfiles/20261029-layers.md § Edit View).</summary>
    public bool EditingLayer => this._edit is not null;

    /// <summary>Raised when the layers change — added, moved, turned, resized, tuned, removed, restacked — or the selected one.</summary>
    public event EventHandler? LayersChanged;

    /// <summary>
    /// Raised when a Ctrl + drag of the selected layer starts, with the layer as it stood at the press: the form
    /// makes its copy and gives it back to <see cref="PlaceDraggedCopy"/>, which ends the gesture's wait.
    /// </summary>
    public event EventHandler<Layer>? LayerCopyDragged;

    /// <summary>
    /// Draws a text layer again, as it says — its box's width changed by a drag —; given by the form, which
    /// owns the drawing of the texts. <c>null</c> when it cannot be drawn.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Layer, Layer?>? RenderTextLayer { get; set; }

    /// <summary>The layers, the last one on top, whether their effect is on or not.</summary>
    public GridLayers Layers => this._layers;

    /// <summary>Whether the Layers effect is on: its layers drawn over the grid, in the preview and the exports.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LayersShown
    {
        get => this._layersShown;
        set
        {
            if (value == this._layersShown)
            {
                return;
            }

            this.EndLayerEdit();
            this._layersShown = value;
            if (!value)
            {
                this.SelectLayer(-1);
            }

            this.RedrawAll();
            this.SyncPlayer();
            this.ContentVersion++;
        }
    }

    /// <summary>Whether the Layers tab of the Global toolbar is selected: only then do the layers take the mouse.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LayersActive
    {
        get => this._layersActive;
        set
        {
            if (value == this._layersActive)
            {
                return;
            }

            this.EndLayerEdit();
            this._layersActive = value;
            if (!value)
            {
                this.SelectLayer(-1);
            }

            this.Invalidate();
        }
    }

    public bool HasLayerSelection => this._selectedLayer >= 0;

    /// <summary>
    /// The selected layer, the one the effects toolbar acts on instead of a cell; <c>null</c> for none —
    /// and in its edit view, where it is the selected cell.
    /// </summary>
    public Layer? SelectedLayer => this._edit is null ? this.ListedLayer : null;

    /// <summary>The selected layer, the one the layer list shows selected, its edit view open or not.</summary>
    public Layer? ListedLayer => this._selectedLayer >= 0 && this._selectedLayer < this._layers.Count ? this._layers.Items[this._selectedLayer] : null;

    public int SelectedLayerIndex => this.ListedLayer is null ? -1 : this._selectedLayer;

    /// <summary>The layers drawn now — the visible ones —: none while their effect is off, or a layer's edit view shows.</summary>
    private GridLayers? ShownLayers => this._layersShown && this._edit is null ? this._layers.Shown : null;

    /// <summary>The contents the player plays beside the cells: the shown layers'.</summary>
    private IReadOnlyList<SourceImage> ShownLayerImages => this.ShownLayers?.Items.Select(l => l.Image).ToList() ?? [];

    /// <summary>The shown multi-surface layers' contents: they play on the grid's clock across the surfaces (workfiles/20261106-surface-cascade.md).</summary>
    private IReadOnlyCollection<SourceImage> SharedLayerImages => this.ShownLayers?.Items.Where(l => l.OnEverySurface).Select(l => l.Image).ToHashSet() ?? [];

    /// <summary>Whether the layers take the mouse now: their tab selected, their effect on, no export running.</summary>
    private bool LayersTakeMouse => this._layersActive && this._layersShown && !this._locked && this._edit is null && this._layers.Count > 0;

    /// <summary>
    /// Puts <paramref name="layers"/> in place — a change of the window, an undo, a gesture — each content
    /// taking its layer's look; the contents no layer holds any more are let go (<see cref="ReleaseImage"/>,
    /// which the undo history keeps alive). <paramref name="selected"/> becomes the selected layer — none for
    /// -1 —, else the selection stays where it was while it still exists.
    /// </summary>
    public void SetLayers(GridLayers layers, int? selected = null) => this.SetLayers(layers, selected, sameContent: false);

    /// <summary>
    /// <see cref="SetLayers(GridLayers, int?)"/>; with <paramref name="sameContent"/>, the selected layer's new content
    /// stands for the one it replaces — a text drawn again —, so the selection is not changed by it.
    /// </summary>
    private void SetLayers(GridLayers layers, int? selected, bool sameContent)
    {
        // Given from outside, the layers change under the edit view: it closes first.
        this.EndLayerEdit();
        var before = this._layers;
        if (ReferenceEquals(layers, before) && selected is null)
        {
            return;
        }

        this._layers = layers;
        foreach (var layer in layers.Items)
        {
            var previous = before.Items.FirstOrDefault(l => l.Image == layer.Image);
            layer.Image.Look = layer.Look;
            if (previous is not null && previous.Look.Frames != layer.Look.Frames)
            {
                this.ShowFrames(layer.Image);
            }

            if (layer.Look.Motion is not null)
            {
                this._progressTimer.Start();
            }
        }

        // The selection changes with its index or its content; a move or a resize keeps it.
        int selection = selected ?? this._selectedLayer;
        selection = selection >= 0 && selection < layers.Count ? selection : -1;
        bool selectionChanged = selection != this._selectedLayer
            || (selection >= 0 && !sameContent && (selection >= before.Count || before.Items[selection].Image != layers.Items[selection].Image));
        this._selectedLayer = selection;
        if (this._selectedLayer >= 0)
        {
            this.ClearCellSelection();
        }

        this.RedrawLayersChange(before, layers);
        this.SyncPlayer();

        // Let go last: the area drawn again reads the contents left, which the history may dispose at once.
        var kept = layers.Items.Select(l => l.Image).ToHashSet();
        foreach (var gone in before.Items.Select(l => l.Image).Distinct().Where(i => !kept.Contains(i)).ToList())
        {
            this.ReleaseImage(gone);
        }

        this.ContentVersion++;
        this.LayersChanged?.Invoke(this, EventArgs.Empty);
        if (selectionChanged)
        {
            this.SelectedImageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Adds <paramref name="layer"/> on top of the others, selected — the cell's selection cleared.</summary>
    public void AddLayer(Layer layer) => this.SetLayers(this._layers.Adding(layer), this._layers.Count);

    /// <summary>The selected layer removed; its content let go.</summary>
    public void RemoveSelectedLayer()
    {
        if (this.SelectedLayer is not null && !this._locked)
        {
            this.SetLayers(this._layers.Without(this._selectedLayer), -1);
        }
    }

    /// <summary>
    /// <paramref name="copy"/> laid just above <paramref name="original"/> — found by its content, wherever it
    /// stands now — and selected. Whether it was laid: not when the original is gone, an export runs or the edit
    /// view shows; the copy is then the caller's to dispose.
    /// </summary>
    public bool InsertLayerCopy(Layer original, Layer copy)
    {
        int index = this._layers.IndexOf(original.Image);
        if (index < 0 || this._locked || this._edit is not null)
        {
            return false;
        }

        this.SetLayers(this._layers.Inserting(index + 1, copy), index + 1);
        return true;
    }

    /// <summary>
    /// The copy a Ctrl + drag asked for (<see cref="LayerCopyDragged"/>), <c>null</c> when it could not be made:
    /// laid just under <paramref name="original"/>, which goes on moving, selected. Ends the gesture's wait.
    /// Whether it was laid — the copy otherwise the caller's to dispose.
    /// </summary>
    public bool PlaceDraggedCopy(Layer original, Layer? copy)
    {
        this._layerCopyPending = false;
        int index = copy is null ? -1 : this._layers.IndexOf(original.Image);
        if (index < 0 || this._locked || this._edit is not null)
        {
            return false;
        }

        // The layers from the original up go one place higher, the one pressed and the selected one with them.
        if (this._pressedLayer >= index)
        {
            this._pressedLayer++;
        }

        int selected = this._selectedLayer >= index ? this._selectedLayer + 1 : this._selectedLayer;
        this.SetLayers(this._layers.Inserting(index, copy!), selected);
        return true;
    }

    /// <summary>
    /// A right click at <paramref name="location"/>, while the layers take the mouse: the topmost layer there —
    /// the selected one first, as a press — selected and given for its menu; <c>null</c> off every layer.
    /// </summary>
    public Layer? LayerForMenu(Point location)
    {
        if (!this.LayersTakeMouse || this._locked)
        {
            return null;
        }

        int hit = this.OnSelectedLayer(location) ? this._selectedLayer : this.LayerAt(location);
        if (hit < 0)
        {
            return null;
        }

        this.SelectLayer(hit);
        return this.SelectedLayer;
    }

    /// <summary>The selected layer moved to <paramref name="to"/> in the stacking order — 0 at the back — staying selected.</summary>
    public void RestackSelectedLayer(int to)
    {
        if (this.SelectedLayer is null || this._locked)
        {
            return;
        }

        to = Math.Clamp(to, 0, this._layers.Count - 1);
        if (to != this._selectedLayer)
        {
            this.SetLayers(this._layers.Moving(this._selectedLayer, to), to);
        }
    }

    /// <summary>The selected layer replaced by <paramref name="layer"/> — its text or style changed.</summary>
    public void ReplaceSelectedLayer(Layer layer)
    {
        if (this.SelectedLayer is not null)
        {
            this.SetLayers(this._layers.With(this._selectedLayer, layer));
        }
    }

    /// <summary>
    /// The text layer showing <paramref name="previous"/> takes <paramref name="drawn"/>'s content — its bitmap, line,
    /// text, style and box —, keeping its own look, place and visibility as they stand now; the selection stays as
    /// it is (workfiles/20261105-text-layer-typing-refresh.md). False when no layer shows <paramref name="previous"/>
    /// any more.
    /// </summary>
    public bool ReplaceTextContent(SourceImage previous, Layer drawn)
    {
        int index = this._layers.Items.ToList().FindIndex(l => l.Image == previous);
        if (index < 0)
        {
            return false;
        }

        var current = this._layers.Items[index];
        var layer = current with
        {
            Image = drawn.Image,
            Place = current.Place with { LinePixels = drawn.Place.LinePixels },
            Text = drawn.Text,
            Style = drawn.Style,
            TextBox = drawn.TextBox,
        };
        this.SetLayers(this._layers.With(index, layer), null, sameContent: true);
        return true;
    }

    /// <summary>
    /// The height of one of <paramref name="layer"/>'s lines as the preview draws it, in device pixels; 0 while the
    /// canvas is empty.
    /// </summary>
    public double LayerLinePixels(Layer layer)
    {
        var canvas = this.CanvasBounds();
        return canvas.IsEmpty ? 0 : Math.Min(canvas.Width, canvas.Height) * layer.Place.Size;
    }

    /// <summary>Selects the layer at <paramref name="index"/> — none for -1 —, clearing the cell's selection.</summary>
    public void SelectLayer(int index)
    {
        index = index >= 0 && index < this._layers.Count ? index : -1;
        if (index == this._selectedLayer)
        {
            return;
        }

        this.EndLayerEdit();

        this.CancelEyedropper();
        var previous = this.SelectedLayer;
        this._selectedLayer = index;
        if (index >= 0)
        {
            this.ClearCellSelection();
        }

        this.InvalidateLayerOutline(previous);
        this.InvalidateLayerOutline(this.SelectedLayer);
        this.SelectedImageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The cell's selection cleared without touching the layer's: the two are exclusive.</summary>
    private void ClearCellSelection()
    {
        if (this._selected >= 0)
        {
            this._selected = -1;
            this._hoveredBar = null;
            this._hoveredCorner = null;
            this._keyPan = null;
            this.Invalidate();
        }
    }

    /// <summary>Gives the selected layer a new look: an effect of the effects toolbar toggled or tuned.</summary>
    private void SetLayerLook(ImageLook look)
    {
        if (this.SelectedLayer is { } layer && look != layer.Look)
        {
            this.SetLayers(this._layers.With(this._selectedLayer, layer with { Look = look }));
            this.SelectedImageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The cell the selected layer is drawn into, in its own space; <c>null</c> without one.</summary>
    private Rectangle? SelectedLayerCell
    {
        get
        {
            var canvas = this.CanvasBounds();
            return this.SelectedLayer is { } layer && !canvas.IsEmpty
                ? Compositor.LayerCell(new LayerFrame(layer.FrameAt(this._player.MotionTime(layer.Image)), layer.Place), canvas.Size)
                : null;
        }
    }

    /// <summary>The topmost layer under <paramref name="location"/> of the control; -1 for none.</summary>
    private int LayerAt(Point location)
    {
        var canvas = this.CanvasBounds();
        return canvas.IsEmpty ? -1 : this._layers.At(new PointF(location.X - canvas.X, location.Y - canvas.Y), canvas.Size);
    }

    /// <summary>
    /// Whether <paramref name="location"/> of the control falls on the selected layer, whatever lies over it — its box,
    /// grown to <see cref="SelectedLayerReach"/> around its center while smaller.
    /// </summary>
    private bool OnSelectedLayer(Point location)
    {
        var canvas = this.CanvasBounds();
        return this.SelectedLayer is { Visible: true } layer && !canvas.IsEmpty
            && layer.Place.Reaches(new PointF(location.X - canvas.X, location.Y - canvas.Y), layer.Shown, canvas.Size, this.LogicalToDeviceUnits(SelectedLayerReach));
    }

    /// <summary>
    /// A press, while the layers take the mouse: on a layer not selected, it selects it only; on the
    /// selected one, it starts moving it. Elsewhere it is the cells' — a cell selected clears the layer's.
    /// Whether the layers took it.
    /// </summary>
    private bool LayerMouseDown(MouseEventArgs e)
    {
        if (!this.LayersTakeMouse)
        {
            return false;
        }

        // The rotation handle first: it lies outside the layer, over whatever is there.
        if (this.OnRotationHandle(e.Location))
        {
            this._rotatingLayer = true;
            this.InvalidateLayerOutline(this.SelectedLayer);
            return true;
        }

        // Then a text box's side handles, half outside it.
        if (this.OnBoxHandle(e.Location) is var side and not 0)
        {
            this._resizingBox = side;
            this.InvalidateLayerOutline(this.SelectedLayer);
            return true;
        }

        int hit =this.OnSelectedLayer(e.Location) ? this._selectedLayer : this.LayerAt(e.Location);
        if (hit < 0)
        {
            return false;
        }

        if (hit != this._selectedLayer)
        {
            this.SelectLayer(hit);
            return true;
        }

        // A double-click on the selected layer opens its edit view.
        if (e.Clicks == 2)
        {
            this.BeginLayerEdit();
            return true;
        }

        this._pressedLayer = hit;
        this._layerPoint = e.Location;
        this.BeginLayerDrag(this._layers.Items[hit]);

        // With Ctrl, the drag leaves a copy where it starts: asked for once the mouse has moved past the drag size.
        this._copyDrag = this.CopiesOnDrag ? new CopyDrag(this._layers.Items[hit], e.Location) : null;
        this.Cursor = this._copyDrag is not null ? this.LayerCopyCursor() : Cursors.SizeAll;
        return true;
    }

    /// <summary>The mouse moved: the pressed layer follows it; over a layer, the cursor tells what a press does. Whether the layers took it.</summary>
    private bool LayerMouseMove(MouseEventArgs e)
    {
        if (this._rotatingLayer)
        {
            if (e.Button == MouseButtons.Left && this.SelectedLayer is { } turned)
            {
                var canvas = this.CanvasBounds();
                var center = turned.Place.Center(canvas.Size);
                double angle = Math.Atan2(e.Y - canvas.Y - center.Y, e.X - canvas.X - center.X) * 180 / Math.PI + 90;
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    angle = Math.Round(angle / RotationSnap) * RotationSnap;
                }

                this.SetLayers(this._layers.With(this._selectedLayer, turned with { Place = turned.Place.WithAngle(angle) }));
                this.Update();
            }

            return true;
        }

        if (this._resizingBox != 0)
        {
            if (e.Button == MouseButtons.Left)
            {
                this.ResizeTextBox(e.Location);
            }

            return true;
        }

        if (this._pressedLayer >= 0)
        {
            if (e.Button == MouseButtons.Left && this._copyDrag is { } copy && !WithinDragSize(copy.Start, e.Location))
            {
                // The copy is laid under the layer moved, at once or once its content is made (PlaceDraggedCopy).
                this._copyDrag = null;
                this._layerCopyPending = true;
                this.LayerCopyDragged?.Invoke(this, copy.Original);
            }

            if (e.Button == MouseButtons.Left && this.SelectedLayer is { } layer && this._pressedLayer == this._selectedLayer)
            {
                var canvas = this.CanvasBounds();
                var moved = this.DraggedPlace(layer, new SizeF(e.X - this._layerPoint.X, e.Y - this._layerPoint.Y), canvas);
                this._layerPoint = e.Location;
                this.SetLayers(this._layers.With(this._selectedLayer, layer with { Place = moved }));

                // Its guides cross the whole grid: painted again over the cached preview.
                this.Invalidate();
                this.Update();
            }

            return true;
        }

        if (!this.LayersTakeMouse || this._pressed >= 0 || this._draggedBar is not null || this._draggedCorner is not null
            || this._draggedSeparator is not null || this._movedCrop is not null)
        {
            return false;
        }

        bool rotation = this.OnRotationHandle(e.Location);
        if (rotation != this._hoveringRotation)
        {
            this._hoveringRotation = rotation;
            this.InvalidateLayerOutline(this.SelectedLayer);
        }

        int boxSide = this.OnBoxHandle(e.Location);
        if (boxSide != this._hoveredBoxSide)
        {
            this._hoveredBoxSide = boxSide;
            this.InvalidateLayerOutline(this.SelectedLayer);
        }

        bool selected = rotation || boxSide != 0 || this.OnSelectedLayer(e.Location);
        if (!selected && this.LayerAt(e.Location) < 0)
        {
            return false;
        }

        // Over a layer, the cell under it shows no hover: its buttons would not take the click.
        if (this._hovered >= 0 || this._hoveredBar is not null || this._hoveredCorner is not null || this._hoveredSeparator is not null)
        {
            this._hovered = -1;
            this._hoveringClose = false;
            this._hoveringHandle = false;
            this._hoveredBar = null;
            this._hoveredCorner = null;
            this._hoveringKept = false;
            this._hoveredSeparator = null;
            this.Invalidate();
        }

        this.Cursor = boxSide != 0 ? Cursors.SizeWE : rotation ? this.RotationCursor() : !selected ? Cursors.Hand : this.CopiesOnDrag ? this.LayerCopyCursor() : Cursors.SizeAll;
        return true;
    }

    /// <summary>Whether a drag of the selected layer leaves a copy now: Ctrl held, and the form making copies.</summary>
    private bool CopiesOnDrag => (ModifierKeys & Keys.Control) != 0 && this.LayerCopyDragged is not null;

    /// <summary>Whether <paramref name="location"/> is still within the system's drag size around <paramref name="start"/>.</summary>
    private static bool WithinDragSize(Point start, Point location)
    {
        var drag = SystemInformation.DragSize;
        return Math.Abs(location.X - start.X) <= drag.Width / 2 && Math.Abs(location.Y - start.Y) <= drag.Height / 2;
    }

    /// <summary>
    /// The cursor of a Ctrl + drag: the four arrows of a move, black outlined white, with the system's copy badge —
    /// a plus in a white square — at its bottom right; its hot spot at the center, at the monitor's DPI, one per size.
    /// </summary>
    private Cursor LayerCopyCursor()
    {
        int size = this.LogicalToDeviceUnits(32);
        if (LayerCopyCursors.TryGetValue(size, out var cursor))
        {
            return cursor;
        }

        using var image = new Bitmap(size, size);
        using (var g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float c = size / 2f, reach = size * 0.4f, head = size * 0.13f, stroke = Math.Max(1.5f, size / 20f);
            PointF[][] heads =
            [
                [new(c - reach, c), new(c - reach + head, c - head), new(c - reach + head, c + head)],
                [new(c + reach, c), new(c + reach - head, c - head), new(c + reach - head, c + head)],
                [new(c, c - reach), new(c - head, c - reach + head), new(c + head, c - reach + head)],
                [new(c, c + reach), new(c - head, c + reach - head), new(c + head, c + reach - head)],
            ];
            using (var halo = new Pen(Color.White, stroke + 2 * Math.Max(1, size / 32f)) { LineJoin = LineJoin.Miter })
            {
                g.DrawLine(halo, c - reach + head, c, c + reach - head, c);
                g.DrawLine(halo, c, c - reach + head, c, c + reach - head);
                foreach (var triangle in heads)
                {
                    g.DrawPolygon(halo, triangle);
                }
            }

            using (var line = new Pen(Color.Black, stroke))
            using (var fill = new SolidBrush(Color.Black))
            {
                g.DrawLine(line, c - reach + head, c, c + reach - head, c);
                g.DrawLine(line, c, c - reach + head, c, c + reach - head);
                foreach (var triangle in heads)
                {
                    g.FillPolygon(fill, triangle);
                }
            }

            // The copy badge, clear of the right and the bottom arrows.
            g.SmoothingMode = SmoothingMode.None;
            int side = (int)Math.Round(size * 0.34), left = size - side - 1, top = size - side - 1, arm = side / 4;
            g.FillRectangle(Brushes.White, left, top, side, side);
            g.DrawRectangle(Pens.Black, left, top, side, side);
            using var plus = new Pen(Color.Black, Math.Max(1, size / 24));
            g.DrawLine(plus, left + side / 2f, top + arm, left + side / 2f, top + side - arm);
            g.DrawLine(plus, left + arm, top + side / 2f, left + side - arm, top + side / 2f);
        }

        cursor = CreateCursor(image, new Point(size / 2, size / 2)) ?? Cursors.SizeAll;
        LayerCopyCursors[size] = cursor;
        return cursor;
    }

    /// <summary>
    /// The cursor over the rotation handle, kept while it is dragged: a circular arrow, white outlined in black
    /// like the system cursors, its hot spot at its center, at the monitor's DPI; one per size
    /// (workfiles/20261029-layer-ergonomics.md § Rotation Cursor).
    /// </summary>
    private Cursor RotationCursor()
    {
        int size = this.LogicalToDeviceUnits(32);
        if (RotationCursors.TryGetValue(size, out var cursor))
        {
            return cursor;
        }

        using var image = new Bitmap(size, size);
        using (var g = Graphics.FromImage(image))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float stroke = size / 16f;
            float radius = size / 2f - 4.5f * stroke;
            var arc = new RectangleF(size / 2f - radius, size / 2f - radius, 2 * radius, 2 * radius);

            // Three quarters of a turn, clockwise from the bottom right round to the top right, where the
            // arrowhead points on along the circle.
            const float start = 45, sweep = 270;
            double end = (start + sweep) * Math.PI / 180;
            var tip = new PointF(size / 2f + radius * (float)Math.Cos(end), size / 2f + radius * (float)Math.Sin(end));
            var along = new SizeF(-(float)Math.Sin(end), (float)Math.Cos(end));
            var across = new SizeF((float)Math.Cos(end), (float)Math.Sin(end));
            PointF[] Head(float length, float width) =>
            [
                new(tip.X + along.Width * length, tip.Y + along.Height * length),
                new(tip.X - along.Width * length + across.Width * width, tip.Y - along.Height * length + across.Height * width),
                new(tip.X - along.Width * length - across.Width * width, tip.Y - along.Height * length - across.Height * width),
            ];

            using (var outline = new Pen(Color.Black, 3 * stroke) { StartCap = LineCap.Round })
            using (var outlineHead = new Pen(Color.Black, 2 * stroke) { LineJoin = LineJoin.Round })
            {
                var head = Head(2.2f * stroke, 2.4f * stroke);
                g.DrawArc(outline, arc, start, sweep);
                g.FillPolygon(Brushes.Black, head);
                g.DrawPolygon(outlineHead, head);
            }

            using (var line = new Pen(Color.White, stroke) { StartCap = LineCap.Round })
            {
                g.DrawArc(line, arc, start, sweep);
            }

            g.FillPolygon(Brushes.White, Head(2.2f * stroke, 2.4f * stroke));
        }

        cursor = CreateCursor(image, new Point(size / 2, size / 2)) ?? Cursors.Hand;
        RotationCursors[size] = cursor;
        return cursor;
    }

    /// <summary>
    /// A text box's side dragged to <paramref name="location"/>, along the box's own axis: the box as wide as
    /// that, at least a line, its opposite side staying where it is, the text wrapped in it again.
    /// </summary>
    private void ResizeTextBox(Point location)
    {
        var canvas = this.CanvasBounds();
        if (this.SelectedLayer is not { TextBox: { } lines } layer || this.RenderTextLayer is not { } render || canvas.IsEmpty || layer.Place.LinePixels <= 0)
        {
            return;
        }

        var box = layer.Place.BoxSize(layer.Shown, canvas.Size);
        var center = layer.Place.Center(canvas.Size);
        double radians = layer.Place.Angle * Math.PI / 180, ax = Math.Cos(radians), ay = Math.Sin(radians);
        double along = (location.X - canvas.X - center.X) * ax + (location.Y - canvas.Y - center.Y) * ay;
        double fixedSide = -this._resizingBox * box.Width / 2;

        // A line on the canvas, and the drawing's margins around the box, in lines — kept as they are.
        double line = Math.Min(canvas.Width, canvas.Height) * layer.Place.Size;
        double margins = layer.Image.Bitmap.Width / layer.Place.LinePixels - lines;
        double wanted = Math.Clamp(this._resizingBox * (along - fixedSide) / line - margins, Layer.MinTextBox, Layer.MaxTextBox);
        if (Math.Abs(wanted - lines) < 0.01)
        {
            return;
        }

        double middle = fixedSide + this._resizingBox * (wanted + margins) * line / 2;
        var place = layer.Place with { X = (center.X + middle * ax) / canvas.Width, Y = (center.Y + middle * ay) / canvas.Height };
        if (render(layer with { Place = place, TextBox = wanted }) is { } drawn)
        {
            this.SetLayers(this._layers.With(this._selectedLayer, drawn));
            this.Update();
        }
    }

    /// <summary>The selected text layer's box handles in the control — the middles of its left and right sides, turned with it —; none without a box.</summary>
    private PointF[]? BoxHandles(Rectangle canvas)
    {
        if (this.SelectedLayer is not { Visible: true, TextBox: not null } layer || canvas.IsEmpty)
        {
            return null;
        }

        var box = layer.Place.BoxSize(layer.Shown, canvas.Size);
        PointF[] points = [new(-box.Width / 2, 0), new(box.Width / 2, 0)];
        using var matrix = layer.Place.ToCanvas(canvas.Size);
        matrix.TransformPoints(points);
        return [.. points.Select(p => new PointF(p.X + canvas.X, p.Y + canvas.Y))];
    }

    /// <summary>The side of the selected text box whose handle <paramref name="location"/> grabs, while the layers take the mouse: -1 the left, 1 the right, 0 none.</summary>
    private int OnBoxHandle(Point location)
    {
        if (!this.LayersTakeMouse || this.BoxHandles(this.CanvasBounds()) is not { } handles)
        {
            return 0;
        }

        double reach = this.LogicalToDeviceUnits(BoxHandle + 3);
        for (int i = 0; i < handles.Length; i++)
        {
            double dx = location.X - handles[i].X, dy = location.Y - handles[i].Y;
            if (dx * dx + dy * dy <= reach * reach)
            {
                return i == 0 ? -1 : 1;
            }
        }

        return 0;
    }

    /// <summary>A move of a layer ends: drawn again in full. Whether a layer was pressed.</summary>
    private bool EndLayerPress()
    {
        if (this._pressedLayer < 0 && !this._rotatingLayer && this._resizingBox == 0)
        {
            return false;
        }

        // A drag's guides go with it.
        if (this._pressedLayer >= 0)
        {
            this.Invalidate();
        }

        this._pressedLayer = -1;
        this._copyDrag = null;
        this._rotatingLayer = false;
        this._resizingBox = 0;
        this.Cursor = Cursors.Default;
        this.RedrawLayerArea(this.SelectedLayer, fast: false);
        return true;
    }

    /// <summary>
    /// The wheel over the selected layer: each notch grows or shrinks it by 5 %, or with Shift turns it by
    /// 5°. Elsewhere it is the cells' wheel. Whether the layers took it.
    /// </summary>
    private bool LayerWheel(MouseEventArgs e)
    {
        if (!this.LayersTakeMouse || this.SelectedLayer is not { } layer || this._pressed >= 0 || this._pressedLayer >= 0 || this._resizingBox != 0 || !this.OnSelectedLayer(e.Location))
        {
            this._layerWheelDelta = 0;
            return false;
        }

        this._layerWheelDelta += e.Delta;
        int notches = this._layerWheelDelta / WheelNotch;
        this._layerWheelDelta -= notches * WheelNotch;
        if (notches == 0)
        {
            return true;
        }

        var place = (ModifierKeys & Keys.Shift) != 0
            ? layer.Place.WithAngle(layer.Place.Angle + notches * LayerTurnNotch)
            : layer.Place.WithSize(layer.Place.Size * Math.Pow(LayerNotch, notches));
        this.SetLayers(this._layers.With(this._selectedLayer, layer with { Place = place }));

        // The burst is one step of the undo history, drawn in full once it rests.
        this._layerWheeled = true;
        this._wheelEnd.Stop();
        this._wheelEnd.Start();
        return true;
    }

    /// <summary>The selected layer's outline, a helper indicator: its turned box, green over the black halo; preview only.</summary>
    private void PaintLayerSelection(Graphics g, Rectangle canvas)
    {
        if (!this._layersActive || !this._layersShown || this.SelectedLayer is not { Visible: true } layer || this._dragging)
        {
            return;
        }

        var corners = layer.Place.Corners(layer.Shown, canvas.Size);
        for (int i = 0; i < corners.Length; i++)
        {
            corners[i] = new PointF(corners[i].X + canvas.X, corners[i].Y + canvas.Y);
        }

        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var halo = new Pen(HelperHalo, this.LogicalToDeviceUnits(LayerHaloWidth)) { LineJoin = LineJoin.Miter })
        {
            g.DrawPolygon(halo, corners);
        }

        using (var outline = new Pen(this._pressedLayer >= 0 ? Color.White : HelperColor, this.LogicalToDeviceUnits(LayerOutlineWidth)) { LineJoin = LineJoin.Miter })
        {
            g.DrawPolygon(outline, corners);
        }

        // The rotation handle: a stem from the top edge's middle, a knob at its end; white while hovered or dragged.
        var (from, knob) = this.RotationHandle(layer, canvas);
        float radius = this.LogicalToDeviceUnits(RotationKnob);
        var color = this._rotatingLayer || this._hoveringRotation ? Color.White : HelperColor;
        using (var halo = new Pen(HelperHalo, this.LogicalToDeviceUnits(LayerHaloWidth)))
        {
            g.DrawLine(halo, from, knob);
            g.DrawEllipse(halo, knob.X - radius, knob.Y - radius, 2 * radius, 2 * radius);
        }

        using (var stem = new Pen(color, this.LogicalToDeviceUnits(LayerOutlineWidth)))
        {
            g.DrawLine(stem, from, knob);
        }

        using (var fill = new SolidBrush(color))
        {
            g.FillEllipse(fill, knob.X - radius, knob.Y - radius, 2 * radius, 2 * radius);
        }

        // A text box's side handles: a square on each side's middle, turned with it; white while hovered or dragged.
        if (this.BoxHandles(canvas) is { } handles)
        {
            float half = this.LogicalToDeviceUnits(BoxHandle);
            float halo = this.LogicalToDeviceUnits(2);
            var state = g.Save();
            for (int i = 0; i < handles.Length; i++)
            {
                int side = i == 0 ? -1 : 1;
                g.ResetTransform();
                g.TranslateTransform(handles[i].X, handles[i].Y);
                g.RotateTransform((float)layer.Place.Angle);
                using (var dark = new SolidBrush(HelperHalo))
                {
                    g.FillRectangle(dark, -half - halo, -half - halo, 2 * (half + halo), 2 * (half + halo));
                }

                using var square = new SolidBrush(this._resizingBox == side || this._hoveredBoxSide == side ? Color.White : HelperColor);
                g.FillRectangle(square, -half, -half, 2 * half, 2 * half);
            }

            g.Restore(state);
        }

        g.SmoothingMode = smoothing;
    }

    /// <summary>The rotation handle of <paramref name="layer"/> in the control: the middle of its top edge, and its knob's center beyond it, turned with it.</summary>
    private (PointF From, PointF Knob) RotationHandle(Layer layer, Rectangle canvas)
    {
        var box = layer.Place.BoxSize(layer.Shown, canvas.Size);
        PointF[] points = [new(0, -box.Height / 2), new(0, -box.Height / 2 - this.LogicalToDeviceUnits(RotationStem))];
        using var matrix = layer.Place.ToCanvas(canvas.Size);
        matrix.TransformPoints(points);
        return (new PointF(points[0].X + canvas.X, points[0].Y + canvas.Y), new PointF(points[1].X + canvas.X, points[1].Y + canvas.Y));
    }

    /// <summary>Whether <paramref name="location"/> grabs the selected layer's rotation handle, while the layers take the mouse.</summary>
    private bool OnRotationHandle(Point location)
    {
        var canvas = this.CanvasBounds();
        if (!this.LayersTakeMouse || this.SelectedLayer is not { Visible: true } layer || canvas.IsEmpty)
        {
            return false;
        }

        var knob = this.RotationHandle(layer, canvas).Knob;
        double reach = this.LogicalToDeviceUnits(RotationKnob + 3);
        double dx = location.X - knob.X, dy = location.Y - knob.Y;
        return dx * dx + dy * dy <= reach * reach;
    }

    /// <summary>Repaints where <paramref name="layer"/>'s outline is drawn.</summary>
    private void InvalidateLayerOutline(Layer? layer)
    {
        var canvas = this.CanvasBounds();
        if (layer is not null && !canvas.IsEmpty)
        {
            var bounds = this.LayerBounds(layer, canvas.Size);
            bounds.Offset(canvas.Location);
            this.Invalidate(bounds);
        }
    }

    /// <summary>The area <paramref name="layer"/> covers on the canvas, its outline's width around it.</summary>
    private Rectangle LayerBounds(Layer layer, Size canvas)
    {
        var corners = layer.Place.Corners(layer.Shown, canvas);
        var bounds = Rectangle.FromLTRB(
            (int)Math.Floor(corners.Min(c => c.X)),
            (int)Math.Floor(corners.Min(c => c.Y)),
            (int)Math.Ceiling(corners.Max(c => c.X)),
            (int)Math.Ceiling(corners.Max(c => c.Y)));
        // The rotation handle reaches beyond the box, whichever way the layer is turned.
        int margin = this.LogicalToDeviceUnits(LayerHaloWidth + RotationStem + RotationKnob) + 2;
        bounds.Inflate(margin, margin);
        return bounds;
    }

    /// <summary>
    /// The layers changed from <paramref name="before"/> to <paramref name="after"/>: only the area of the one
    /// layer that changed is drawn again — fast during a gesture —, else the whole grid.
    /// </summary>
    private void RedrawLayersChange(GridLayers before, GridLayers after)
    {
        if (!this._layersShown)
        {
            this.Invalidate();
            return;
        }

        var canvas = this.CanvasBounds();
        int changed = before.Count == after.Count
            ? Enumerable.Range(0, after.Count).Count(i => before.Items[i] != after.Items[i])
            : -1;
        if (changed == 0)
        {
            this.Invalidate();
            return;
        }

        if (changed != 1 || canvas.IsEmpty)
        {
            this.RedrawAll();
            return;
        }

        int index = Enumerable.Range(0, after.Count).First(i => before.Items[i] != after.Items[i]);
        var area = Rectangle.Union(this.LayerBounds(before.Items[index], canvas.Size), this.LayerBounds(after.Items[index], canvas.Size));
        this.RedrawArea(area, fast: this.InGesture);
    }

    /// <summary>Draws <paramref name="layer"/>'s area again into the cached preview: a new frame of its content, its motion.</summary>
    private void RedrawLayerArea(Layer? layer, bool fast)
    {
        var canvas = this.CanvasBounds();
        if (layer is not null && !canvas.IsEmpty)
        {
            this.RedrawArea(this.LayerBounds(layer, canvas.Size), fast);
        }
    }

    /// <summary>The cache dropped: the whole grid is drawn again at the next paint.</summary>
    private void RedrawAll()
    {
        this._cache?.Dispose();
        this._cache = null;
        this.Invalidate();
    }

    /// <summary>
    /// Draws <paramref name="area"/> of the canvas again into the cached preview — the cells under it, the
    /// borders, then the layers — and repaints it: what a layer that moved, turned or played leaves.
    /// </summary>
    private void RedrawArea(Rectangle area, bool fast)
    {
        var canvas = this.CanvasBounds();
        if (this._cache is null || this._cache.Size != canvas.Size)
        {
            this.Invalidate();
            return;
        }

        // No cell under the layers: the whole canvas is drawn again, the layers alone.
        if (this._layout is null)
        {
            this.RedrawAll();
            return;
        }

        area.Intersect(new Rectangle(Point.Empty, canvas.Size));
        if (area.IsEmpty)
        {
            return;
        }

        var slots = this._layout.Cells(canvas.Size);
        var cells = Compositor.Cells(this._layout, canvas.Size, this._borders);
        var seams = this.SeamsOf(cells);
        using (var g = Graphics.FromImage(this._cache))
        {
            g.SetClip(area);
            g.Clear(Color.Transparent);
            if (this._gridBackground is { } background)
            {
                background.Paint(g, new Rectangle(Point.Empty, canvas.Size), this.GridColorsOf(cells));
                this.PaintBackgroundImage(g, canvas.Size, fast);
            }

            for (int i = 0; i < cells.Length && i < this._images.Count; i++)
            {
                if (cells[i].IntersectsWith(area))
                {
                    Compositor.DrawCell(g, this.FrameOf(this._images[i]), cells[i], fast, seams);
                }
            }

            this._borders?.Draw(g, slots, canvas.Size);
            this.DrawLayersInto(g, canvas.Size, fast);
        }

        this._borders?.CutCorners(this._cache, area);
        area.Offset(canvas.Location);
        this.Invalidate(area);
    }

    /// <summary>The shown layers drawn into <paramref name="g"/>, at the grid's time, within its clip.</summary>
    private void DrawLayersInto(Graphics g, Size canvas, bool fast)
    {
        if (this.ShownLayers is { } layers)
        {
            Compositor.DrawLayers(g, [.. layers.Items.Select(l => new LayerFrame(l.FrameAt(this._player.MotionTime(l.Image)), l.Place))], canvas, fast);
        }
    }

    /// <summary>The layer showing <paramref name="image"/>, or <c>null</c>.</summary>
    private Layer? LayerOf(SourceImage image) => this._layers.Items.FirstOrDefault(l => l.Image == image);

    /// <summary>
    /// Opens the selected layer's edit view (workfiles/20261029-layers.md § Edit View): the grid set aside,
    /// the canvas takes the layer's shape and holds it alone as its one cell, upright and selected — so
    /// every tool of a cell works on it: the effects toolbar, the blur's bars, the crop's edit view, the
    /// wheel's zoom, the drag within the box. Its look changes as the layer's; its place is left alone.
    /// </summary>
    public void BeginLayerEdit()
    {
        if (this._edit is null)
        {
            this.EditOpening?.Invoke(this, EventArgs.Empty);
        }

        if (this._edit is not null || this.SelectedLayer is not { Visible: true } layer || this._locked || !this._layersShown)
        {
            return;
        }

        this.CancelEyedropper();
        this.EndLayerPress();
        this.EndDrag();
        this.EndKeyPan();
        this._edit = new EditState(this._selectedLayer, [.. this._images], this._layout, this._ratio, this.FreeRatio, this._borders, this._seams, this._gridBackground);
        this._images.Clear();
        layer.Image.Look = layer.Look;
        this._images.Add(layer.Image);
        this._layout = GridLayout.Default(1);
        this._borders = null;
        this._seams = null;
        this._gridBackground = null;
        this._selected = 0;
        this.ResetHover();
        this._ratio = this.EditRatio();
        this.EnterOrLeaveEdit();
    }

    /// <summary>Closes a layer's edit view: the grid given back as it was, the layer selected with the look it got.</summary>
    public void EndLayerEdit()
    {
        if (this._edit is not { } edit)
        {
            return;
        }

        this.CancelEyedropper();
        this.EndDrag();
        this.EndLive();
        this.EndKeyPan();
        this._edit = null;
        this._images.Clear();
        this._images.AddRange(edit.Images);
        this._layout = edit.Layout;
        this._borders = edit.Borders;
        this._seams = edit.Seams;
        this._gridBackground = edit.Background;
        this._ratio = edit.Ratio;
        this._selected = -1;
        this._selectedLayer = edit.Layer >= 0 && edit.Layer < this._layers.Count ? edit.Layer : -1;
        this.ResetHover();
        this.EnterOrLeaveEdit();
    }

    /// <summary>The preview drawn and played anew for the grid it now shows, and the window told.</summary>
    private void EnterOrLeaveEdit()
    {
        this._cache?.Dispose();
        this._cache = null;
        this.FitPagesToCells();
        this.SyncPlayer();
        this.Invalidate();
        this.ContentVersion++;
        this.LayerEditChanged?.Invoke(this, EventArgs.Empty);
        this.SelectedImageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The hover of a cell, its bars and its separators forgotten: the cells under the mouse changed.</summary>
    private void ResetHover()
    {
        this._hovered = -1;
        this._hoveringClose = false;
        this._hoveringHandle = false;
        this._hoveredBar = null;
        this._hoveredCorner = null;
        this._hoveringKept = false;
        this._hoveredSeparator = null;
        this._hoveringRotation = false;
        this._fittedName = null;
    }

    /// <summary>The edit view's canvas ratio: the edited layer's box, its content as shown.</summary>
    private double EditRatio()
    {
        if (this._edit is { EditsBackground: true } background)
        {
            return this.BackgroundEditRatio(background);
        }

        var image = this._images.Count > 0 ? this._images[0] : null;
        var shown = image is null ? new Size(1, 1) : image.Look.Shown(image.Bitmap.Size);
        return Math.Clamp(shown.Width / (double)Math.Max(1, shown.Height), 0.05, 20);
    }

    /// <summary>In the edit view, the layer takes the look its cell was just given: the undo history and the exports read the layer.</summary>
    private void SyncEditedLayer(SourceImage image)
    {
        this.SyncEditedBackground(image);
        if (this._edit is { EditsBackground: false } edit && edit.Layer >= 0 && edit.Layer < this._layers.Count && this._layers.Items[edit.Layer] is var layer
            && layer.Image == image && layer.Look != image.Look)
        {
            this._layers = this._layers.With(edit.Layer, layer with { Look = image.Look });
        }
    }

    /// <summary>The frames of the shown layers' contents are decoded at the size of their boxes.</summary>
    private void UpdateLayerDisplaySizes()
    {
        var canvas = this.CanvasBounds();
        if (this.ShownLayers is not { } layers || canvas.IsEmpty)
        {
            return;
        }

        foreach (var layer in layers.Items)
        {
            var cell = Compositor.LayerCell(new LayerFrame(layer.FrameAt(TimeSpan.Zero), layer.Place), canvas.Size);
            if (cell.Width > 0 && cell.Height > 0)
            {
                this._player.SetDisplaySize(layer.Image, FrameDisplaySize(layer.Image, cell));
            }
        }
    }
}
