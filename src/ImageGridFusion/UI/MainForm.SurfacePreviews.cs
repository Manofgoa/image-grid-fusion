using ImageGridFusion.Composition;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The Surfaces tab's thumbnails (workfiles/20261120-surface-thumbnails.md): each surface's first image drawn with its
/// cell's look, animated at the interval a right click on the strip sets, and a tooltip saying what the surface holds.
/// </summary>
internal sealed partial class MainForm
{
    /// <summary>The strip's previews, its clock and its menu.</summary>
    private void BuildSurfacePreviews()
    {
        this._surfacePreviews = new SurfacePreviews(this._surfaceStrip);
        this._surfacePreviews.FrameBuilt += (_, _) => this._surfaceStrip.Invalidate();
        this._surfaceStrip.PaintPreview = this.PaintSurfacePreview;
        this._surfaceStrip.Picked += (_, index) => this.SwitchSurface(index);

        foreach (int interval in SurfacePreview.Intervals)
        {
            var item = new ToolStripMenuItem(interval == 0
                ? Strings.SurfaceMenuNotAnimated
                : Texts.Format(Strings.SurfaceMenuEvery, Texts.Number(interval / 1000.0, "0.00"))) { Tag = interval };
            item.Click += (_, _) => this.SetSurfacePreviewInterval(interval);
            this._surfaceMenuAnimation.DropDownItems.Add(item);
        }

        this._surfaceMenu.Items.Add(this._surfaceMenuAnimation);
        this._surfaceMenu.Opening += (_, _) =>
        {
            foreach (ToolStripMenuItem item in this._surfaceMenuAnimation.DropDownItems)
            {
                item.Checked = (int)item.Tag! == this._surfacePreviewInterval;
            }
        };
        UiIcons.Set(this._surfaceMenuAnimation, UiIcons.SurfacePreviewAnimation);
        UiIcons.Attach(this._surfaceMenu);
        this._surfaceStrip.ContextMenuStrip = this._surfaceMenu;

        this._surfacePreviewTimer.Tick += (_, _) => this.TickSurfacePreviews();
        this.TimeSurfacePreviews();
        this._surfacePreviewTimer.Start();
    }

    /// <summary>The clock at the interval chosen; Not animated, it still follows the surfaces' changes, twice a second.</summary>
    private void TimeSurfacePreviews() =>
        this._surfacePreviewTimer.Interval = this._surfacePreviewInterval > 0 ? this._surfacePreviewInterval : 500;

