using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ImageGridFusion.Composition;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The effects strip (workfiles/20261120-active-effects-visible.md): over the hovered and the selected target — a cell, a
/// layer while the Layers tab is selected, the Grid background's image while its tab is selected — a row of the icons of
/// the effects its look carries away from its default (<see cref="ActiveEffects"/>), at its top-left corner. Interaction
/// feedback, not a helper indicator: the icons in their own colors on a dark pill; preview only, never in
/// <see cref="Compositor"/>. An icon's tooltip says its effect's settings; a click selects the target and that effect's tab.
/// </summary>
internal sealed partial class GridPreview
{
    private const int StripIconSize = UiIcons.LogicalSize;
    private const int StripPad = 3;
    private const int StripGap = 2;
    private const float StruckIconOpacity = 0.45f;

    private int _stripLayer = -1;
    private (StripTarget Target, ImageEffect? Effect)? _stripHover;
    private string? _stripTip;
    private bool _backgroundActive;

    /// <summary>
    /// A click on an icon of the effects strip, its target selected first: the form selects that effect's tab, and with
    /// Ctrl held toggles the effect — off, or back on from struck (Iterations 6 and 7).
    /// </summary>
    public event EventHandler<EffectStripClick>? EffectStripClicked;

    /// <summary>Whether the Grid background tab of the Global toolbar is selected: only then does its image show its strip.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool BackgroundActive
    {
        get => this._backgroundActive;
        set
        {
            if (value != this._backgroundActive)
            {
                this._backgroundActive = value;
                this.Invalidate();
            }
        }
    }

    private enum StripKind
    {
        Cell,
        Layer,
        Background,
    }

    /// <summary>A target of a strip: its kind, its index (a cell's, a layer's), its look and its default — <c>null</c> for a cell's.</summary>
    private sealed record StripTarget(StripKind Kind, int Index, ImageLook Look, ImageLook? Defaults, Rectangle Anchor);

    /// <summary>An icon of a strip — <see cref="Entry"/> <c>null</c> for the <c>+N</c> chip, standing for <see cref="Hidden"/>.</summary>
    private sealed record StripItem(ActiveEffect? Entry, Rectangle Bounds, IReadOnlyList<ActiveEffect> Hidden)
    {
        public ImageEffect? Effect => this.Entry?.Effect;
    }

    private sealed record StripLayout(StripTarget Target, Rectangle Pill, IReadOnlyList<StripItem> Items);

    /// <summary>An icon of the effects strip clicked: its effect, and whether Ctrl was held — the effect then toggled.</summary>
    public readonly record struct EffectStripClick(ImageEffect Effect, bool Toggle);

    /// <summary>The strips shown now, in the order they are drawn: the background's first, then the cells', then the layers'.</summary>
    private List<StripLayout> StripLayouts()
    {
        var layouts = new List<StripLayout>();
        if (this._dragging || this._locked || this._eyedropper is not null || this._pressedLayer >= 0 || this._rotatingLayer)
        {
            return layouts;
        }

        var canvas = this.CanvasBounds();
        var cells = this.CellBounds();
        if (canvas.IsEmpty)
        {
            return layouts;
        }

        Rectangle below = Rectangle.Empty;
        if (this._backgroundActive && this.ShownBackgroundImage is { } background)
        {
            var target = new StripTarget(StripKind.Background, -1, background.Look, Composition.BackgroundImage.DefaultLookFor(background.Image), canvas);
            if (this.LayOutStrip(target, canvas.Top) is { } layout)
            {
                layouts.Add(layout);
                below = layout.Pill;
            }
        }

        foreach (int index in new[] { this._selected, this._hovered }.Distinct())
        {
            if (index < 0 || index >= this._images.Count || index >= cells.Length)
            {
                continue;
            }

            var image = this._images[index];
            ImageLook? defaults = this._edit is null ? null
                : this._edit.EditsBackground ? Composition.BackgroundImage.DefaultLookFor(image)
                : Layer.DefaultLook;
            this.AddStrip(layouts, new StripTarget(StripKind.Cell, index, image.Look, defaults, cells[index]), below);
        }

        if (this.LayersTakeMouse)
        {
            foreach (int index in new[] { this._selectedLayer, this._stripLayer }.Distinct())
            {
                if (index < 0 || index >= this._layers.Count || this._layers.Items[index] is not { Visible: true } layer)
                {
                    continue;
                }

                var corners = layer.Place.Corners(layer.Shown, canvas.Size);
                var upright = Rectangle.FromLTRB(
                    canvas.X + (int)Math.Floor(corners.Min(c => c.X)),
                    canvas.Y + (int)Math.Floor(corners.Min(c => c.Y)),
                    canvas.X + (int)Math.Ceiling(corners.Max(c => c.X)),
                    canvas.Y + (int)Math.Ceiling(corners.Max(c => c.Y)));
                upright.Intersect(canvas);
                if (!upright.IsEmpty)
                {
                    this.AddStrip(layouts, new StripTarget(StripKind.Layer, index, layer.Look, Layer.DefaultLook, upright), below);
                }
            }
        }

        return layouts;
    }

