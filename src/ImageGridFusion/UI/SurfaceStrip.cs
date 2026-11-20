namespace ImageGridFusion.UI;

/// <summary>
/// The Surfaces tab's surfaces as option thumbnails (workfiles/20261120-surface-thumbnails.md § The Surface Strip): one
/// item per surface, its first image drawn by <see cref="PaintPreview"/>, its number and duration below, the active one
/// pressed. The window says what each item shows; a click picks a surface.
/// </summary>
internal sealed class SurfaceStrip : ThumbnailStrip<int>
{
    private Func<int, bool> _isActive = _ => false;
    private Func<int, string> _label = _ => "";
    private Func<int, string> _tip = _ => "";

    public SurfaceStrip()
        : base([0])
    {
        this.FitSize();
    }

    /// <summary>Draws a surface's preview into its box; the box is outlined by the strip afterwards.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Action<Graphics, int, Rectangle>? PaintPreview { get; set; }

    protected override Size Box => EffectBox;

    /// <summary>The strip showing <paramref name="count"/> surfaces, told which is active, how each is named and its tooltip.</summary>
    public void Show(int count, Func<int, bool> isActive, Func<int, string> label, Func<int, string> tip)
    {
        this._isActive = isActive;
        this._label = label;
        this._tip = tip;
        if (this.Values.Count != count)
        {
            this.SetValues(Enumerable.Range(0, Math.Max(1, count)));
        }
        else
        {
            this.FitSize();
            this.Invalidate();
        }
    }

    protected override bool IsPressed(int value) => this._isActive(value);

    protected override string Label(int value) => this._label(value);

    protected override string Tip(int value) => this._tip(value);

    protected override void PaintThumbnail(Graphics g, int value, Rectangle box, bool pressed)
    {
        this.Fill(g, SystemColors.ControlDark, box);
        var state = g.Save();
        g.SetClip(box);
        this.PaintPreview?.Invoke(g, value, box);
        g.Restore(state);
        this.Outline(g, box);
    }
}
