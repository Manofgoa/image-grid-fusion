using System.Diagnostics;
using System.Runtime;
using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The app's memory and the ONNX engines loaded (workfiles/20261120-engines-memory-unload.md, RULES.md § Engine Memory):
/// the memory readout just left of the output readout, <c>🧠 1.2 GB · engines ≈ 499 MB</c>, the ⚙ menu's Memory submenu
/// — the same entries open from a click on the readout — and Unload engines, releasing every ONNX session.
/// </summary>
internal sealed partial class MainForm
{
    /// <summary>How often the readout reads the app's memory again; an engine loaded or released refreshes it at once.</summary>
    private const int MemoryReadoutInterval = 2000;

    private readonly Button _memoryReadout = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlatStyle = FlatStyle.Flat,
        Anchor = AnchorStyles.Left,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(6, 3, 0, 3),
        TabStop = false,
    };

    private readonly System.Windows.Forms.Timer _memoryTimer = new() { Interval = MemoryReadoutInterval };

    // The ⚙ menu's submenu, and the menu a click on the readout opens: the same entries, each its own.
    private readonly ToolStripMenuItem _memoryMenu = new(Strings.MainSettingsMemory);
    private readonly MemoryEntries _memoryEntries = new();
    private readonly ContextMenuStrip _memoryReadoutMenu = new();
    private readonly MemoryEntries _memoryReadoutEntries = new();

    // An unload running: the entries disabled until it ends.
    private bool _unloadingEngines;

    // A refresh asked from another thread, not run yet.
    private int _memoryRefreshPosted;

    // What the readout's minimum width was measured for.
    private (Font Font, int Dpi)? _memoryWidthFor;

    /// <summary>Puts the readout just left of the output readout, fills the menus, starts the timer.</summary>
    private void SetUpMemory()
    {
        this._memoryReadout.FlatAppearance.BorderSize = 0;
        this._outputButtons.Controls.Add(this._memoryReadout);
        this._outputButtons.Controls.SetChildIndex(this._memoryReadout, this._outputButtons.Controls.IndexOf(this._outputReadout));
        this._memoryReadout.Click += (_, _) => this.ShowMemoryReadoutMenu();

        this._memoryMenu.ToolTipText = Strings.MainSettingsMemoryTip;
        UiIcons.Set(this._memoryMenu, UiIcons.Memory);
        this._memoryMenu.DropDownItems.AddRange(this._memoryEntries.All);
        this._memoryMenu.DropDownOpening += (_, _) => this.FillMemoryEntries(this._memoryEntries);
        this._memoryReadoutMenu.Items.AddRange(this._memoryReadoutEntries.All);
        this._memoryReadoutMenu.Opening += (_, _) => this.FillMemoryEntries(this._memoryReadoutEntries);
        UiIcons.Attach(this._memoryReadoutMenu);
        foreach (var entries in new[] { this._memoryEntries, this._memoryReadoutEntries })
        {
            entries.Unload.Click += async (_, _) => await this.UnloadEnginesAsync();
        }

        this._memoryTimer.Tick += (_, _) => this.RefreshMemoryReadout();
        this._memoryTimer.Start();
        LoadedEngines.Changed += this.OnLoadedEnginesChanged;
        this.RefreshMemoryReadout();
    }

    /// <summary>The readout's timer stopped and the registry let go: the form is closing.</summary>
    private void DisposeMemory()
    {
        LoadedEngines.Changed -= this.OnLoadedEnginesChanged;
        this._memoryTimer.Dispose();
        this._memoryReadoutMenu.Dispose();
    }

    // Raised on the thread that loaded or released an engine: one refresh posted to the UI thread at a time.
    private void OnLoadedEnginesChanged(object? sender, EventArgs e)
    {
        if (this.IsDisposed || !this.IsHandleCreated || Interlocked.Exchange(ref this._memoryRefreshPosted, 1) == 1)
        {
            return;
        }

        try
        {
            this.BeginInvoke(() =>
            {
                Interlocked.Exchange(ref this._memoryRefreshPosted, 0);
                if (!this.IsDisposed)
                {
                    this.RefreshMemoryReadout();
                }
            });
        }
        catch (InvalidOperationException)
        {
            // The window closing meanwhile: nothing left to show.
            Interlocked.Exchange(ref this._memoryRefreshPosted, 0);
        }
    }

    /// <summary>The app's private bytes, as the export's memory probe reads them.</summary>
    private static long PrivateBytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64;
    }

    /// <summary>The readout as the app stands: its memory, the engines' estimate or none, the detail in its tooltip.</summary>
    private void RefreshMemoryReadout()
    {
        var engines = LoadedEngines.Snapshot();
        string app = FileSizes.Text(PrivateBytes());
        string text = engines.Count == 0
            ? Texts.Format(Strings.MainMemoryReadoutNoEngine, app)
            : Texts.Format(Strings.MainMemoryReadout, app, FileSizes.Text(engines.Sum(engine => engine.Bytes)));
        this.FitMemoryReadoutWidth();
        if (this._memoryReadout.Text != text)
        {
            this._memoryReadout.Text = text;
        }

        var tip = new List<string> { Texts.Format(Strings.MainMemoryTipApp, app) };
        if (engines.Count == 0)
        {
            tip.Add(Strings.MainMemoryNoEngine);
        }
        else
        {
            tip.Add(Strings.MainMemoryEngines);
            tip.AddRange(engines.Select(engine => "    " + Texts.Format(Strings.MainMemoryEngine, EngineName(engine.Kind), FileSizes.Text(engine.Bytes))));
            tip.Add(Strings.MainMemoryTipNote);
        }

        tip.Add(Strings.MainMemoryTipClick);
        this._toolTip.SetToolTip(this._memoryReadout, string.Join(Environment.NewLine, tip));
    }

    // As wide as its widest figure, measured again when the font or the DPI changes: the buttons beside it stay put.
    private void FitMemoryReadoutWidth()
    {
        var measuredFor = (this._memoryReadout.Font, this.DeviceDpi);
        if (this._memoryWidthFor == measuredFor)
        {
            return;
        }

        this._memoryWidthFor = measuredFor;
        string widest = FileSizes.Text(999L << 20);
        string kept = this._memoryReadout.Text;
        this._memoryReadout.MinimumSize = Size.Empty;
        this._memoryReadout.Text = Texts.Format(Strings.MainMemoryReadout, widest, widest);
        this._memoryReadout.MinimumSize = new Size(this._memoryReadout.GetPreferredSize(Size.Empty).Width, 0);
        this._memoryReadout.Text = kept;
    }

    // Filled and laid out before it is placed: shown above the readout, the menu is placed from its height, and a first
    // opening would otherwise measure every entry — the hidden engine lines included — and float far above it.
    /// <summary>
    /// Hidden in the tray or minimised, the window gives back what it only draws, rebuilt as it is drawn again: the file
    /// explorer's thumbnails, the preview's composed canvas and its reduced copies of the enlargements; then the large
    /// object heap compacted once, where those bitmaps lived. The grid's contents, their enlargements and cut-outs stay:
    /// they cost a computation (workfiles/20261120-exe-size-and-memory.md § Memory While Hidden).
    /// </summary>
    private void ReleaseWhileHidden()
    {
        if (this.IsDisposed)
        {
            return;
        }

        this._explorer.ReleaseThumbnails();
        this._preview.ReleaseDrawn();
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect();
    }

    private void ShowMemoryReadoutMenu()
    {
        this.FillMemoryEntries(this._memoryReadoutEntries);
        this._memoryReadoutMenu.PerformLayout();
        this._memoryReadoutMenu.Show(this._memoryReadout, Point.Empty, ToolStripDropDownDirection.AboveRight);
    }

    /// <summary>The entries as the app stands, as the menu opens: its memory, the engines loaded or none, Unload engines.</summary>
    private void FillMemoryEntries(MemoryEntries entries)
    {
        var engines = LoadedEngines.Snapshot();
        entries.App.Text = Texts.Format(Strings.MainMemoryApp, FileSizes.Text(PrivateBytes()));
        entries.Engines.Available = engines.Count > 0;
        entries.None.Available = engines.Count == 0;
        foreach (var (kind, line) in entries.Lines)
        {
            var loaded = engines.FirstOrDefault(engine => engine.Kind == kind);
            line.Available = loaded is not null;
            if (loaded is not null)
            {
                line.Text = Texts.Format(Strings.MainMemoryEngine, EngineName(kind), FileSizes.Text(loaded.Bytes));
                line.Padding = new Padding(this.LogicalToDeviceUnits(12), 0, 0, 0);
            }
        }

        entries.Unload.Enabled = engines.Count > 0 && !this.IsExporting && !this._unloadingEngines;
    }

    private static string EngineName(EngineKind kind) => kind switch
    {
        EngineKind.Cutout => Strings.EngineCutout,
        EngineKind.Upscale => Strings.EngineUpscale,
        EngineKind.VisionSearch => Strings.EngineVisionSearch,
        EngineKind.Vision => Strings.EngineVision,
        EngineKind.Faces => Strings.EngineFaces,
        EngineKind.Captions => Strings.EngineCaptions,
        _ => Strings.EngineRapidOcr,
    };

    /// <summary>
    /// Unload engines (workfiles/20261120-engines-memory-unload.md § Unload Engines): every ONNX session released — the
    /// passes stopped and the text model released, the cutout's and the upscale's models once their computation running
    /// ends —, the large object heap compacted once, then the passes started again, a secondary source's run on its
    /// scope. Locked while exporting.
    /// </summary>
    private async Task UnloadEnginesAsync()
    {
        if (this._unloadingEngines || this.IsExporting)
        {
            return;
        }

        this._unloadingEngines = true;
        try
        {
            long before = LoadedEngines.TotalBytes;
            this._explorer.UnloadEngines();
            await this._cutouts.ReleaseNowAsync();
            await this._upscales.ReleaseNowAsync();
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            if (this.IsDisposed)
            {
                return;
            }

            this.ShowStatus(Texts.Format(Strings.MainMemoryUnloaded, FileSizes.Text(before)));
            this.RefreshMemoryReadout();
            await this._explorer.ReloadEnginesAsync();
        }
        finally
        {
            this._unloadingEngines = false;
        }
    }

    /// <summary>
    /// The entries of one memory menu, kept and refreshed as it opens — never created then: the icons of a menu are drawn
    /// as it opens (<see cref="UiIcons.Attach"/>), its entries already there.
    /// </summary>
    private sealed class MemoryEntries
    {
        public MemoryEntries()
        {
            this.Lines = Enum.GetValues<EngineKind>().ToDictionary(kind => kind, _ => new ToolStripMenuItem { Enabled = false });
            this.Unload.ToolTipText = Strings.MainMemoryUnloadTip;
            UiIcons.Set(this.Unload, UiIcons.UnloadEngines);
        }

        // Captions and values: greyed, no icon (RULES.md § Icons).
        public ToolStripMenuItem App { get; } = new() { Enabled = false };

        public ToolStripMenuItem Engines { get; } = new(Strings.MainMemoryEngines) { Enabled = false };

        public ToolStripMenuItem None { get; } = new(Strings.MainMemoryNoEngine) { Enabled = false };

        public Dictionary<EngineKind, ToolStripMenuItem> Lines { get; }

        public ToolStripMenuItem Unload { get; } = new(Strings.MainMemoryUnload);

        public ToolStripItem[] All => [this.App, this.Engines, this.None, .. this.Lines.Values, new ToolStripSeparator(), this.Unload];
    }
}
