using ImageGridFusion.Composition;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The surface cascade (workfiles/20261106-surface-cascade.md): several work surfaces — each its cells, layout, layers,
/// Borders, Seams, cell Cascade and Grid background — played one after the other in the preview and the exported video,
/// the format, the Soundtrack and the Fade shared. The active surface is the live grid; the others wait as
/// <see cref="SurfaceState"/>s. Its options live in the Surfaces tab of the Global toolbar (layout A).
/// </summary>
internal sealed partial class MainForm
{
    // Every surface but the active one — its slot null, the active surface standing in the live grid —, which one is
    // active, the Surfaces effect on, and the active surface's duration.
    private List<SurfaceState?> _surfaces = [null];
    private int _activeSurface;
    private bool _surfacesOn;
    private SurfaceDuration _activeDuration = SurfaceDuration.Initial;

    // The transport's All surfaces checkbox: the preview plays the sequence — the active surface following the clock —
    // rather than the active one alone (workfiles/20261120-surface-cascade-full-preview.md). Out of the undo history.
    private bool _playsSequence;
    private readonly CheckBox _allSurfaces = new() { Text = Strings.MainAllSurfaces, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 3, 3, 3) };
    private bool _showingAllSurfaces;

    // Set while another surface is put in place: the grid's own events then change nothing of the surfaces.
    private bool _switchingSurface;

    // The Surfaces tab's options: one thumbnail per surface, the buttons acting on the active one, its duration.
    private readonly SurfaceStrip _surfaceStrip = new() { Anchor = AnchorStyles.Left };

    // The thumbnails' previews, their animation's clock and the menu setting its interval
    // (workfiles/20261120-surface-thumbnails.md § Animation).
    private SurfacePreviews? _surfacePreviews;
    private readonly System.Windows.Forms.Timer _surfacePreviewTimer = new();
    private long _surfacePreviewTick;
    private int _surfacePreviewInterval = AppSettings.SurfacePreviewInterval;
    private readonly ContextMenuStrip _surfaceMenu = new();
    private readonly ToolStripMenuItem _surfaceMenuAnimation = new(Strings.SurfaceMenuAnimation);
    private readonly Button _surfaceAdd = IconButton();
    private readonly Button _surfaceDuplicate = IconButton();
    private readonly Button _surfaceDelete = IconButton();
    private readonly Button _surfaceEarlier = IconButton();
    private readonly Button _surfaceLater = IconButton();
    private readonly CheckBox _surfaceAuto = new() { Text = Strings.MainSurfaceAuto, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 3, 3, 3) };
    private readonly TrackBar _surfaceDuration = OptionSlider(Tenths(SurfaceDuration.MinFixed), Tenths(SurfaceDuration.MaxFixed), 10, controlStep: 1);
    private readonly Label _surfaceDurationLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left };

    // A layer of the Layers options shown on every surface.
    private readonly CheckBox _layerOnEverySurface = new() { Text = Strings.MainLayerOnEverySurface, AutoSize = true, Anchor = AnchorStyles.Left };

    private static int Tenths(TimeSpan time) => (int)Math.Round(time.TotalSeconds * 10);

    /// <summary>The Surfaces tab's options and their events, and the Layers' multi-surface checkbox.</summary>
    private void BuildSurfaceOptions()
    {
        this._globalOptions[GlobalEffect.Surfaces].Controls.AddRange(
            [this._surfaceStrip, this._surfaceAdd, this._surfaceDuplicate, this._surfaceDelete, this._surfaceEarlier, this._surfaceLater, this._surfaceAuto, this._surfaceDuration, this._surfaceDurationLabel]);
        this._toolTip.SetToolTip(this._surfaceAdd, Strings.MainSurfaceAddTip);
        this._toolTip.SetToolTip(this._surfaceDuplicate, Strings.MainSurfaceDuplicateTip);
        this._toolTip.SetToolTip(this._surfaceDelete, Strings.MainSurfaceDeleteTip);
        this._toolTip.SetToolTip(this._surfaceEarlier, Strings.MainSurfaceMoveEarlierTip);
        this._toolTip.SetToolTip(this._surfaceLater, Strings.MainSurfaceMoveLaterTip);
        this._toolTip.SetToolTip(this._surfaceAuto, Strings.MainSurfaceAutoTip);
        this._toolTip.SetToolTip(this._surfaceDuration, Strings.MainSurfaceDurationTip);
        this._toolTip.SetToolTip(this._layerOnEverySurface, Strings.MainLayerOnEverySurfaceTip);
        this._surfaceAdd.AccessibleName = Strings.MainSurfaceAdd;
        this._surfaceDuplicate.AccessibleName = Strings.MainSurfaceDuplicate;
        this._surfaceDelete.AccessibleName = Strings.MainSurfaceDelete;
        this._surfaceEarlier.AccessibleName = Strings.MainSurfaceMoveEarlier;
        this._surfaceLater.AccessibleName = Strings.MainSurfaceMoveLater;

        this._surfaceAdd.Click += (_, _) => this.AddSurface(duplicate: false);
        this._surfaceDuplicate.Click += (_, _) => this.AddSurface(duplicate: true);
        this._surfaceDelete.Click += (_, _) => this.DeleteSurface();
        this._surfaceEarlier.Click += (_, _) => this.MoveSurface(-1);
        this._surfaceLater.Click += (_, _) => this.MoveSurface(1);
        this._surfaceAuto.Click += (_, _) => this.SetSurfaceDuration(this._activeDuration.WithAuto(this._surfaceAuto.Checked));
        this._surfaceDuration.ValueChanged += (_, _) =>
        {
            this._surfaceDurationLabel.Text = this.SurfaceDurationText();
            if (!this._syncingEffects)
            {
                this.SetSurfaceDuration(this._activeDuration.WithFixed(TimeSpan.FromSeconds(this._surfaceDuration.Value / 10.0)));
            }
        };

        this.BuildSurfacePreviews();

        // The multi-surface checkbox, a line of its own after the text's settings.
        ((FeatureLinesPanel)this._globalOptions[GlobalEffect.Layers]).AddLine(this._layerOnEverySurface);
        this._layerOnEverySurface.Click += (_, _) => this.SetLayerOnEverySurface(this._layerOnEverySurface.Checked);

        // The sequence playing, the surface the clock reaches becomes the active one.
        this._preview.SurfaceReached += (_, index) => this.FollowSurface(index);

        // The transport's All surfaces checkbox; disabled, its reason shown by the row it stands in, since a disabled
        // control takes no mouse.
        this._toolTip.SetToolTip(this._allSurfaces, Strings.MainAllSurfacesTip);
        this._allSurfaces.CheckedChanged += (_, _) =>
        {
            if (!this._showingAllSurfaces)
            {
                this.SetPlaysSequence(this._allSurfaces.Checked);
            }
        };
        this._rangeControls.MouseMove += (_, e) =>
        {
            bool over = !this._allSurfaces.Enabled && this._allSurfaces.Bounds.Contains(e.Location);
            if (over && !this._allSurfacesReasonShown)
            {
                var at = this._allSurfaces.Location;
                this._toolTip.Show(Strings.MainAllSurfacesOffTip, this._rangeControls, at.X, at.Y + this._allSurfaces.Height + 2);
            }
            else if (!over && this._allSurfacesReasonShown)
            {
                this._toolTip.Hide(this._rangeControls);
            }

            this._allSurfacesReasonShown = over;
        };
        this._rangeControls.MouseLeave += (_, _) =>
        {
            if (this._allSurfacesReasonShown)
            {
                this._toolTip.Hide(this._rangeControls);
                this._allSurfacesReasonShown = false;
            }
        };
    }

    // Whether the disabled All surfaces checkbox's reason shows.
    private bool _allSurfacesReasonShown;

    /// <summary>Whether the All surfaces checkbox applies: the Surfaces effect on, with two surfaces or more, not exporting.</summary>
    private bool AllSurfacesApply => this._surfacesOn && this._surfaces.Count > 1 && !this.IsExporting;

    /// <summary>The All surfaces checkbox on its state, enabled while it applies.</summary>
    private void ShowAllSurfaces()
    {
        this._showingAllSurfaces = true;
        this._allSurfaces.Checked = this._playsSequence;
        this._showingAllSurfaces = false;
        this._allSurfaces.Enabled = this.AllSurfacesApply;
    }

    /// <summary>
    /// The All surfaces checkbox checked or unchecked by the user: checked, the sequence plays on from where the clock
    /// stands; unchecked, the active surface loops alone.
    /// </summary>
    private void SetPlaysSequence(bool sequence)
    {
        if (!this.AllSurfacesApply || sequence == this._playsSequence)
        {
            this.ShowAllSurfaces();
            return;
        }

        this._playsSequence = sequence;
        this._preview.Surfaces = this.CurrentPlan;
        this.UpdateButtons();
    }

    /// <summary>
    /// The surfaces went from <paramref name="before"/> to as many as now: the checkbox checked again from one to two,
    /// unchecked back at one, kept otherwise.
    /// </summary>
    private void FollowSurfaceCount(int before) =>
        this._playsSequence = SurfaceSequence.AfterCount(this._playsSequence, before, this._surfaces.Count);

    /// <summary>
    /// The composed state changing while the sequence plays — every edit, by any route —: the preview pauses where it
    /// stands, on the surface edited; Play goes on with the sequence (Q&amp;A 2, 6).
    /// </summary>
    private void PauseSequenceOnEdit(GridChange change)
    {
        if (this._preview.PlaysSequence && change.ChangesGrid && !this._restoringState)
        {
            this._preview.PlaybackPaused = true;
        }
    }

    /// <summary>
    /// The sequence playing, the clock goes to the active surface's start (its first lap); paused there by an edit of the
    /// surfaces (<paramref name="pause"/>), else playing or paused as it was (Q&amp;A 7).
    /// </summary>
    private void SeekActiveSurfaceStart(bool pause)
    {
        if (!this._preview.PlaysSequence || this._preview.SurfaceSchedule is not { } schedule || this._activeSurface >= schedule.Count)
        {
            return;
        }

        this._preview.SeekPlayback(schedule.StartOf(this._activeSurface), scrub: false);
        if (pause)
        {
            this._preview.PlaybackPaused = true;
        }

        this.RefreshTransportPosition();
    }

    /// <summary>
    /// The timeline clicked or dragged, or a range handle, at <paramref name="time"/>: the active surface looping alone, a
    /// time in another surface's span makes that surface the active one, looping alone (Q&amp;A 8); then the grid goes there.
    /// </summary>
    private void SeekTimeline(TimeSpan time, bool scrub)
    {
        if (this._surfacesOn && !this._preview.PlaysSequence && this._preview.SurfaceSchedule is { Total.Ticks: > 0 } schedule
            && schedule.IndexAt(time) is var index && index != this._activeSurface)
        {
            this.SwitchSurface(index);
        }

        this._preview.SeekPlayback(time, scrub);
    }

    /// <summary>The Surfaces tab's buttons drawn at the monitor's DPI, the ones replaced disposed.</summary>
    private void UpdateSurfaceIcons(int size)
    {
        foreach (var (button, icon) in new (Button, UiIcon)[]
        {
            (this._surfaceAdd, UiIcons.AddSurface), (this._surfaceDuplicate, UiIcons.DuplicateSurface),
            (this._surfaceDelete, UiIcons.DeleteSurface), (this._surfaceEarlier, UiIcons.SurfaceEarlier),
            (this._surfaceLater, UiIcons.SurfaceLater),
        })
        {
            var previous = button.Image;
            button.Image = icon.Copy(size);
            previous?.Dispose();
        }
    }

    /// <summary>The surfaces as a step of the undo history holds them.</summary>
    private SurfaceDeck CaptureDeck() => new([.. this._surfaces], this._activeSurface, this._surfacesOn, this._activeDuration);

    /// <summary>The live grid as a surface: its cells, layout, own layers and per-surface effects, its duration.</summary>
    /// <remarks>
    /// Its grid length is read now, with the live looks: a surface put aside keeps it, its images possibly shared with
    /// another surface showing other looks.
    /// </remarks>
    private SurfaceState CaptureActiveSurface() => new(
        [.. this._preview.Images.Select(i => new CellState(i, i.Look))],
        this._preview.ActiveLayout,
        this._borders,
        this._bordersOn,
        this._seams,
        this._seamsOn,
        this._cascade,
        this._cascadeOn,
        this._preview.Layers.Own,
        this._layersOn,
        this._gridBackground,
        this._gridBackgroundOn,
        this._activeDuration,
        this.ActiveGridLength);

    /// <summary>The live grid's loop, the multi-surface layers left out: what the active surface's Auto duration takes.</summary>
    private TimeSpan ActiveGridLength
    {
        get
        {
            var shared = this._preview.Layers.OnEverySurface.Select(l => l.Image).ToHashSet();
            return Animation.GridLength(this._preview.Images, this.ActiveCascade, this.ActiveBesideCells.Where(i => !shared.Contains(i)));
        }
    }

    /// <summary>Whether a surface waiting holds <paramref name="image"/>: it is not let go while one does.</summary>
    private bool SurfacesHold(SourceImage image) => this._surfaces.Any(s => s is not null && s.Images.Contains(image));

    /// <summary>
    /// An image leaving the live grid goes to the undo history — unless another surface, or the live grid itself, still
    /// holds it: a surface put aside keeps its images, and a duplicated surface shares them.
    /// </summary>
    private void ReleaseLeavingImage(SourceImage image)
    {
        if (this.SurfacesHold(image) || this._preview.Images.Contains(image) || this._preview.Layers.IndexOf(image) >= 0 || this._gridBackground.Image?.Image == image)
        {
            return;
        }

        this._history.Release(image);
    }

    /// <summary>
    /// Puts <paramref name="surface"/> in the live grid, the multi-surface layers carried over it; nothing is let go — the
    /// surface left was put aside first — and the grid does not start over: the caller places the clock.
    /// </summary>
    private void ApplySurface(SurfaceState surface)
    {
        var shared = this._preview.Layers.OnEverySurface;
        this._switchingSurface = true;
        try
        {
            this._borders = surface.Borders;
            this._bordersOn = surface.BordersOn;
            this._seams = surface.Seams;
            this._seamsOn = surface.SeamsOn;
            this._cascade = surface.Cascade;
            this._cascadeOn = surface.CascadeOn;
            this._gridBackground = surface.GridBackground;
            this._gridBackgroundOn = surface.GridBackgroundOn;
            this._activeDuration = surface.Duration;
            this._preview.UseCascade(this.ActiveCascade);
            this._preview.Restore(surface.Cells, surface.Layout, this._preview.Format, this._preview.Custom, -1, restart: false);
            this._preview.Borders = this.ActiveBorders;
            this._preview.Seams = this.ActiveSeams;
            this._preview.GridBackground = this.ActiveGridBackground;
            this._preview.BackgroundsForcedOff = this._gridBackgroundOn;
            this._layersOn = surface.LayersOn;
            this._preview.SetLayers(GridLayers.Joined(surface.Layers, shared), -1);
            this._preview.LayersShown = this._layersOn;
        }
        finally
        {
            this._switchingSurface = false;
        }
    }

    /// <summary>
    /// The surfaces as the preview plays them: each one's length, the active one's computed live, and whether the
    /// sequence plays; <c>null</c> while the Surfaces effect is off.
    /// </summary>
    private SurfacePlan? CurrentPlan => this._surfacesOn
        ? new SurfacePlan([.. this._surfaces.Select(s => s?.Length)], this._activeSurface, this._activeDuration, this._playsSequence && this._surfaces.Count > 1)
        : null;

    /// <summary>
    /// The surfaces one after the other as they stand — the active one's length computed from the live grid, the
    /// multi-surface layers left out —; <c>null</c> while the Surfaces effect is off.
    /// </summary>
    private SurfaceSchedule? ActiveSchedule
    {
        get
        {
            if (!this._surfacesOn)
            {
                return null;
            }

            var active = this._activeDuration.Resolve(this.ActiveGridLength);
            return new SurfaceSchedule(this._surfaces.Select((s, i) => i == this._activeSurface ? active : s!.Length));
        }
    }

    /// <summary>Whether any surface holds something to draw: the live grid or one waiting.</summary>
    private bool SurfacesHaveContent => this._surfacesOn && this._surfaces.Any(s => s?.HasContent == true);

    /// <summary>The Surfaces effect as the Global toolbar's Reset and Clear all leave it: one surface, off, Auto.</summary>
    private bool SurfacesInitial => !this._surfacesOn && this._surfaces.Count == 1 && this._activeDuration == SurfaceDuration.Initial;

    /// <summary>The surfaces changed: the preview plays them as they stand, then the rows and the output buttons follow.</summary>
    private void ApplySurfaces()
    {
        this._preview.Surfaces = this.CurrentPlan;
        this.UpdateButtons();
    }

    /// <summary>
    /// Makes surface <paramref name="index"/> the active one — the live grid —, the one left put aside as it stands. Not a
    /// step of the undo history: a selection. While the sequence plays (<paramref name="followingClock"/>), the clock stays
    /// where it is; else the surface loops alone from its start.
    /// </summary>
    private void SwitchSurface(int index, bool followingClock = false)
    {
        if (index == this._activeSurface || index < 0 || index >= this._surfaces.Count || this.IsExporting)
        {
            return;
        }

        this._preview.EndLayerEdit();
        this.FlushTextRender();
        this._surfaces[this._activeSurface] = this.CaptureActiveSurface();
        var target = this._surfaces[index]!;
        this._surfaces[index] = null;
        this._activeSurface = index;
        this.ApplySurface(target);
        this.PlaySurfaces();
        if (!followingClock)
        {
            // A surface's button: the sequence playing, the clock goes to that surface's start (Q&A 7).
            this.SeekActiveSurfaceStart(pause: false);
        }

        this.UpdateButtons();
        if (!followingClock)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusSurface, index + 1, this._surfaces.Count));
        }
    }

    /// <summary>
    /// The preview plays the surfaces as they now stand: with the effect on, the plan places the clock — the active
    /// surface from its start, or the sequence where it stands —; off, the grid starts over.
    /// </summary>
    private void PlaySurfaces()
    {
        var plan = this.CurrentPlan;
        this._preview.Surfaces = plan;
        if (plan is null)
        {
            this._preview.StartOver();
        }
    }

    /// <summary>The sequence playing has reached surface <paramref name="index"/>: it becomes the active one, the clock going on.</summary>
    private void FollowSurface(int index)
    {
        // Never under a gesture, a button held, a color dialog or an edit view: the next tick of the player asks again.
        if (this._playsSequence && this._surfacesOn && !this._switchingSurface
            && !this._preview.InGesture && MouseButtons == MouseButtons.None && !this._preview.EditingLayer)
        {
            this.SwitchSurface(index, followingClock: true);
        }
    }

    /// <summary>
    /// A new surface after the active one — empty, or a copy of the active one (<paramref name="duplicate"/>), sharing its
    /// images, their looks its own from then on —, made the active one; it turns the Surfaces effect on.
    /// </summary>
    private void AddSurface(bool duplicate)
    {
        if (this.IsExporting)
        {
            return;
        }

        this._preview.EndLayerEdit();
        this.FlushTextRender();
        var current = this.CaptureActiveSurface();
        var added = duplicate ? current : SurfaceState.Empty(GridBorders.Initial(AppSettings.DefaultBorderColor, this._roundedByDefault));
        this._surfaces[this._activeSurface] = current;
        int before = this._surfaces.Count;
        int index = this._activeSurface + 1;
        this._surfaces.Insert(index, null);
        this._activeSurface = index;
        this.ApplySurface(added);
        this._surfacesOn = true;
        this.FollowSurfaceCount(before);
        this.PlaySurfaces();
        this.SeekActiveSurfaceStart(pause: true);
        this.UpdateButtons();
        this.ShowStatus(Texts.Format(Strings.MainStatusSurface, index + 1, this._surfaces.Count));
    }

    /// <summary>
    /// The active surface removed, with everything it holds — the undo history keeping its images —; the one before it
    /// becomes the active one. Never the last one.
    /// </summary>
    private void DeleteSurface()
    {
        if (this.IsExporting || this._surfaces.Count <= 1)
        {
            return;
        }

        this._preview.EndLayerEdit();
        this.FlushTextRender();
        var gone = this.CaptureActiveSurface();
        int before = this._surfaces.Count;
        this._surfaces.RemoveAt(this._activeSurface);
        int index = Math.Max(0, this._activeSurface - 1);
        var target = this._surfaces[index]!;
        this._surfaces[index] = null;
        this._activeSurface = index;

        // Its own layers are let go by the layers put in place; its cells and its background image here.
        this.ApplySurface(target);
        var leaving = gone.Cells.Select(c => c.Image).ToList();
        if (gone.GridBackground.Image is { } background)
        {
            leaving.Add(background.Image);
        }

        foreach (var image in leaving.Distinct())
        {
            this.ReleaseLeavingImage(image);
        }

        this._surfacesOn = true;
        this.FollowSurfaceCount(before);
        this.PlaySurfaces();
        this.SeekActiveSurfaceStart(pause: true);
        this.UpdateButtons();
        this.ShowStatus(Texts.Format(Strings.MainStatusSurface, index + 1, this._surfaces.Count));
    }

    /// <summary>The active surface one place earlier (<paramref name="delta"/> −1) or later (+1) in the sequence; it turns the effect on.</summary>
    private void MoveSurface(int delta)
    {
        int to = this._activeSurface + delta;
        if (this.IsExporting || to < 0 || to >= this._surfaces.Count)
        {
            return;
        }

        (this._surfaces[this._activeSurface], this._surfaces[to]) = (this._surfaces[to], this._surfaces[this._activeSurface]);
        this._activeSurface = to;
        this._surfacesOn = true;
        this.PlaySurfaces();
        this.SeekActiveSurfaceStart(pause: true);
        this.UpdateButtons();
    }

    /// <summary>The active surface's duration — Auto, or fixed —; acting on it turns the effect on (RULES.md).</summary>
    private void SetSurfaceDuration(SurfaceDuration duration)
    {
        if (this._syncingEffects || this.IsExporting)
        {
            return;
        }

        this._activeDuration = duration;
        this._surfacesOn = true;
        this.ApplySurfaces();
    }

    /// <summary>The Surfaces tab's checkbox: on or off, the surfaces kept; either way the grid starts over.</summary>
    private void ToggleSurfaces()
    {
        if (this.IsExporting)
        {
            return;
        }

        // The All surfaces checkbox keeps its state, disabled while the effect is off.
        this._surfacesOn = !this._surfacesOn;
        this.PlaySurfaces();
        this._preview.StartOver();
        this.UpdateButtons();
    }

    /// <summary>
    /// Back to one surface, the active one, the effect off and Auto — the Global toolbar's Resets and Clear all
    /// (Q&amp;A 15): the surfaces removed are let go, the undo history keeping their images.
    /// </summary>
    private void ResetSurfaces()
    {
        var gone = this._surfaces.Where(s => s is not null).Select(s => s!).ToList();
        this._surfaces = [null];
        this._activeSurface = 0;
        this._surfacesOn = false;
        this._activeDuration = SurfaceDuration.Initial;
        this._playsSequence = false;
        this._preview.Surfaces = null;
        foreach (var image in gone.SelectMany(s => s.Images).Distinct().ToList())
        {
            this.ReleaseLeavingImage(image);
        }
    }

    /// <summary>The surfaces a step puts back: which one is active, the others, the effect and the duration.</summary>
    private void RestoreDeck(SurfaceDeck deck)
    {
        int before = this._surfaces.Count;
        this._surfaces = [.. deck.Others];
        this._activeSurface = deck.Active;
        this._surfacesOn = deck.On;
        this._activeDuration = deck.ActiveDuration;
        this.FollowSurfaceCount(before);
    }

    /// <summary>The selected layer shown on every surface, or on its own one only; acting on it turns the Layers on.</summary>
    private void SetLayerOnEverySurface(bool onEverySurface)
    {
        int index = this._preview.SelectedLayerIndex;
        if (this.IsExporting || index < 0 || index >= this._preview.Layers.Count)
        {
            return;
        }

        var layer = this._preview.Layers.Items[index];
        this.TurnLayersOn();

        // One layer: a surface waiting that holds it among its own — a duplicated one — lets it go to the shared one.
        if (onEverySurface)
        {
            for (int i = 0; i < this._surfaces.Count; i++)
            {
                if (this._surfaces[i] is { } surface && surface.Layers.IndexOf(layer.Image) is var at and >= 0)
                {
                    this._surfaces[i] = surface.WithLayers(surface.Layers.Without(at));
                }
            }
        }

        this._preview.SetLayers(this._preview.Layers.With(index, layer with { OnEverySurface = onEverySurface }));
        this.ApplySurfaces();
    }

    /// <summary>
    /// The Surfaces tab's options as the surfaces stand: one button per surface — its number and length, the active one
    /// pressed —, the buttons enabled where they act, the active surface's duration; the Layers' checkbox on the selected layer.
    /// </summary>
    /// <summary>Every surface's duration as the Surfaces tab shows it, the effect on or off.</summary>
    private SurfaceSchedule ShownSurfaceSchedule() =>
        this.ActiveSchedule ?? new SurfaceSchedule(this._surfaces.Select((s, i) => i == this._activeSurface
            ? this._activeDuration.Resolve(this.ActiveGridLength)
            : s!.Length));

    private void ShowSurfaceOptions()
    {
        var schedule = this.ShownSurfaceSchedule();
        bool enabled = !this.IsExporting;
        this._surfaceStrip.Show(
            this._surfaces.Count,
            i => i == this._activeSurface,
            i => Texts.Format(Strings.MainSurfaceButton, i + 1, Seconds(schedule.Durations[i])),
            this.SurfaceTip);
        this._surfaceStrip.Enabled = enabled;

        this._surfaceAdd.Enabled = this._surfaceDuplicate.Enabled = enabled;
        this._surfaceDelete.Enabled = enabled && this._surfaces.Count > 1;
        this._surfaceEarlier.Enabled = enabled && this._activeSurface > 0;
        this._surfaceLater.Enabled = enabled && this._activeSurface < this._surfaces.Count - 1;

        bool syncing = this._syncingEffects;
        this._syncingEffects = true;
        this._surfaceAuto.Checked = this._activeDuration.Auto;
        this._surfaceDuration.Value = Math.Clamp(Tenths(this._activeDuration.Fixed), this._surfaceDuration.Minimum, this._surfaceDuration.Maximum);
        this._syncingEffects = syncing;
        this._surfaceDurationLabel.Text = this.SurfaceDurationText(schedule.Durations[this._activeSurface]);

        var layer = this._preview.SelectedLayer;
        this._layerOnEverySurface.Enabled = enabled && layer is not null;
        this._layerOnEverySurface.Checked = layer?.OnEverySurface == true;
    }

    /// <summary>The duration's caption: the fixed value, or with Auto checked the value it gives.</summary>
    private string SurfaceDurationText(TimeSpan? auto = null) => this._activeDuration.Auto
        ? Texts.Format(Strings.MainSurfaceAutoValue, Seconds(auto ?? this._activeDuration.Resolve(TimeSpan.Zero)))
        : Texts.Format(Strings.MainLabelDuration, this._surfaceDuration.Value / 10.0);

    /// <summary>
    /// The timeline's ticks with the surfaces: every boundary between two surfaces, and the active surface's cascade turns
    /// in its span, over the whole <paramref name="length"/>.
    /// </summary>
    private IReadOnlyList<TimeSpan> SurfaceMarks(SurfaceSchedule schedule, TimeSpan length)
    {
        var marks = new List<TimeSpan>(schedule.Boundaries(length));
        var span = schedule.Durations[this._activeSurface];
        foreach (var turn in CascadeMarks(this._preview.Images, this.ActiveCascade, span))
        {
            for (var lap = TimeSpan.Zero; lap < length; lap += schedule.Total)
            {
                var at = lap + schedule.StartOf(this._activeSurface) + turn;
                if (turn > TimeSpan.Zero && at < length)
                {
                    marks.Add(at);
                }
            }
        }

        marks.Sort();
        return marks;
    }

    /// <summary>The length readout's lines with the surfaces: the sequence, then each surface's length.</summary>
    private string SurfacesDetail(SurfaceSchedule schedule, TimeSpan length)
    {
        var lines = new List<string> { Texts.Format(Strings.MainLengthSurfaces, Seconds(length), schedule.Count) };
        for (int i = 0; i < schedule.Count; i++)
        {
            lines.Add(Texts.Format(Strings.MainLengthSurfaceLine, i + 1, Seconds(schedule.Durations[i])));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Writes the surfaces one after the other to <paramref name="path"/> as an MP4 video or a GIF, off the UI thread, as
    /// <see cref="ExportAnimationAsync"/> does a single grid. Returns null when cancelled or failing.
    /// </summary>
    private async Task<GridExport.Result?> ExportSequenceAsync(string path, GridExport.Format format)
    {
        // The stills are copied here, on the UI thread: a copy failing for want of memory fails like the export.
        GridExport.Sequence sequence;
        try
        {
            sequence = this.CaptureSequence();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusExportFailed, ErrorLog.Describe(ex)), error: true);
            return null;
        }

        using (sequence)
        {
            bool gif = format == GridExport.Format.Gif;
            var choice = CurrentExportChoice;
            bool gpu = !gif && choice.UsesGpu(HardwareEncoding.Available);
            this.BeginWriting(path, format);
            var cancellation = this.BeginExport(gif ? Strings.MainStatusExportingGif0 : Strings.MainStatusExportingVideo0, cancellable: true);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var progress = new Progress<double>(done =>
            {
                if (this.IsExporting)
                {
                    this.ShowStatus(gif ? Texts.Format(Strings.MainStatusExportingGif, done) : ExportingVideoText(done, clock.Elapsed));
                }
            });
            try
            {
                return await Task.Run(() => GridExport.RenderSequence(sequence, format, path, progress, cancellation, ExportLogPath(), choice, gpu));
            }
            catch (OperationCanceledException)
            {
                this.ShowStatus(gif ? Strings.MainStatusExportCancelledGif : Strings.MainStatusExportCancelledVideo);
                return null;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or OutOfMemoryException)
            {
                string why = ErrorLog.Describe(ex);
                this.ShowStatus(Texts.Format(Strings.MainStatusExportFailed, why), error: true);
                this.NotifyIfAway(Texts.Format(Strings.MainNotifyExportFailed, FormatName(format)), why, error: true);
                return null;
            }
            finally
            {
                this.EndWriting();
                this.EndExport();
            }
        }
    }

    /// <summary>
    /// The sequence to export, captured on the UI thread: one job per surface — each image taking that surface's look
    /// while it is captured, the live looks put back after —, the multi-surface layers apart, the sounds of each surface
    /// heard during its span only, the soundtrack across all (workfiles/20261106-surface-cascade.md § Export).
    /// </summary>
    private GridExport.Sequence CaptureSequence()
    {
        var schedule = this.ActiveSchedule!;
        var live = this.CaptureActiveSurface();
        var shared = this._preview.Layers.OnEverySurface.Where(l => l.Visible).ToList();
        var jobs = new List<GridExport.Job>();
        var layersShown = new List<bool>();
        try
        {
            for (int i = 0; i < this._surfaces.Count; i++)
            {
                var surface = this._surfaces[i] ?? live;
                Restyle(surface);
                var borders = !surface.BordersOn ? null : this.TwitterCornersApply ? surface.Borders : surface.Borders with { Rounded = false };
                jobs.Add(GridExport.Job.Capture(
                    [.. surface.Cells.Select(c => c.Image)],
                    surface.Layout,
                    this._preview.CanvasRatio,
                    borders,
                    seams: surface.SeamsOn ? surface.Seams : null,
                    cascade: surface.CascadeOn ? surface.Cascade : null,
                    videoMaxSide: AppSettings.VideoMaxSide,
                    layers: surface.LayersOn ? surface.Layers.Shown : null,
                    background: surface.GridBackgroundOn ? surface.GridBackground : null,
                    exact: this._preview.ExactSize));
                layersShown.Add(surface.LayersOn);
            }

            Restyle(live);
            foreach (var layer in shared)
            {
                layer.Image.Look = layer.Look;
            }

            var sharedJob = shared.Count == 0 ? null : GridExport.Job.Capture([], null, this._preview.CanvasRatio, null, layers: new GridLayers(shared), videoMaxSide: AppSettings.VideoMaxSide, exact: this._preview.ExactSize);
            return new GridExport.Sequence(jobs, sharedJob, layersShown, schedule, this._preview.CanvasRatio, AppSettings.VideoMaxSide, this._preview.ExactSize, this.ActiveSoundtrack, this.ActiveFade, this._range);
        }
        catch
        {
            jobs.ForEach(j => j.Dispose());
            Restyle(live);
            throw;
        }

        // Each image takes the look it has in that surface: the jobs read the look an image holds.
        static void Restyle(SurfaceState surface)
        {
            foreach (var cell in surface.Cells)
            {
                cell.Image.Look = cell.Look;
            }

            foreach (var layer in surface.Layers.Items)
            {
                layer.Image.Look = layer.Look;
            }

            if (surface.GridBackground.Image is { } background)
            {
                background.Image.Look = background.Look;
            }
        }
    }
}