    /// <summary>Lays a strip out at its target's top-left corner, below the background's strip where they would meet.</summary>
    private void AddStrip(List<StripLayout> layouts, StripTarget target, Rectangle below)
    {
        if (this.LayOutStrip(target, target.Anchor.Top) is not { } layout)
        {
            return;
        }

        if (!below.IsEmpty && layout.Pill.IntersectsWith(below))
        {
            layout = this.LayOutStrip(target, below.Bottom + this.LogicalToDeviceUnits(StripGap) - this.LogicalToDeviceUnits(ButtonInset)) ?? layout;
        }

        layouts.Add(layout);
    }

    /// <summary>
    /// The strip of <paramref name="target"/>, its top at <paramref name="top"/> plus the buttons' inset: one icon per
    /// effect shown, on one row, the ones that do not fit given way to a <c>+N</c> chip; <c>null</c> when nothing shows
    /// or nothing fits.
    /// </summary>
    private StripLayout? LayOutStrip(StripTarget target, int top)
    {
        var effects = ActiveEffects.Of(target.Look, target.Defaults);
        if (effects.Count == 0)
        {
            return null;
        }

        int inset = this.LogicalToDeviceUnits(ButtonInset);
        int pad = this.LogicalToDeviceUnits(StripPad);
        int gap = this.LogicalToDeviceUnits(StripGap);
        int icon = this.LogicalToDeviceUnits(StripIconSize);
        var anchor = target.Anchor;

        // A cell keeps its × free at the right.
        int room = anchor.Width - 2 * inset - (target.Kind == StripKind.Cell ? this.CloseBounds(anchor).Width + gap : 0);
        int Width(int icons, int chip) => 2 * pad + icons * icon + Math.Max(0, icons - 1) * gap + (chip > 0 ? (icons > 0 ? gap : 0) + chip : 0);
        int ChipWidth(int hidden) => hidden == 0 ? 0 : TextRenderer.MeasureText(this.ChipText(hidden), this.Font).Width + gap;

        int shown = effects.Count;
        while (shown > 0 && Width(shown, ChipWidth(effects.Count - shown)) > room)
        {
            shown--;
        }

        int chipWidth = ChipWidth(effects.Count - shown);
        if (Width(shown, chipWidth) > room)
        {
            return null;
        }

        var pill = new Rectangle(anchor.X + inset, top + inset, Width(shown, chipWidth), icon + 2 * pad);
        var items = new List<StripItem>();
        int x = pill.X + pad;
        for (int i = 0; i < shown; i++)
        {
            items.Add(new StripItem(effects[i], new Rectangle(x, pill.Y + pad, icon, icon), []));
            x += icon + gap;
        }

        if (chipWidth > 0)
        {
            items.Add(new StripItem(null, new Rectangle(x, pill.Y + pad, chipWidth, icon), [.. effects.Skip(shown)]));
        }

        return new StripLayout(target, pill, items);
    }

    private string ChipText(int hidden) => Texts.Format(Strings.UiEffectsStripMore, hidden);

