namespace ImageGridFusion.UI;

/// <summary>One part of the line under a ready media's caption: its icon, its short text, its long wording.</summary>
internal readonly record struct OriginPart(UiIcon Icon, string Text, string Tip);

/// <summary>
/// One origin part as a download tile's thumbnail shows it: its icon in a medallion, and the age of a rating under 18 in
/// a dark label joined to it — <c>null</c> otherwise (workfiles/20261123-download-history-ratings.md § Tiles).
/// </summary>
internal readonly record struct OriginBadge(UiIcon Icon, string? Label);

/// <summary>
/// The line under the URL zone's caption, saying what is known of the ready media's origin — its rating, the X account
/// it needed — each part its icon in full color, as every icon of the app (RULES.md § Icons), then its short text; the
/// last text cut with … when the zone is narrow, the long wording in the tooltip. Hidden while nothing is known
/// (workfiles/20261114-x-account-login.md § URL Zone Caption).
/// </summary>
internal sealed class UrlOriginLine : Control
{
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

    // In logical pixels: between an icon and its text.
    private const int IconGap = 3;

    private readonly ToolTip _toolTip = new();
    private IReadOnlyList<OriginPart> _parts = [];

    public UrlOriginLine()
    {
        this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        this.Visible = false;
    }

    /// <summary>The parts shown; none hides the line.</summary>
    public void SetParts(IReadOnlyList<OriginPart> parts)
    {
        this._parts = parts;
        this._toolTip.SetToolTip(this, parts.Count == 0 ? null : string.Join("\n", parts.Select(p => p.Tip)));
        this.Visible = parts.Count > 0;
        this.Invalidate();
    }

    /// <summary>One line: the font's height, or the icon's when taller.</summary>
    public int LineHeight => Math.Max(this.Font.Height, this.LogicalToDeviceUnits(UiIcons.LogicalSize));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var back = new SolidBrush(this.BackColor))
        {
            g.FillRectangle(back, this.ClientRectangle);
        }

        int iconSize = this.LogicalToDeviceUnits(UiIcons.LogicalSize);
        int gap = this.LogicalToDeviceUnits(IconGap);
        string separator = UrlCaption.Separator;
        int x = 0;
        for (int i = 0; i < this._parts.Count && x < this.Width; i++)
        {
            var part = this._parts[i];
            g.DrawImage(part.Icon.At(iconSize), new Rectangle(x, (this.Height - iconSize) / 2, iconSize, iconSize));
            x += iconSize + gap;

            string text = i < this._parts.Count - 1 ? part.Text + separator : part.Text;
            int width = TextRenderer.MeasureText(g, text, this.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            var box = new Rectangle(x, 0, Math.Max(0, Math.Min(width, this.Width - x)), this.Height);
            TextRenderer.DrawText(g, text, this.Font, box, this.ForeColor, Flags);
            x += width;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