    /// <summary>A pick of the strip's menu: the interval in force from now on, remembered between sessions.</summary>
    private void SetSurfacePreviewInterval(int interval)
    {
        this._surfacePreviewInterval = interval;
        this.TimeSurfacePreviews();
        try
        {
            AppSettings.SaveSurfacePreviewInterval(interval);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedSurfacePreview, ex.Message), error: true);
        }

        this.TickSurfacePreviews();
    }

    /// <summary>
    /// One step of the thumbnails' animation while the Surfaces tab shows: the previews still wanted kept, the strip
    /// repainted; the tab hidden, every preview released.
    /// </summary>
    private void TickSurfacePreviews()
    {
        if (this._surfacePreviews is null)
        {
            return;
        }

        if (this._selectedGlobalEffect != GlobalEffect.Surfaces || !this.Visible || this.WindowState == FormWindowState.Minimized)
        {
            this._surfacePreviews.Keep([]);
            return;
        }

        if (this._surfacePreviewInterval > 0)
        {
            this._surfacePreviewTick++;
        }

        var wanted = new HashSet<SurfacePreviews.Key>();
        for (int i = 0; i < this._surfaces.Count; i++)
        {
            if (this.SurfacePreviewKey(i, this.SurfacePreviewBox()) is { } key)
            {
                wanted.Add(key);
            }
        }

        this._surfacePreviews.Keep(wanted);
        this._surfaceStrip.Invalidate();
    }

    /// <summary>The thumbnail's box in device pixels.</summary>
    private Size SurfacePreviewBox() => new(this._surfaceStrip.LogicalToDeviceUnits(56), this._surfaceStrip.LogicalToDeviceUnits(40));

    /// <summary>Draws surface <paramref name="index"/>'s preview into <paramref name="box"/>: its first image in its first cell's shape, centered.</summary>
    private void PaintSurfacePreview(Graphics g, int index, Rectangle box)
    {
        if (this._surfacePreviews is null || this.SurfacePreviewKey(index, box.Size) is not { } preview)
        {
            return;
        }

        var frame = this._surfacePreviews.FrameAt(preview, this._surfacePreviewTick);
        if (frame is null)
        {
            return;
        }

        var cell = preview.Cell;
        g.DrawImageUnscaled(frame, box.X + (box.Width - cell.Width) / 2, box.Y + (box.Height - cell.Height) / 2);
    }

    /// <summary>
    /// Surface <paramref name="index"/>'s preview: its first image — its first cell's content, cells holding none coming
    /// after —, the look it has in that surface, its first cell's shape fitted in <paramref name="box"/>; <c>null</c>
    /// for a surface without a cell image.
    /// </summary>
    private SurfacePreviews.Key? SurfacePreviewKey(int index, Size box)
    {
        SourceImage image;
        ImageLook look;
        GridLayout? layout;
        GridBorders? borders;
        if (index == this._activeSurface)
        {
            var images = this._preview.Images;
            if (images.Count == 0)
            {
                return null;
            }

            image = images[0];
            look = image.Look;
            layout = this._preview.ActiveLayout;
            borders = this.ActiveBorders;
        }
        else
        {
            if (index < 0 || index >= this._surfaces.Count || this._surfaces[index] is not { Cells.Count: > 0 } surface)
            {
                return null;
            }

            image = surface.Cells[0].Image;
            look = surface.Cells[0].Look;
            layout = surface.Layout;
            borders = surface.BordersOn ? surface.Borders : null;
        }

        if (layout is null)
        {
            return null;
        }

        double ratio = this._preview.CanvasRatio;
        var canvas = new Size(1000, Math.Max(1, (int)Math.Round(1000 / ratio)));
        var cells = Compositor.Cells(layout, canvas, borders);
        if (cells.Length == 0 || cells[0].Width <= 0 || cells[0].Height <= 0)
        {
            return null;
        }

        double scale = Math.Min((double)box.Width / cells[0].Width, (double)box.Height / cells[0].Height);
        var cell = new Size(Math.Max(1, (int)Math.Round(cells[0].Width * scale)), Math.Max(1, (int)Math.Round(cells[0].Height * scale)));
        return new SurfacePreviews.Key(image, look, cell, this._surfacePreviewInterval);
    }

    /// <summary>Surface <paramref name="index"/>'s tooltip: what it holds, then what a click and a right click do.</summary>
    private string SurfaceTip(int index)
    {
        var schedule = this.ShownSurfaceSchedule();
        string duration = Seconds(schedule.Durations[Math.Clamp(index, 0, schedule.Count - 1)]);
        SurfacePreview.Summary summary;
        if (index == this._activeSurface)
        {
            summary = new(
                index + 1,
                duration,
                this._activeDuration.Auto,
                this._preview.Images.Count,
                this._preview.ActiveLayout?.DisplayName,
                this._cascadeOn,
                this._bordersOn,
                this._seamsOn,
                this._gridBackgroundOn,
                this._layersOn ? this._preview.Layers.Own.Count : 0,
                [.. this._preview.Images.Select(GridPreview.SourceName)]);
        }
        else if (index >= 0 && index < this._surfaces.Count && this._surfaces[index] is { } surface)
        {
            summary = new(
                index + 1,
                duration,
                surface.Duration.Auto,
                surface.Cells.Count,
                surface.Layout?.DisplayName,
                surface.CascadeOn,
                surface.BordersOn,
                surface.SeamsOn,
                surface.GridBackgroundOn,
                surface.LayersOn ? surface.Layers.Count : 0,
                [.. surface.Cells.Select(c => GridPreview.SourceName(c.Image))]);
        }
        else
        {
            return "";
        }

        return SurfacePreview.Tip(summary) + Environment.NewLine + Strings.SurfaceTipClick;
    }

    private void DisposeSurfacePreviews()
    {
        this._surfacePreviewTimer.Dispose();
        this._surfacePreviews?.Dispose();
        this._surfacePreviews = null;
        this._surfaceMenu.Dispose();
    }
}