    /// <summary>Draws the strips over the cells, the hovered icon lighter.</summary>
    private void PaintEffectsStrips(Graphics g)
    {
        int size = this.LogicalToDeviceUnits(StripIconSize);
        using var fill = new SolidBrush(Color.FromArgb(190, 0, 0, 0));
        using var hot = new SolidBrush(Color.FromArgb(80, 255, 255, 255));
        int halo = this.LogicalToDeviceUnits(StripGap) / 2 + 1;
        foreach (var layout in this.StripLayouts())
        {
            g.FillRectangle(fill, layout.Pill);
            foreach (var item in layout.Items)
            {
                if (this._stripHover is { } hover && hover.Target == layout.Target && hover.Effect == item.Effect)
                {
                    g.FillRectangle(hot, Rectangle.Inflate(item.Bounds, halo, halo));
                }

                if (item.Entry is { On: true } on)
                {
                    g.DrawImage(UiIcons.Effect(on.Effect).At(size), item.Bounds);
                }
                else if (item.Entry is { } off)
                {
                    this.PaintStruckIcon(g, UiIcons.Effect(off.Effect).At(size), item.Bounds);
                }
                else
                {
                    TextRenderer.DrawText(
                        g, this.ChipText(item.Hidden.Count), this.Font, item.Bounds, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
        }
    }

    /// <summary>
    /// An effect off, still reachable: its icon faded, struck through from its bottom-left to its top-right corner — red
    /// over a dark halo, not a helper indicator's green (Iteration 7).
    /// </summary>
    private void PaintStruckIcon(Graphics g, Bitmap icon, Rectangle bounds)
    {
        using (var faded = new ImageAttributes())
        {
            faded.SetColorMatrix(new ColorMatrix { Matrix33 = StruckIconOpacity });
            g.DrawImage(icon, bounds, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, faded);
        }

        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float width = Math.Max(2, this.LogicalToDeviceUnits(2));
        var from = new PointF(bounds.Left + 1, bounds.Bottom - 1);
        var to = new PointF(bounds.Right - 1, bounds.Top + 1);
        using (var halo = new Pen(Color.FromArgb(200, 0, 0, 0), width + 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(halo, from, to);
        }

        using (var line = new Pen(Color.FromArgb(235, 64, 64), width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(line, from, to);
        }

        g.Restore(state);
    }

    /// <summary>The icon of a strip under <paramref name="location"/>, the strip drawn last first.</summary>
    private (StripTarget Target, StripItem Item)? StripHitAt(Point location)
    {
        var layouts = this.StripLayouts();
        for (int i = layouts.Count - 1; i >= 0; i--)
        {
            if (!layouts[i].Pill.Contains(location))
            {
                continue;
            }

            foreach (var item in layouts[i].Items)
            {
                if (Rectangle.Inflate(item.Bounds, this.LogicalToDeviceUnits(StripGap), this.LogicalToDeviceUnits(StripPad)).Contains(location))
                {
                    return (layouts[i].Target, item);
                }
            }

            return null;
        }

        return null;
    }

    /// <summary>
    /// Follows the mouse for the strips: the layer under it while the layers take it, the icon under it — its tooltip, its
    /// hand cursor. Whether the cursor is over an icon.
    /// </summary>
    private bool UpdateStripHover(Point? location)
    {
        int layer = location is { } point && this.LayersTakeMouse ? this.LayerAt(point) : -1;
        var hit = location is { } at ? this.StripHitAt(at) : null;
        (StripTarget, ImageEffect?)? hover = hit is { } found ? (found.Target, found.Item.Effect) : null;
        bool wasHit = this._stripHover is not null;
        if (layer != this._stripLayer || !Equals(hover, this._stripHover))
        {
            this._stripLayer = layer;
            this._stripHover = hover;
            this.Invalidate();
        }

        string? tip = hit is not { } shown ? null
            : shown.Item.Effect is { } effect ? ActiveEffects.Describe(shown.Target.Look, effect)
            : string.Join(Environment.NewLine, shown.Item.Hidden.Select(e => ActiveEffects.Describe(shown.Target.Look, e.Effect)));
        if (tip != this._stripTip)
        {
            this._stripTip = tip;
            this._toolTip.SetToolTip(this, tip);
        }

        if (hit is not null)
        {
            this.Cursor = Cursors.Hand;
        }
        else if (wasHit)
        {
            this.Cursor = Cursors.Default;
        }

        return hit is not null;
    }

    /// <summary>
    /// A press on a strip's icon: its target selected — a cell, a layer, the background's edit view opened — then, on an
    /// effect's icon, that effect's tab, the effect toggled with Ctrl held. Whether the strip took the press.
    /// </summary>
    private bool StripMouseDown(MouseEventArgs e)
    {
        if (this.StripHitAt(e.Location) is not { } hit)
        {
            return false;
        }

        switch (hit.Target.Kind)
        {
            case StripKind.Cell:
                this.Select(hit.Target.Index);
                break;
            case StripKind.Layer:
                this.SelectLayer(hit.Target.Index);
                break;
            default:
                this.BeginBackgroundEdit();
                break;
        }

        if (hit.Item.Effect is { } effect)
        {
            this.EffectStripClicked?.Invoke(this, new EffectStripClick(effect, Toggle: (ModifierKeys & Keys.Control) != 0));
        }

        this.UpdateStripHover(e.Location);
        return true;
    }
}
