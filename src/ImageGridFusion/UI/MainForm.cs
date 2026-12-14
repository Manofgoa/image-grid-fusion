using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Components;
using ImageGridFusion.Composition;
using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

internal sealed partial class MainForm : Form
{
    /// <summary>
    /// Gives the window a second title, its value the next argument: which implementation an instance tests, when
    /// several run side by side. Process-only, never remembered.
    /// </summary>
    public const string TitleArgument = "--title";

    public const string AppTitle = "Image Grid Fusion";

    /// <summary>The second title given with <see cref="TitleArgument"/>, null without one.</summary>
    public string? SecondTitle { get; }

    // Screen pixels an arrow key moves the selected image by, the preview focused; with Ctrl.
    private const int ArrowStep = 1;
    private const int ArrowControlStep = 10;

    private readonly string[] _startupFiles;
    private readonly GridPreview _preview = new() { Dock = DockStyle.Fill, AllowDrop = true };
    private readonly LayoutStrip _layouts = new() { Dock = DockStyle.Left, Width = 80, AllowDrop = true };

    // The file explorer, right of the preview; its base folder is a setting of the ⚙ menu.
    private readonly FileExplorerPanel _explorer = new() { Dock = DockStyle.Right };

    // Between the preview and the explorer: drags the explorer's width, the preview giving way; hidden while the
    // explorer is collapsed. The system's resize arrow, not WinForms' own VSplit bitmap.
    private readonly Splitter _explorerSplitter = new() { Dock = DockStyle.Right, Width = 6, Cursor = Cursors.SizeWE };
    private readonly ToolStripMenuItem _explorerFolder = new(Strings.MainSettingsExplorerFolder);
    private readonly ToolStripMenuItem _secondarySources = new(Strings.MainSettingsSecondarySources);

    // The start-up cleanup of the orphan source indexes, its count said once the window shows.
    private Task<int>? _orphanIndexes;
    // How many pages of tiles the explorer loads at a time: a submenu of exclusive choices, remembered between sessions.
    private readonly ToolStripMenuItem _explorerPages = new(Strings.MainSettingsExplorerPages);
    private readonly ToolStripMenuItem _thumbnailSteps = new(Strings.MainSettingsThumbnailSteps);
    private readonly ToolStripMenuItem _thumbnailWorkers = new(Strings.MainSettingsThumbnailWorkers);
    private readonly ToolStripMenuItem _thumbnailsPass = new(Strings.MainSettingsThumbnailsPass);
    private readonly ToolStripMenuItem _forgetThumbnails = new(Strings.MainSettingsForgetThumbnails);
    private readonly ToolStripMenuItem _explorerGroups = new(Strings.MainSettingsExplorerGroups);
    // The ⚙ menu grouped by meaning (workfiles/20261120-settings-menu-semantic-grouping.md, RULES.md § Settings Menu):
    // a submenu per subject, its name saying it — no greyed caption.
    private readonly ToolStripMenuItem _gridSettings = new(Strings.MainSettingsGrid);
    private readonly ToolStripMenuItem _explorerSettings = new(Strings.MainSettingsExplorer);
    private readonly ToolStripMenuItem _analysisSettings = new(Strings.MainSettingsAnalysis);
    private readonly ToolStripMenuItem _onlineSettings = new(Strings.MainSettingsOnline);
    // The text read in the files: Analysis' first submenu.
    private readonly ToolStripMenuItem _textSettings = new(Strings.MainSettingsTextOcr);
    private readonly ToolStripMenuItem _explorerContentSearch = new(Strings.MainSettingsContentSearch);
    private readonly ToolStripMenuItem _rebuildContent = new(Strings.MainSettingsRebuildContent);
    // The faces' submenu of Analysis (workfiles/20261027-face-detection.md § Privacy).
    private readonly ToolStripMenuItem _facesSettings = new(Strings.MainSettingsPeople);
    private readonly ToolStripMenuItem _faceAnalysis = new(Strings.MainSettingsFaceAnalysis);
    // How strictly the faces are grouped (workfiles/20261028-face-grouping-accuracy.md): a submenu of exclusive levels.
    private readonly ToolStripMenuItem _faceGrouping = new(Strings.MainSettingsFaceGrouping);
    private readonly ToolStripMenuItem _forgetFaces = new(Strings.MainSettingsForgetFaces);
    // The image content analysis' submenu of Analysis (workfiles/20261027-image-content-analysis.md § Engine Offer).
    private readonly ToolStripMenuItem _visualSettings = new(Strings.MainSettingsImageContent);
    private readonly ToolStripMenuItem _visualAnalysis = new(Strings.MainSettingsVisualAnalysis);
    // How far an image found by its similarity must stand out (workfiles/20261029-similar-images-accuracy.md): a submenu of exclusive levels.
    private readonly ToolStripMenuItem _similarImages = new(Strings.MainSettingsSimilarImages);
    private readonly ToolStripMenuItem _captions = new(Strings.MainSettingsCaptions);
    // The searches translated from French (workfiles/20261117-french-explorer-search.md).
    private readonly ToolStripMenuItem _frenchSearch = new(Strings.MainSettingsFrenchSearch);
    private readonly ToolStripMenuItem _forgetVisual = new(Strings.MainSettingsForgetVisual);
    // A cell's context menu, shown while the visual analysis can run: the images like its own.
    private readonly ContextMenuStrip _cellMenu = new();
    private readonly ToolStripMenuItem _findSimilarCell = new(Strings.MainMenuFindSimilar);
    private readonly ToolStripMenuItem _copyCell = new(Strings.MainMenuCopyCell) { ShortcutKeyDisplayString = "Ctrl+C" };
    private readonly ToolStripMenuItem _saveUpscaledCell = new(Strings.MainMenuSaveUpscaled);

    // A downloaded content's file copied where the user chooses (workfiles/20261107-save-downloaded-content.md § Cells).
    private readonly ToolStripMenuItem _saveDownloadedCell = new(FileExplorerPanel.SaveText);
    private readonly ToolStripMenuItem _saveToDefaultCell = new(Strings.ExplorerMenuSaveToDefault);

    /// <summary>The cell the context menu was opened on, by its slot.</summary>
    private int _cellMenuCell = -1;
    // How the light bulb's arrow to the word found is drawn: a submenu of the group, the thickness a
    // submenu of exclusive choices, remembered between sessions. See workfiles/20261007-ocr-result-style.md.
    private readonly ToolStripMenuItem _ocrResultStyle = new(Strings.MainSettingsOcrResultStyle);
    private readonly ToolStripMenuItem _ocrArrowCurved = new(Strings.MainSettingsOcrArrowCurved);
    private readonly ToolStripMenuItem _ocrArrowThickness = new(Strings.MainSettingsOcrArrowThickness);
    private readonly ToolStripMenuItem _ocrArrowColor = new(Strings.MainSettingsOcrArrowColor);
    // The Component updates window, where every component is installed and updated
    // (workfiles/20261102-component-update-verification.md); one at a time.
    private readonly ToolStripMenuItem _componentUpdates = new(Strings.MainSettingsComponentUpdates);
    private ComponentsWindow? _componentsWindow;
    // The shortcuts window, also opened by F1 (workfiles/20261029-shortcuts-list.md); one at a time.
    private readonly ToolStripMenuItem _keyboardShortcuts = new(Strings.MainSettingsKeyboardShortcuts) { ShortcutKeyDisplayString = "F1" };
    private ShortcutsWindow? _shortcutsWindow;
    // The ⚙ menu's last item, an action rather than a setting: Explorer on the running exe's folder.
    private readonly ToolStripMenuItem _openAppFolder = new(Strings.MainSettingsOpenAppFolder);
    private readonly Button _clearButton = new() { Text = Strings.MainClearAll, AutoSize = true };
    private readonly Button _settingsButton = new() { AccessibleName = Strings.MainSettings, Size = new Size(32, 23), AutoSize = true };
    // The length readout: what the exported video would last, always shown, its detail in its tooltip (see RefreshLength).
    private readonly Label _lengthReadout = new() { AutoSize = true, Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 3, 3, 3) };

    // The transport, between the preview and the Global toolbar: Play / Pause, the timeline over the grid's
    // loop, the grid's time over the length readout (workfiles/20261009-playback-controls.md).
    private readonly TableLayoutPanel _transportRow = new()
    {
        Dock = DockStyle.Bottom,
        AutoSize = true,
        ColumnCount = 4,
        RowCount = 2,
        Padding = new Padding(8, 4, 8, 0),
    };
    // The size and state the Play / Pause icon was drawn at.
    private int _playIconSize;
    private bool _playShowsPlay;
    private readonly Button _playButton = new() { AutoSize = true, Anchor = AnchorStyles.Left, TabStop = false, Margin = new Padding(0, 3, 3, 3) };
    private readonly PlaybackTimeline _timeline = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(3, 3, 6, 3) };
    private readonly Label _positionReadout = new() { AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight, Margin = new Padding(3, 3, 3, 3) };

    // Moves the timeline's thumb and the grid's time along while the grid plays.
    private readonly System.Windows.Forms.Timer _transportTimer = new() { Interval = 50 };

    // The video range's controls, under the timeline: its start and its end on the grid's timeline, at the export's
    // frame rate, the Keep range checkbox and Fit to soundtrack (workfiles/20261106-video-range.md).
    private readonly FlowLayoutPanel _rangeControls = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = false,
        Margin = new Padding(0, 0, 3, 3),
        Anchor = AnchorStyles.Left,
    };
    private readonly FrameField _rangeStartField = new();
    private readonly Label _rangeDash = new() { Text = "–", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(2, 3, 2, 3) };
    private readonly FrameField _rangeEndField = new();
    // The grid's loop and the range's gap with it, `Loop 14.3 s · +5.7 s` (Iteration 12).
    private readonly Label _rangeLoopReadout = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 3, 3, 3) };
    private readonly Button _rangeAuto = new() { Text = Strings.MainRangeAuto, AutoSize = true, Anchor = AnchorStyles.Left, TabStop = false, Margin = new Padding(6, 3, 3, 3) };
    private readonly CheckBox _keepRange = new() { Text = Strings.MainKeepRange, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 3, 3, 3) };
    private readonly Button _fitToSoundtrack = new() { Text = Strings.MainFitToSoundtrack, AutoSize = true, Anchor = AnchorStyles.Left, TabStop = false, Margin = new Padding(6, 3, 3, 3) };

    // The range set, null for the whole loop; whether it is kept when the loop changes; the loop it was last read
    // against, a change of which resets it unless kept. Part of the composed state, not persisted.
    private VideoRange? _range;
    private bool _keepRangeOn;
    private TimeSpan _rangeLoop;

    // Set while a step of the undo history is put back: the range restored is not reset by the loop it comes back with.
    private bool _restoringState;

    // Set while the range's controls are written from the state: their events then change nothing.
    private bool _showingRange;
    private readonly ContextMenuStrip _settingsMenu = new();
    private readonly ToolStripMenuItem _startWithWindows = new(Strings.MainSettingsStartWithWindows);
    private readonly ToolTip _toolTip = new();
    private readonly SplitButton _copyButton = SplitMain(Strings.MainCopy);
    private readonly ContextMenuStrip _copyMenu = new();
    private readonly ToolStripMenuItem _copyGif = new(Strings.MainFormatGif);
    private readonly ToolStripMenuItem _copyMp4 = new(Strings.MainFormatMp4Video);
    private readonly ToolStripMenuItem _copyForSharing = new(Strings.MainFormatJpegSharing);
    private readonly ToolStripMenuItem _copyPngMaxSize = new(Strings.MainFormatPngMaxSize);
    private readonly SplitButton _saveButton = SplitMain(Strings.MainSaveEllipsis);
    private readonly ContextMenuStrip _saveMenu = new();
    private readonly ToolStripMenuItem _saveGif = new(Strings.MainFormatGif);
    private readonly ToolStripMenuItem _saveMp4 = new(Strings.MainFormatMp4Video);
    private readonly ToolStripMenuItem _savePngMaxSize = new(Strings.MainFormatPngMaxSize);

    // The last video Copy generated, offered back without generating it again (see LastVideo).
    private readonly Button _copyLastButton = new() { Text = Strings.MainCopyLastVideo, AutoSize = true, Enabled = false };
    private readonly ToolStripMenuItem _copyLast = new(Strings.MainCopyLastVideo) { Enabled = false };
    private readonly ToolStripMenuItem _saveLast = new(Strings.MainSaveLastVideo) { Enabled = false };
    private readonly Button _cancelButton = new() { Text = Strings.MainCancel, AutoSize = true, Visible = false };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left };

    /// <summary>
    /// After a Save or a Copy that wrote a file, the link at the end of the status line opening Explorer on it, the
    /// file selected (workfiles/20261105-open-directory-link.md); hidden by any other message.
    /// </summary>
    private readonly LinkLabel _openFolderLink = new()
    {
        Text = Strings.MainStatusOpenFolder,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Visible = false,
        ImageAlign = ContentAlignment.MiddleLeft,
        TextAlign = ContentAlignment.MiddleLeft,
    };

    /// <summary>The file <see cref="_openFolderLink"/> opens, while it shows.</summary>
    private string? _savedFile;
    private readonly TableLayoutPanel _bottom;
    private readonly FlowLayoutPanel _outputButtons;
    private readonly FlowLayoutPanel _statusLine;

    /// <summary>Set while an export runs: the grid is locked until it ends.</summary>
    private CancellationTokenSource? _export;
    private bool _closeAfterExport;
    private bool _closingForGood;

    // Whether a size was remembered from the last use, and whether the window was opened this session — its size is remembered only then.
    private readonly bool _sizeRemembered;
    private bool _opened;

    // The monitor the window opens on — the one it was last used on, else the primary one: a window
    // larger than it stands mostly on another until it is shrunk, so it is not read from the window.
    private readonly Screen _startScreen;

    // Off for an instance started with --new-instance: it reads the remembered size, never writes it.
    private readonly bool _savesWindowSize;

    // Files a later launch of the exe handed over before the window was first shown: loaded with the startup files.
    private readonly List<string> _launchFiles = [];
    private bool _shown;

    /// <summary>The last MP4 or GIF Copy generated in this session; null until one was. Nothing that happens to the grid touches it.</summary>
    private LastVideo? _lastVideo;

    // The options of the selected tab, then the tabs of the effects hanging below them: see RULES.md.
    private readonly TableLayoutPanel _optionsRow = new()
    {
        Dock = DockStyle.Top,
        ColumnCount = 2,
        RowCount = 1,
        BackColor = SystemColors.Window,
        Padding = new Padding(8, 4, 8, 4),
    };
    private readonly Panel _optionsHost = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Button _effectResetButton = new()
    {
        Text = Strings.MainReset,
        AutoSize = true,
        Anchor = AnchorStyles.Right,
        TextImageRelation = TextImageRelation.ImageBeforeText,
        BackColor = SystemColors.Control,
        UseVisualStyleBackColor = true,
    };
    private readonly TableLayoutPanel _tabsRow = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        ColumnCount = 5,
        RowCount = 1,
        Padding = new Padding(8, 0, 8, 8),
    };
    // The row's title, in bold and pointing at the tabs, so it does not read as one of them.
    private readonly Label _effectsLabel = new() { Text = Strings.MainEffectsLabel, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly EffectTabs<ImageEffect> _effectTabs = new(EffectTitle, access: effect => (TabAccessKeys.KeyOf(effect), TabAccessKeys.Shortcut(TabAccessKeys.KeyOf(effect), global: false)))
    {
        Anchor = AnchorStyles.Left | AnchorStyles.Top,
        Margin = Padding.Empty,
    };

    // Hangs from the options row like the tabs, and as tall as them.
    private readonly Button _resetButton = new()
    {
        Text = Strings.MainReset,
        AutoSize = true,
        Anchor = AnchorStyles.Right | AnchorStyles.Top,
        Margin = new Padding(3, 0, 0, 0),
        TextImageRelation = TextImageRelation.ImageBeforeText,
    };

    // Left of the Reset, as tall as it: the selected cell's effects saved as an effect preset.
    private readonly Button _presetButton = new()
    {
        Text = Strings.MainPresetEllipsis,
        AutoSize = true,
        Anchor = AnchorStyles.Right | AnchorStyles.Top,
        Margin = new Padding(3, 0, 0, 0),
    };

    // One row of options per effect, in the options row; only the selected tab's shows.
    // The tabs laid out as feature lines have theirs (RULES.md § Options Toolbar › Feature Lines).
    private readonly Dictionary<ImageEffect, Panel> _options = Enum.GetValues<ImageEffect>()
        .ToDictionary(e => e, e => e switch
        {
            ImageEffect.Background or ImageEffect.Frames => new FeatureLinesPanel(OptionLayout.Lines),
            _ => (Panel)new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Visible = false },
        });

    // A log scale, in hundredths of a doubling: 50 % → 100 % and each doubling take the same length.
    private readonly StepSlider _zoom = OptionSlider((int)Math.Round(Math.Log2(ImageLook.MinZoom) * 100), (int)Math.Round(Math.Log2(ImageLook.MaxZoom) * 100), 10);
    private readonly SliderCaption _zoomLabel = new();

    // The zoom's fit modes, exclusive: at most one pressed, from the look of the selected image.
    private readonly ZoomFitStrip _zoomFit = new() { Anchor = AnchorStyles.Left };
    private readonly ComboBox _motionKind = new() { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, Width = 90, Anchor = AnchorStyles.Left };

    // Minus the duration of one back-and-forth, in seconds: the right end is the fastest.
    private readonly StepSlider _motionCycle = OptionSlider(-(int)MotionEffect.MaxCycle.TotalSeconds, -(int)MotionEffect.MinCycle.TotalSeconds, 5, controlStep: 1);
    private readonly SliderCaption _motionCycleLabel = new();
    private readonly QuarterTurnStrip _quarterTurns = new() { Anchor = AnchorStyles.Left };
    private readonly StepSlider _angle = AngleSlider();
    private readonly SliderCaption _angleLabel = new();
    // Free first, then the listed ratios, each drawing its kept part; then 100 %, an action, never pressed.
    private readonly CropStrip _crop = new() { Anchor = AnchorStyles.Left };
    private readonly FlipStrip _flip = new() { Anchor = AnchorStyles.Left };
    private readonly StepSlider _frames = OptionSlider(0, 1, 10);
    private readonly SliderCaption _framesLabel = new() { Caption = "" };
    private readonly CheckBox _freeze = new() { Text = Strings.MainFreeze, AutoSize = true, Anchor = AnchorStyles.Left };

    // The Frames effect's speed, in steps of FramesEffect.SpeedStep: ×0.25 to ×4 (workfiles/20260926-frames-speed.md).
    private readonly StepSlider _speed = OptionSlider(
        (int)Math.Round(FramesEffect.MinSpeed / FramesEffect.SpeedStep), (int)Math.Round(FramesEffect.MaxSpeed / FramesEffect.SpeedStep), 4, controlStep: 1);

    private readonly SliderCaption _speedLabel = new() { Caption = "" };

    // The Frames effect's trim and its starting point's fields (workfiles/20261008-video-trim.md).
    private readonly Label _framesCaption = new() { Text = Strings.MainFramesStartsAt, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly FrameField _framesField = new();
    private readonly Label _trimFromLabel = new() { Text = Strings.MainLineTrimFrom, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly StepSlider _trimFrom = OptionSlider(0, 1, 10);
    private readonly FrameField _trimFromField = new();
    private readonly Label _trimToLabel = new() { Text = Strings.MainLineTrimTo, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly StepSlider _trimTo = OptionSlider(0, 1, 10);
    private readonly FrameField _trimToField = new();
    private readonly TrackBar _saturation = ColorsSlider(100, 10);
    private readonly SliderCaption _saturationLabel = new();
    private readonly TrackBar _hue = ColorsSlider(ColorsEffect.MaxHue, 15);
    private readonly SliderCaption _hueLabel = new();
    private readonly TrackBar _brightness = ColorsSlider(100, 10);
    private readonly SliderCaption _brightnessLabel = new();
    private readonly TrackBar _contrast = ColorsSlider(100, 10);
    private readonly SliderCaption _contrastLabel = new();

    private readonly BlurKindStrip _blurKind = new() { Anchor = AnchorStyles.Left };
    private readonly UpscaleStrip _upscaleStrip = new() { Anchor = AnchorStyles.Left };
    private readonly UpscaleModelStrip _upscaleModel = new() { Anchor = AnchorStyles.Left };
    private readonly Button _upscaleButton = new()
    {
        Text = Strings.MainUpscale,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(12, 0, 0, 0),
        Padding = new Padding(6, 4, 10, 4),
        ImageAlign = ContentAlignment.MiddleLeft,
        TextImageRelation = TextImageRelation.ImageBeforeText,
    };

    // Why an upscale is not possible for the selected image, said after the Upscale button; empty when all are.
    private readonly Label _upscaleReason = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 0, 0, 0), MaximumSize = new Size(320, 0) };

    // The Upscale options' setting chosen, for the image and the setting applied it was chosen from (UpscaleChosen).
    private (SourceImage Image, UpscaleEffect Applied, UpscaleEffect Chosen)? _upscaleChoice;
    private readonly PictureBox _blurIntensityIcon = new() { SizeMode = PictureBoxSizeMode.CenterImage, Anchor = AnchorStyles.Left };
    private readonly TrackBar _blurIntensity = OptionSlider(0, 100, 10);
    private readonly SliderCaption _blurIntensityLabel = new();
    private readonly CutoutModeStrip _cutoutMode = new() { Anchor = AnchorStyles.Left };
    private readonly TrackBar _cutoutGrow = CutoutSlider(-100, 100);
    private readonly SliderCaption _cutoutGrowLabel = new();
    private readonly TrackBar _cutoutSoften = CutoutSlider(0, 100);
    private readonly SliderCaption _cutoutSoftenLabel = new();
    private readonly CheckBox _cutoutInvert = new() { Text = Strings.MainInvert, AutoSize = true, Anchor = AnchorStyles.Left };

    // The enclosed content kept: the plain background's tolerance, the gaps closed, the holes filled (workfiles/20261029-cutout-enclosed-content.md).
    private readonly TrackBar _cutoutTolerance = CutoutSlider(0, 100);
    private readonly SliderCaption _cutoutToleranceLabel = new();
    private readonly TrackBar _cutoutGaps = CutoutSlider(0, 100);
    private readonly SliderCaption _cutoutGapsLabel = new();
    private readonly CheckBox _cutoutFillHoles = new() { Text = Strings.MainFillHoles, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly CutoutReachStrip _cutoutReach = new() { Anchor = AnchorStyles.Left };
    private readonly CutoutBackgroundStrip _cutoutBackground = new() { Anchor = AnchorStyles.Left };

    // Each treatment's own slider, its treatment's name in its label (workfiles/20261029-cutout.md § The Background Kept).
    private readonly Dictionary<CutoutBackground, (TrackBar Slider, SliderCaption Label)> _cutoutAmounts = new()
    {
        [CutoutBackground.Opacity] = (CutoutSlider(0, 100), new SliderCaption()),
        [CutoutBackground.Color] = (CutoutSlider(0, 100), new SliderCaption()),
        [CutoutBackground.Blur] = (CutoutSlider(0, 100), new SliderCaption()),
        [CutoutBackground.Pixelate] = (CutoutSlider(0, 100), new SliderCaption()),
    };
    private readonly ColorSplitButton _cutoutColor = new();
    private readonly PictureBox _cutoutColorOpacityIcon = OpacityIcon();
    private Color? _cutoutSwatchColor;

    // The Cutout's cut-outs, computed off the UI thread, and its engine's download while it runs (workfiles/20261029-cutout.md).
    private readonly CutoutService _cutouts = new();
    private readonly UpscaleService _upscales = new();

    // The emoji fonts' download or update while it runs (workfiles/20261102-emoji-fonts.md § Shipped Fonts).
    private readonly TrackBar _volume = OptionSlider(0, (int)(VolumeEffect.MaxLevel * 100), 10);
    private readonly SliderCaption _volumeLabel = new();
    private readonly CheckBox _mute = new() { Text = Strings.MainMute, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _backgroundFirstCaption = new() { Text = Strings.MainLineColor, AutoSize = true, Anchor = AnchorStyles.Left, UseMnemonic = false };
    private readonly PictureBox _backgroundOpacityIcon = OpacityIcon();
    private readonly TrackBar _backgroundOpacity = OptionSlider(0, 100, 10);
    private readonly SliderCaption _backgroundOpacityLabel = new();

    // The eyedropper, its sample in its menu, then a native button, the swatch of the background color in use before its
    // text (shared RULES.md § Colour Items).
    private readonly ColorSplitButton _backgroundColor = new();

    // The color the Color… button's swatch shows: drawn again only when it changes, or the DPI does.
    private Color? _backgroundSwatchColor;
    private readonly BackgroundFillStrip _backgroundFill = new() { Anchor = AnchorStyles.Left };
    private readonly TrackBar _backgroundEdgeOpacity = OptionSlider(0, 100, 10);
    private readonly SliderCaption _backgroundEdgeOpacityLabel = new() { Caption = Strings.MainLineOpacity };
    private readonly TrackBar _backgroundBlend = OptionSlider(0, 100, 10);
    private readonly SliderCaption _backgroundBlendLabel = new();
    private readonly CheckBox _backgroundSoften = new() { Text = Strings.MainSoften, AutoSize = true, Anchor = AnchorStyles.Left };

    // One dialog for the whole session, its custom colors remembered between sessions.
    private readonly SharedColorDialog _colorDialog;

    // The selected tab belongs to the toolbar: it stays selected on every cell, and with none.
    private ImageEffect? _selectedEffect;
    private bool _syncingEffects;

    // The Global toolbar — the format, then the global effects — the mirror of the cell effects: its tabs
    // standing on their options row, just above the bottom bar (see RULES.md). A file dropped onto them goes to the
    // effect under the cursor — the Soundtrack, the Layers or the Grid background — and is refused elsewhere (MainForm.GlobalDrops.cs).
    private readonly TableLayoutPanel _globalTabsRow = new()
    {
        Dock = DockStyle.Bottom,
        AutoSize = true,
        ColumnCount = 4,
        RowCount = 1,
        Padding = new Padding(8, 8, 8, 0),
        AllowDrop = true,
    };
    private readonly Label _globalLabel = new() { Text = Strings.MainGlobalLabel, AutoSize = true, Anchor = AnchorStyles.Left };

    // The Format is a setting, always in force: its tab has no checkbox.
    private readonly EffectTabs<GlobalEffect> _globalTabs = new(
        GlobalEffectTitle,
        standing: true,
        hasCheck: effect => effect != GlobalEffect.Format,
        access: effect => (TabAccessKeys.KeyOf(effect), TabAccessKeys.Shortcut(TabAccessKeys.KeyOf(effect), global: true)))
    {
        Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
        Margin = Padding.Empty,
    };

    // Stands on the options row like the tabs, and as tall as them.
    private readonly Button _globalResetButton = new()
    {
        Text = Strings.MainReset,
        AutoSize = true,
        Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
        Margin = new Padding(3, 0, 0, 0),
        TextImageRelation = TextImageRelation.ImageBeforeText,
    };
    private readonly TableLayoutPanel _globalOptionsRow = new()
    {
        Dock = DockStyle.Bottom,
        ColumnCount = 2,
        RowCount = 1,
        BackColor = SystemColors.Window,
        Padding = new Padding(8, 4, 8, 4),
        AllowDrop = true,
    };
    private readonly Panel _globalOptionsHost = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Button _globalEffectResetButton = new()
    {
        Text = Strings.MainReset,
        AutoSize = true,
        Anchor = AnchorStyles.Right,
        TextImageRelation = TextImageRelation.ImageBeforeText,
        BackColor = SystemColors.Control,
        UseVisualStyleBackColor = true,
    };

    // One row of options per global effect, in the global options row; only the selected tab's shows.
    private readonly Dictionary<GlobalEffect, Panel> _globalOptions = Enum.GetValues<GlobalEffect>()
        .ToDictionary(e => e, e => e switch
        {
            GlobalEffect.Layers => new FeatureLinesPanel(OptionLayout.Grid),
            _ => (Panel)new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Visible = false },
        });

    // The selected global tab belongs to its own toolbar, not to the cell effects' one; none at startup.
    private GlobalEffect? _selectedGlobalEffect;
    private readonly FormatStrip _formatStrip = new();

    // The Custom format's fields, after the format thumbnails (workfiles/20261104-custom-output-format.md);
    // unset, they show greyed the values the first pick of Custom takes.
    private readonly Label _customWidthLabel = new() { Text = Strings.MainWidth, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 3, 0, 3) };
    private readonly NumericUpDown _customWidth = CustomField();
    private readonly Label _customHeightLabel = new() { Text = Strings.MainHeightAfterWidth, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 0, 3) };
    private readonly NumericUpDown _customHeight = CustomField();
    private readonly CheckBox _customExact = new() { Text = Strings.MainExactPixels, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 3, 3, 3) };

    // The Auto button: the ratio and the separators showing the most of the images, put in the Custom format
    // (workfiles/20261207-auto-output-format.md).
    private readonly Button _formatAutoFit = new() { Text = Strings.MainFormatAutoFit, AutoSize = true, Anchor = AnchorStyles.Left, TabStop = false, Margin = new Padding(12, 3, 3, 3) };

    // Set while the Custom fields are written from the state: their events then change nothing.
    private bool _showingCustom;

    // The Custom format the canvas's edges drag from: the canvas at the press, in the Custom fields' units and mode.
    private CustomFormat? _canvasResizeFrom;
    private readonly Button _soundtrackBrowse = new() { Text = Strings.MainBrowse, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _soundtrackFile = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TrackBar _soundtrackVolume = OptionSlider(0, (int)(Soundtrack.MaxLevel * 100), 10);
    private readonly SliderCaption _soundtrackVolumeLabel = new();

    // The soundtrack's part — its From and To in the file, in frames of the export's rate, as the Frames trim's — and
    // whether it loops (workfiles/20261106-video-range.md § Soundtrack Trim).
    private readonly Label _soundtrackFromLabel = new() { Text = Strings.MainSoundtrackFrom, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 3, 0, 3) };
    private readonly StepSlider _soundtrackFrom = OptionSlider(0, 1, Animation.FramesPerSecond, controlStep: Animation.FramesPerSecond);
    private readonly FrameField _soundtrackFromField = new();
    private readonly Label _soundtrackToLabel = new() { Text = Strings.MainSoundtrackTo, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(9, 3, 0, 3) };
    private readonly StepSlider _soundtrackTo = OptionSlider(0, 1, Animation.FramesPerSecond, controlStep: Animation.FramesPerSecond);
    private readonly FrameField _soundtrackToField = new();
    private readonly CheckBox _soundtrackLoop = new() { Text = Strings.MainSoundtrackLoop, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 3, 3, 3) };

    // The soundtrack's file and level, kept while it is off; cleared by its Resets and Clear all.
    private Soundtrack? _soundtrack;
    private bool _soundtrackOn;

    // The level set before any file is chosen, given to the first one.
    private double _soundtrackLevel = 1;

    // The fade's options: its duration in tenths of a second, and its curve, drawn on two exclusive buttons.
    private readonly TrackBar _fadeDuration = OptionSlider((int)Math.Round(SoundFade.MinDuration.TotalSeconds * 10), (int)Math.Round(SoundFade.MaxDuration.TotalSeconds * 10), 5, controlStep: 1);
    private readonly SliderCaption _fadeDurationLabel = new();
    private readonly RadioButton _fadeSquared = CurveButton();
    private readonly RadioButton _fadeLinear = CurveButton();

    // The fade's settings, kept while it is off; back to their initial state, off, with its Resets and Clear all.
    private SoundFade _fade = SoundFade.Initial;
    private bool _fadeOn;

    // The borders' options; the last color chosen is remembered between sessions.
    private readonly ComboBox _bordersStyle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90, Anchor = AnchorStyles.Left };
    private readonly ColorSplitButton _bordersColor = new();
    private readonly PictureBox _bordersOpacityIcon = OpacityIcon();

    // The color the Color… button's swatch shows, so it is drawn again only when the borders' color changes.
    private Color? _bordersSwatchColor;
    // In thousandths of the grid's shorter side: Control + wheel steps by 0.5 %.
    private readonly TrackBar _bordersThickness = OptionSlider((int)Math.Round(GridBorders.MinThickness * 1000), (int)Math.Round(GridBorders.MaxThickness * 1000), 5, controlStep: 5);
    private readonly SliderCaption _bordersThicknessLabel = new();
    private readonly TrackBar _bordersOpacity = OptionSlider((int)Math.Round(GridBorders.MinOpacity * 100), 100, 10);
    private readonly SliderCaption _bordersOpacityLabel = new();
    private readonly CheckBox _bordersInnerLines = new() { Text = Strings.MainBordersInnerLines, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly CheckBox _bordersOuterFrame = new() { Text = Strings.MainBordersOuterFrame, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly CheckBox _bordersRounded = new() { Text = Strings.MainBordersTwitterCorners, AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly ToolStripMenuItem _twitterCornersDefault = new(Strings.MainSettingsTwitterCornersDefault);

    // The UI language, one of AppSettings.Languages, applied at the next start: its label bilingual, each language named in
    // its own, whatever the language in force (workfiles/20261105-french-translation.md § UI Language Setting).
    private readonly ToolStripMenuItem _language = new("Language / Langue");

    // The longer side an MP4 or GIF export is clamped to, one of AppSettings.VideoMaxSides (workfiles/20261010-optimisation-lack-of-memory.md § 2.3).
    private readonly ToolStripMenuItem _videoSize = new(Strings.MainSettingsVideoSize);
    private readonly ToolStripMenuItem _guideApproach = new(Strings.MainSettingsGuideApproach);
    private readonly ToolStripMenuItem _gapBarsFrom = new(Strings.MainSettingsGapBarsFrom);
    private readonly ToolStripMenuItem _gapBarsFromCenter = new(Strings.MainSettingsGapBarsCenter);
    private readonly ToolStripMenuItem _gapBarsFromEdges = new(Strings.MainSettingsGapBarsEdges);

    // Whether the borders' initial state has its Twitter corners: a setting of the ⚙ menu, remembered between sessions.
    private bool _roundedByDefault = AppSettings.TwitterCornersByDefault;

    // The borders' settings, kept while they are off; back to their initial state, off, with Clear all.
    private GridBorders _borders = GridBorders.Initial(AppSettings.BorderColor, AppSettings.TwitterCornersByDefault);
    private bool _bordersOn;

    // The seams' option: how far the fade reaches from a seam, in percent of the smallest cell's shorter side.
    private readonly TrackBar _seamsDepth = OptionSlider((int)Math.Round(SeamFade.MinDepth * 100), (int)Math.Round(SeamFade.MaxDepth * 100), 5);
    private readonly SliderCaption _seamsDepthLabel = new();

    // The seams' settings, kept while they are off; back to their initial state, off, with their Resets and Clear all.
    private SeamFade _seams = SeamFade.Initial;
    private bool _seamsOn;
    private readonly TrackBar _cascadePause = OptionSlider(0, (int)Math.Round(VideoCascade.MaxPause.TotalSeconds * 10), 5, controlStep: 1);
    private readonly SliderCaption _cascadePauseLabel = new();
    private VideoCascade _cascade = VideoCascade.Initial;
    private bool _cascadeOn;

    // Ctrl+Z / Ctrl+Y over everything the user composes (RULES.md § Undo History); started once the
    // startup files are in, so they are the initial state.
    private readonly GridHistory _history;

    public MainForm(string[] args, string? secondTitle = null, bool savesWindowSize = true)
    {
        _startupFiles = args;
        this._savesWindowSize = savesWindowSize;
        this._history = new GridHistory(this.CaptureState, () => this._preview.InGesture);
        this._history.Changing += (_, change) => this.PauseSequenceOnEdit(change);
        this._preview.ReleaseImage = this.ReleaseLeavingImage;
        this._colorDialog = new SharedColorDialog(message => this.ShowStatus(Texts.Format(Strings.MainCustomColorsNotSaved, message), error: true));
        this.WriteMaxZoom();

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        this.SecondTitle = secondTitle;
        this.Text = secondTitle is null ? AppTitle : $"{AppTitle} — {secondTitle}";
        Icon = AppIcon.Load();
        // The monitor it was last used on, else the primary screen — created there, so it takes that
        // monitor's DPI from the start; centered on it at load.
        this._startScreen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == AppSettings.WindowScreen) ?? Screen.PrimaryScreen!;
        this.StartPosition = FormStartPosition.Manual;
        this.Location = this._startScreen.WorkingArea.Location;

        // The size it had at its last use, else the default — logical pixels, scaled with the rest.
        var remembered = AppSettings.WindowClientSize;
        _sizeRemembered = remembered is not null;
        ClientSize = remembered ?? new Size(960, 860);
        MinimumSize = new Size(480, 320);
        AllowDrop = true;

        _outputButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _outputButtons.Controls.Add(_settingsButton);
        _outputButtons.Controls.Add(_copyButton);
        _outputButtons.Controls.Add(_copyLastButton);
        _outputButtons.Controls.Add(_saveButton);
        this.SetUpOutputReadout();
        this.SetUpMemory();

        // Clear button on the left, then the status line, output buttons on the right.
        _bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(8),
        };
        _bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _bottom.Controls.Add(_clearButton, 0, 0);
        _statusLine = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Left,
        };
        _statusLine.Controls.Add(_status);
        _statusLine.Controls.Add(this._openFolderLink);
        _statusLine.Controls.Add(_cancelButton);
        _bottom.Controls.Add(_statusLine, 1, 0);
        _bottom.Controls.Add(_outputButtons, 2, 0);

        // Play / Pause, the timeline taking the rest, then the grid's time and the length readout as its total.
        // The range's controls on a line of their own under the timeline, which keeps the row's width
        // (workfiles/20261106-video-range.md § Timeline, Iteration 6).
        this._transportRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        this._transportRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        this._transportRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        this._transportRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        this._transportRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        this._transportRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        this._rangeControls.Controls.AddRange([this._rangeStartField, this._rangeDash, this._rangeEndField, this._rangeLoopReadout, this._rangeAuto, this._keepRange, this._fitToSoundtrack, this._allSurfaces]);
        this._transportRow.Controls.Add(this._playButton, 0, 0);
        this._transportRow.Controls.Add(this._timeline, 1, 0);
        this._transportRow.Controls.Add(this._positionReadout, 2, 0);
        this._transportRow.Controls.Add(this._lengthReadout, 3, 0);
        this._transportRow.Controls.Add(this._rangeControls, 1, 1);

        _tabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _tabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _tabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _tabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _tabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _tabsRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _effectsLabel.Font = new Font(Font, FontStyle.Bold);
        _tabsRow.Controls.Add(_effectsLabel, 0, 0);
        _tabsRow.Controls.Add(_effectTabs, 1, 0);
        this._tabsRow.Controls.Add(this._presetButton, 3, 0);
        _tabsRow.Controls.Add(_resetButton, 4, 0);
        _optionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _optionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _optionsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _optionsRow.Controls.Add(_optionsHost, 0, 0);
        _optionsRow.Controls.Add(_effectResetButton, 1, 0);
        _optionsHost.Controls.AddRange([.. _options.Values]);
        // One feature per line (workfiles/20261104-options-toolbar-layout.md § Feature Lines of the Pilot Tabs).
        this.BuildBackgroundOptions((FeatureLinesPanel)this._options[ImageEffect.Background]);
        _options[ImageEffect.Crop].Controls.Add(this._crop);
        // The edge and the opacity on a first line, the other treatments on a second, as the Background's two lines.
        var cutoutEdgeLine = OptionLine();
        var (opacity, opacityLabel) = this._cutoutAmounts[CutoutBackground.Opacity];
        cutoutEdgeLine.Controls.AddRange([this._cutoutGrow, this._cutoutGrowLabel, this._cutoutSoften, this._cutoutSoftenLabel, this._cutoutInvert, opacity, opacityLabel]);
        var cutoutBackgroundLine = OptionLine();
        cutoutBackgroundLine.Controls.AddRange([this._cutoutColor, this._cutoutColorOpacityIcon]);
        foreach (var treatment in (CutoutBackground[])[CutoutBackground.Color, CutoutBackground.Blur, CutoutBackground.Pixelate])
        {
            var (slider, label) = this._cutoutAmounts[treatment];
            cutoutBackgroundLine.Controls.AddRange([slider, label]);
        }

        var cutoutLines = OptionLine();
        cutoutLines.FlowDirection = FlowDirection.TopDown;
        cutoutLines.Controls.AddRange([cutoutEdgeLine, cutoutBackgroundLine]);

        // The tolerance, the gaps and the holes in a column right after the modes they belong to (layout B).
        var cutoutToleranceLine = OptionLine();
        cutoutToleranceLine.Controls.AddRange([this._cutoutTolerance, this._cutoutToleranceLabel]);
        var cutoutGapsLine = OptionLine();
        cutoutGapsLine.Controls.AddRange([this._cutoutGaps, this._cutoutGapsLabel, this._cutoutFillHoles]);
        var cutoutEnclosedLines = OptionLine();
        cutoutEnclosedLines.FlowDirection = FlowDirection.TopDown;
        cutoutEnclosedLines.Controls.AddRange([cutoutToleranceLine, cutoutGapsLine]);
        this._options[ImageEffect.Cutout].Controls.AddRange([this._cutoutMode, cutoutEnclosedLines, this._cutoutReach, this._cutoutBackground, cutoutLines]);
        this._options[ImageEffect.Upscale].Controls.AddRange([this._upscaleModel, this._upscaleStrip, this._upscaleButton, this._upscaleReason]);
        _options[ImageEffect.Zoom].Controls.AddRange([_zoom, _zoomLabel, this._zoomFit]);
        this._motionKind.Items.AddRange([Strings.MainMotionKindZoom]);
        this._motionKind.SelectedIndex = (int)MotionEffect.Default.Kind;
        this._motionKind.DrawItem += (_, e) =>
        {
            // Each kind after its icon (RULES.md § Icons): Zoom's magnifying glass, the only kind for now.
            if (e.Index >= 0)
            {
                UiIcons.DrawItem(this._motionKind, e, UiIcons.Zoom, (string)this._motionKind.Items[e.Index]!);
            }
        };
        this._motionCycle.Value = -(int)MotionEffect.Default.Cycle.TotalSeconds;
        this._options[ImageEffect.Animations].Controls.AddRange([this._motionKind, this._motionCycle, this._motionCycleLabel]);
        _options[ImageEffect.Rotate].Controls.AddRange([this._quarterTurns, this._angle, this._angleLabel]);
        _options[ImageEffect.Flip].Controls.Add(this._flip);
        // One feature per line: the trim's two ends, the starting point, Freeze, the speed — the frame sliders long.
        var frames = (FeatureLinesPanel)this._options[ImageEffect.Frames];
        frames.AddLine(this._trimFromLabel, new SliderBox(this._trimFrom, null, width: SliderBox.LongWidth), this._trimFromField);
        frames.AddLine(this._trimToLabel, new SliderBox(this._trimTo, null, width: SliderBox.LongWidth), this._trimToField);
        frames.AddLine(this._framesCaption, new SliderBox(this._frames, this._framesLabel, width: SliderBox.LongWidth), this._framesField);
        frames.AddLine(this._freeze);
        frames.AddLine(Strings.MainLineSpeed, new SliderBox(this._speed, this._speedLabel));
        _options[ImageEffect.Colors].Controls.AddRange(
            [this._saturation, this._saturationLabel, this._hue, this._hueLabel, this._brightness, this._brightnessLabel, this._contrast, this._contrastLabel]);

        // Each label as wide as its widest value, so moving a slider never shifts the ones after it.
        this._saturationLabel.MinimumSize = new Size(TextRenderer.MeasureText(SignedPercentText(Strings.MainColorSaturation, -100), this._saturationLabel.Font).Width, 0);
        this._hueLabel.MinimumSize = new Size(TextRenderer.MeasureText(HueText(-ColorsEffect.MaxHue), this._hueLabel.Font).Width, 0);
        this._brightnessLabel.MinimumSize = new Size(TextRenderer.MeasureText(SignedPercentText(Strings.MainColorBrightness, -100), this._brightnessLabel.Font).Width, 0);
        this._contrastLabel.MinimumSize = new Size(TextRenderer.MeasureText(SignedPercentText(Strings.MainColorContrast, -100), this._contrastLabel.Font).Width, 0);
        this._cutoutGrowLabel.MinimumSize = new Size(TextRenderer.MeasureText(GrowText(-100), this._cutoutGrowLabel.Font).Width, 0);
        this._cutoutSoftenLabel.MinimumSize = new Size(TextRenderer.MeasureText(SoftenText(100), this._cutoutSoftenLabel.Font).Width, 0);
        this._cutoutToleranceLabel.MinimumSize = new Size(TextRenderer.MeasureText(ToleranceText(100), this._cutoutToleranceLabel.Font).Width, 0);
        this._cutoutGapsLabel.MinimumSize = new Size(TextRenderer.MeasureText(GapsText(100), this._cutoutGapsLabel.Font).Width, 0);
        this.AttachValueFields();
        _options[ImageEffect.Blur].Controls.AddRange([this._blurKind, _blurIntensityIcon, _blurIntensity, _blurIntensityLabel]);
        _options[ImageEffect.Volume].Controls.AddRange([_mute, _volume, _volumeLabel]);
        _globalTabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _globalTabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _globalTabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _globalTabsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _globalTabsRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _globalLabel.Font = new Font(Font, FontStyle.Bold);
        _globalTabsRow.Controls.Add(_globalLabel, 0, 0);
        _globalTabsRow.Controls.Add(_globalTabs, 1, 0);
        _globalTabsRow.Controls.Add(_globalResetButton, 3, 0);
        _globalOptionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _globalOptionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _globalOptionsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _globalOptionsRow.Controls.Add(_globalOptionsHost, 0, 0);
        _globalOptionsRow.Controls.Add(_globalEffectResetButton, 1, 0);
        _globalOptionsHost.Controls.AddRange([.. _globalOptions.Values]);
        _bordersStyle.Items.AddRange([Strings.MainBorderCorners, Strings.MainBorderSolid, Strings.MainBorderDashed, Strings.MainBorderDotted, Strings.MainBorderDouble]);
        _globalOptions[GlobalEffect.Format].Controls.AddRange([_formatStrip, this._customWidthLabel, this._customWidth, this._customHeightLabel, this._customHeight, this._customExact, this._formatAutoFit]);
        _globalOptions[GlobalEffect.Soundtrack].Controls.AddRange(
            [_soundtrackBrowse, _soundtrackFile, _soundtrackVolume, _soundtrackVolumeLabel, this._soundtrackFromLabel, this._soundtrackFrom, this._soundtrackFromField, this._soundtrackToLabel, this._soundtrackTo, this._soundtrackToField, this._soundtrackLoop]);
        _globalOptions[GlobalEffect.Fade].Controls.AddRange([_fadeDuration, _fadeDurationLabel, _fadeSquared, _fadeLinear]);
        _globalOptions[GlobalEffect.Borders].Controls.AddRange(
            [_bordersStyle, this._bordersColor, this._bordersOpacityIcon, _bordersOpacity, _bordersOpacityLabel, _bordersThickness, _bordersThicknessLabel, this._bordersInnerLines, _bordersOuterFrame, _bordersRounded]);
        this._globalOptions[GlobalEffect.Seams].Controls.AddRange([this._seamsDepth, this._seamsDepthLabel]);
        this.BuildGridBackgroundOptions();
        this._globalOptions[GlobalEffect.Cascade].Controls.AddRange([this._cascadePause, this._cascadePauseLabel]);
        this.BuildLayerOptions();
        this.BuildSurfaceOptions();
        foreach (var lines in this._options.Values.Concat(this._globalOptions.Values).OfType<FeatureLinesPanel>())
        {
            lines.PreferredHeightChanged += (_, _) => this.FitEffectRows();
        }

        // Docked in reverse order of addition: the options row and the tabs row, then the bottom bar,
        // the global options row above it, the global tabs row above that and the transport above them,
        // span the whole width; the layout strip takes the left of what remains, the file explorer the
        // right — its splitter docked against it — and the fill control goes first so it gets the rest.
        // Its content let go once the window has shown (FinishStartup): the window does not wait for it.
        this._explorer.ContentHeld = true;
        _explorer.Open = AppSettings.ExplorerPanelOpen;
        _explorer.OpenWidth = AppSettings.ExplorerWidth;
        _explorer.TileSize = AppSettings.ExplorerTileSize;
        _explorer.PagesPerLoad = AppSettings.ExplorerPagesPerLoad;
        this._explorer.SetThumbnailSteps(AppSettings.ThumbnailStepPercents, AppSettings.ThumbnailWorkers);
        this._explorer.ThumbnailsPass = AppSettings.ThumbnailsPass;
        this._preview.GuideApproach = AppSettings.GuideApproach;
        this._preview.GapBarsFromEdges = AppSettings.GapBarsFromEdges;
        _explorer.ContentSearch = AppSettings.ExplorerContentSearch;
        this._explorer.FileOrder = AppSettings.ExplorerFileOrder;
        this._explorer.View = AppSettings.ExplorerView;
        (this._explorer.FolderGroups, this._explorer.SearchGroups) = AppSettings.ExplorerGroups;
        this._explorer.PatternsOff = AppSettings.ExplorerPatternsOff;
        this._explorer.ArrowStyle = AppSettings.OcrArrow;
        _explorer.OpenFolder = AppSettings.ExplorerOpenFolder;
        this._explorer.FaceAnalysis = AppSettings.FaceAnalysis;
        this._explorer.FaceGroupingLevel = AppSettings.FaceGrouping;
        this._explorer.VisualAnalysis = AppSettings.VisualAnalysis;
        this._explorer.SimilarImagesLevel = AppSettings.SimilarImages;
        this._explorer.Captions = AppSettings.Captions;
        this._explorer.FrenchSearch = AppSettings.FrenchSearch;
        this._explorer.GiphyViewsShown = AppSettings.GiphyViewsShown;
        // Every start opens on the favorites, whatever view was left: the open folder alone is remembered.
        this._explorer.Mode = ExplorerMode.Favorites;
        _explorerSplitter.Visible = _explorer.Open;
        ApplyExplorerSplitterBounds();
        Controls.Add(_preview);
        Controls.Add(_explorerSplitter);
        Controls.Add(_explorer);
        Controls.Add(_layouts);
        this.Controls.Add(this._transportRow);
        Controls.Add(_globalTabsRow);
        Controls.Add(_globalOptionsRow);
        Controls.Add(_bottom);
        Controls.Add(_tabsRow);
        Controls.Add(_optionsRow);
        ResumeLayout(performLayout: true);

        // A long message wraps within the space left between the buttons, the bottom bar growing taller.
        _bottom.SizeChanged += (_, _) => FitStatusWidth();
        _outputButtons.SizeChanged += (_, _) => FitStatusWidth();
        _cancelButton.VisibleChanged += (_, _) => FitStatusWidth();
        this._openFolderLink.VisibleChanged += (_, _) => this.FitStatusWidth();
        this._openFolderLink.SizeChanged += (_, _) => this.FitStatusWidth();
        this._openFolderLink.LinkClicked += (_, _) =>
        {
            if (this._savedFile is { } saved)
            {
                this.ShowInExplorer(saved);
            }
        };
        _clearButton.Click += (_, _) => ClearAll();

        // The transport: the button gives the focus back to the preview, so Space and the arrows act on the grid.
        this._playButton.Click += (_, _) =>
        {
            this.TogglePlayback();
            this._preview.Focus();
        };
        this._toolTip.SetToolTip(this._playButton, Strings.MainTransportPlayTip);
        this._playButton.MinimumSize = new Size(this.LogicalToDeviceUnits(36), 0);
        this._timeline.SeekStarted += (_, _) => this._preview.HoldPlayback();
        this._timeline.Seeking += (_, time) =>
        {
            this.SeekTimeline(time, scrub: true);
            this.RefreshTransportPosition();
        };
        this._timeline.SeekEnded += (_, _) => this._preview.ReleasePlayback();

        // The range: its handles hold the grid like a seek, the grid shown where the handle stands; its fields, its
        // checkbox and Fit to soundtrack under the timeline (workfiles/20261106-video-range.md).
        this._toolTip.SetToolTip(this._timeline, Strings.MainTimelineTip);
        this._timeline.HandleDragStarted += (_, _) => this._preview.HoldPlayback();
        this._timeline.HandleMoved += (_, e) => this.MoveRangeHandle(e.Handle, e.Time);
        this._timeline.HandleDragEnded += (_, _) =>
        {
            this._preview.ReleasePlayback();
            this.RefreshLength();
        };
        this._rangeStartField.SetFrameRate(Animation.FramesPerSecond);
        this._rangeEndField.SetFrameRate(Animation.FramesPerSecond);
        this._toolTip.SetToolTip(this._rangeStartField, Strings.MainRangeStartTip);
        this._toolTip.SetToolTip(this._rangeEndField, Strings.MainRangeEndTip);
        foreach (var field in this._rangeStartField.Controls.Cast<Control>().Concat(this._rangeEndField.Controls.Cast<Control>()))
        {
            this._toolTip.SetToolTip(field, this._rangeStartField.Contains(field) ? Strings.MainRangeStartTip : Strings.MainRangeEndTip);
        }

        this._rangeStartField.ValueChanged += (_, _) =>
        {
            if (!this._showingRange)
            {
                this.SetRange(this.CurrentRange.WithStart(Animation.FrameTime(this._rangeStartField.Value)));
            }
        };
        this._rangeEndField.ValueChanged += (_, _) =>
        {
            if (!this._showingRange)
            {
                this.SetRange(this.CurrentRange.WithEnd(Animation.FrameTime(this._rangeEndField.Value)));
            }
        };
        // Auto: the length the videos set, the whole loop again (Iteration 9).
        this._toolTip.SetToolTip(this._rangeAuto, Strings.MainRangeAutoTip);
        this._toolTip.SetToolTip(this._rangeLoopReadout, Strings.MainRangeLoopTip);
        this._rangeAuto.Click += (_, _) =>
        {
            this.SetRange(VideoRange.Whole(this.NaturalVideoLength));
            this._preview.Focus();
        };
        this._toolTip.SetToolTip(this._keepRange, Strings.MainKeepRangeTip);
        this._keepRange.CheckedChanged += (_, _) =>
        {
            if (!this._showingRange && !this.IsExporting)
            {
                this._keepRangeOn = this._keepRange.Checked;
                this.UpdateButtons();
            }
        };
        this._toolTip.SetToolTip(this._fitToSoundtrack, Strings.MainFitToSoundtrackTip);
        this._fitToSoundtrack.Click += (_, _) =>
        {
            if (this.ActiveSoundtrack is { } soundtrack)
            {
                this.SetRange(VideoRange.FitTo(soundtrack));
            }

            this._preview.Focus();
        };
        this._preview.PlaybackChanged += (_, _) => this.RefreshTransport();
        this._transportTimer.Tick += (_, _) => this.RefreshTransportPosition();
        this._transportTimer.Start();
        this._toolTip.SetToolTip(this._clearButton, Strings.MainClearAllTip);
        // Grouped by meaning, a submenu per subject (RULES.md § Settings Menu): the toggle turning a feature on first,
        // its settings after it, a destructive action last after a separator.
        this._gridSettings.DropDownItems.AddRange([this._twitterCornersDefault, this._videoSize, this._guideApproach, this._gapBarsFrom]);
        this._explorerSettings.DropDownItems.AddRange(
            [this._explorerFolder, this._secondarySources, new ToolStripSeparator(), this._explorerGroups, this._explorerPages, this._thumbnailsPass, this._thumbnailSteps,
             this._thumbnailWorkers, new ToolStripSeparator(), this._forgetThumbnails]);
        this._textSettings.DropDownItems.AddRange([this._explorerContentSearch, this._ocrResultStyle, this._rebuildContent]);
        this._facesSettings.DropDownItems.AddRange([this._faceAnalysis, this._faceGrouping, new ToolStripSeparator(), this._forgetFaces]);
        this._visualSettings.DropDownItems.AddRange(
            [this._visualAnalysis, this._similarImages, this._captions, this._frenchSearch, new ToolStripSeparator(), this._forgetVisual]);
        this._analysisSettings.DropDownItems.AddRange([this._textSettings, this._facesSettings, this._visualSettings]);
        this._onlineSettings.DropDownItems.AddRange([this._giphyMenu, this._downloadHistoryMenu, this._downloadFoldersMenu, this._xAccountMenu]);
        this._settingsMenu.Items.AddRange(
        [
            this._language, this._startWithWindows, new ToolStripSeparator(),
            this._gridSettings, this._explorerSettings, this._analysisSettings, this._onlineSettings, new ToolStripSeparator(),
            this._memoryMenu, this._componentUpdates, new ToolStripSeparator(),
            this._keyboardShortcuts, this._openAppFolder,
        ]);
        // An icon per action and toggle, never on a caption nor a submenu's values (RULES.md § Icons).
        UiIcons.Set(this._language, UiIcons.Language);
        UiIcons.Set(this._startWithWindows, UiIcons.StartWithWindows);
        UiIcons.Set(this._twitterCornersDefault, UiIcons.TwitterCorners);
        UiIcons.Set(this._videoSize, UiIcons.Video);
        UiIcons.Set(this._guideApproach, UiIcons.Guides);
        UiIcons.Set(this._gapBarsFrom, UiIcons.GapBars);
        UiIcons.Set(this._gridSettings, UiIcons.SettingsGrid);
        UiIcons.Set(this._explorerSettings, UiIcons.Folder);
        UiIcons.Set(this._analysisSettings, UiIcons.Analysis);
        UiIcons.Set(this._textSettings, UiIcons.TextRead);
        UiIcons.Set(this._facesSettings, UiIcons.People);
        UiIcons.Set(this._visualSettings, UiIcons.Tags);
        UiIcons.Set(this._onlineSettings, UiIcons.OnlineServices);
        UiIcons.Set(this._explorerFolder, UiIcons.BaseFolder);
        UiIcons.Set(this._secondarySources, UiIcons.SecondarySources);
        UiIcons.Set(this._explorerPages, UiIcons.Pages);
        UiIcons.Set(this._thumbnailSteps, UiIcons.ThumbnailSteps);
        UiIcons.Set(this._thumbnailWorkers, UiIcons.ThumbnailWorkers);
        UiIcons.Set(this._thumbnailsPass, UiIcons.ThumbnailsPass);
        UiIcons.Set(this._forgetThumbnails, UiIcons.Forget);
        UiIcons.Set(this._explorerGroups, UiIcons.FolderGroups);
        UiIcons.Set(this._explorerContentSearch, UiIcons.TextRead);
        UiIcons.Set(this._rebuildContent, UiIcons.Rebuild);
        UiIcons.Set(this._ocrResultStyle, UiIcons.OcrResultStyle);
        UiIcons.Set(this._ocrArrowCurved, UiIcons.CurvedArrow);
        UiIcons.Set(this._ocrArrowThickness, UiIcons.Thickness);
        UiIcons.Set(this._faceAnalysis, UiIcons.People);
        UiIcons.Set(this._faceGrouping, UiIcons.Group);
        UiIcons.Set(this._forgetFaces, UiIcons.Forget);
        UiIcons.Set(this._visualAnalysis, UiIcons.Tags);
        UiIcons.Set(this._similarImages, UiIcons.Strictness);
        UiIcons.Set(this._captions, UiIcons.Caption);
        UiIcons.Set(this._frenchSearch, UiIcons.Translate);
        UiIcons.Set(this._forgetVisual, UiIcons.Forget);
        UiIcons.Set(this._componentUpdates, UiIcons.ComponentUpdates);
        UiIcons.Set(this._keyboardShortcuts, UiIcons.Keyboard);
        UiIcons.Set(this._openAppFolder, UiIcons.OpenFolder);
        this.InitGiphySettings();
        this.InitDownloadHistorySettings();
        this.InitDownloadFolderSettings();
        this.InitXAccount();
        UiIcons.Attach(this._settingsMenu);
        for (int pages = FileExplorerPanel.MinPagesPerLoad; pages <= FileExplorerPanel.MaxPagesPerLoad; pages++)
        {
            int choice = pages;
            var item = new ToolStripMenuItem(choice.ToString()) { Tag = choice };
            item.Click += (_, _) => SetExplorerPagesPerLoad(choice);
            _explorerPages.DropDownItems.Add(item);
        }

        // The tiles' steps below 100 %, each checked on or off, then 100 %, always the last step
        // (workfiles/20261120-explorer-progressive-thumbnails.md § Steps).
        foreach (int percent in ThumbnailSteps.Choices)
        {
            int choice = percent;
            var item = new ToolStripMenuItem(Texts.Format(Strings.MainSettingsThumbnailStepPercent, choice)) { Tag = choice };
            item.Click += (_, _) => this.ToggleThumbnailStep(choice);
            this._thumbnailSteps.DropDownItems.Add(item);
        }

        this._thumbnailSteps.DropDownItems.Add(new ToolStripMenuItem(Texts.Format(Strings.MainSettingsThumbnailStepPercent, ThumbnailSteps.Full)) { Checked = true, Enabled = false });
        for (int workers = ThumbnailSteps.MinWorkers; workers <= ThumbnailSteps.MaxWorkers; workers++)
        {
            int choice = workers;
            var item = new ToolStripMenuItem(choice.ToString()) { Tag = choice };
            item.Click += (_, _) => this.SetThumbnailWorkers(choice);
            this._thumbnailWorkers.DropDownItems.Add(item);
        }

        // Series first, then the name groups, the known sources in a submenu of their own after AI with the
        // sources found by themselves (workfiles/20261103-file-explorer-groups.md § File Name Patterns).
        this._explorerGroups.DropDownItems.Add(this.GroupItem(NamePatterns.SeriesId, Strings.MainExplorerGroupSeries));
        this._explorerGroups.DropDownItems.Add(new ToolStripSeparator());
        var sources = new ToolStripMenuItem(Strings.MainExplorerGroupSources) { ToolTipText = Strings.MainExplorerGroupSourcesTip };
        UiIcons.Set(sources, UiIcons.Sources);
        foreach (var group in NamePatterns.Groups)
        {
            if (group.IsSource)
            {
                sources.DropDownItems.Add(this.GroupItem(group.Id, group.Title));
                continue;
            }

            this._explorerGroups.DropDownItems.Add(this.GroupItem(group.Id, group.Title));
            if (group.Id == "AI")
            {
                this._explorerGroups.DropDownItems.Add(sources);
            }
        }

        sources.DropDownItems.Add(new ToolStripSeparator());
        sources.DropDownItems.Add(this.GroupItem(NamePatterns.DetectedSourcesId, Strings.MainExplorerGroupDetectedSources));

        foreach (int percent in GridPreview.GuideApproachChoices)
        {
            var item = new ToolStripMenuItem(percent == 0 ? Strings.MainGuideApproachStopOnly : Texts.Format(Strings.MainGuideApproachPercent, percent)) { Tag = percent };
            item.Click += (_, _) => this.SetGuideApproach(percent);
            this._guideApproach.DropDownItems.Add(item);
        }

        string[] strictnessLevels = [Strings.MainStrictnessVeryLoose, Strings.MainStrictnessLoose, Strings.MainStrictnessNormal, Strings.MainStrictnessStrict, Strings.MainStrictnessVeryStrict];
        for (int level = 0; level < strictnessLevels.Length; level++)
        {
            int chosen = level;
            var item = new ToolStripMenuItem(strictnessLevels[level]) { Tag = level };
            item.Click += (_, _) => this.SetFaceGrouping(chosen);
            this._faceGrouping.DropDownItems.Add(item);
            var similar = new ToolStripMenuItem(strictnessLevels[level]) { Tag = level };
            similar.Click += (_, _) => this.SetSimilarImages(chosen);
            this._similarImages.DropDownItems.Add(similar);
        }

        this._gapBarsFrom.DropDownItems.AddRange([this._gapBarsFromCenter, this._gapBarsFromEdges]);
        this._gapBarsFromCenter.Click += (_, _) => this.SetGapBarsFromEdges(false);
        this._gapBarsFromEdges.Click += (_, _) => this.SetGapBarsFromEdges(true);

        this._ocrResultStyle.DropDownItems.AddRange([this._ocrArrowCurved, this._ocrArrowThickness, this._ocrArrowColor]);
        for (int thickness = OcrArrowStyle.MinThickness; thickness <= OcrArrowStyle.MaxThickness; thickness++)
        {
            int choice = thickness;
            var item = new ToolStripMenuItem(choice == 0 ? Strings.MainArrowThicknessNone : $"{choice} px") { Tag = choice };
            item.Click += (_, _) => this.SetOcrArrow(this._explorer.ArrowStyle with { Thickness = choice });
            this._ocrArrowThickness.DropDownItems.Add(item);
        }

        _toolTip.SetToolTip(_settingsButton, Strings.MainSettings);
        _settingsButton.Click += (_, _) => ShowSettings();
        _startWithWindows.Click += (_, _) => ToggleStartWithWindows();
        _twitterCornersDefault.ToolTipText = Strings.MainSettingsTwitterCornersDefaultTip;
        _twitterCornersDefault.Click += (_, _) => ToggleTwitterCornersDefault();
        this._videoSize.ToolTipText = Strings.MainSettingsVideoSizeTip;
        foreach (int side in AppSettings.VideoMaxSides)
        {
            int choice = side;
            var item = new ToolStripMenuItem(VideoSizeLabel(choice)) { Tag = choice };
            item.Click += (_, _) => this.SetVideoMaxSide(choice);
            this._videoSize.DropDownItems.Add(item);
        }

        this._language.ToolTipText = Strings.MainLanguageTip;
        foreach (string language in AppSettings.Languages)
        {
            string choice = language;
            var item = new ToolStripMenuItem(LanguageName(choice)) { Tag = choice };
            item.Click += (_, _) => this.SetLanguage(choice);
            this._language.DropDownItems.Add(item);
        }

        _explorerFolder.ToolTipText = Strings.MainSettingsExplorerFolderTip;
        _explorerFolder.Click += (_, _) => PickExplorerFolder();
        this._secondarySources.ToolTipText = Strings.MainSettingsSecondarySourcesTip;
        this._secondarySources.Click += (_, _) => this.EditSecondarySources();
        this._guideApproach.ToolTipText = Strings.MainSettingsGuideApproachTip;
        this._gapBarsFrom.ToolTipText = Strings.MainSettingsGapBarsFromTip;
        _explorerPages.ToolTipText = Strings.MainSettingsExplorerPagesTip;
        this._thumbnailSteps.ToolTipText = Strings.MainSettingsThumbnailStepsTip;
        this._thumbnailWorkers.ToolTipText = Strings.MainSettingsThumbnailWorkersTip;
        this._thumbnailsPass.ToolTipText = Strings.MainSettingsThumbnailsPassTip;
        this._thumbnailsPass.Click += (_, _) => this.ToggleThumbnailsPass();
        this._forgetThumbnails.ToolTipText = Strings.MainSettingsForgetThumbnailsTip;
        this._forgetThumbnails.Click += (_, _) => this.ForgetThumbnails();
        this._explorerGroups.ToolTipText = Strings.MainSettingsExplorerGroupsTip;
        this._explorerContentSearch.ToolTipText = Strings.MainSettingsContentSearchTip;
        this._explorerContentSearch.Click += (_, _) => this.ToggleExplorerContentSearch();
        this._rebuildContent.ToolTipText = Strings.MainSettingsRebuildContentTip;
        this._rebuildContent.Click += (_, _) => _explorer.RebuildContentIndex();
        this._faceAnalysis.ToolTipText = Strings.MainSettingsFaceAnalysisTip;
        this._faceAnalysis.Click += (_, _) => this.ToggleFaceAnalysis();
        this._faceGrouping.ToolTipText = Strings.MainSettingsFaceGroupingTip;
        this._forgetFaces.ToolTipText = Strings.MainSettingsForgetFacesTip;
        this._forgetFaces.Click += (_, _) => this.ForgetFaces();
        this._visualAnalysis.ToolTipText = Strings.MainSettingsVisualAnalysisTip;
        this._visualAnalysis.Click += (_, _) => this.ToggleVisualAnalysis();
        this._similarImages.ToolTipText = Strings.MainSettingsSimilarImagesTip;
        this._captions.ToolTipText = Strings.MainSettingsCaptionsTip;
        this._captions.Click += (_, _) => this.ToggleCaptions();
        this._frenchSearch.ToolTipText = Strings.MainSettingsFrenchSearchTip;
        this._frenchSearch.Click += (_, _) => this.ToggleFrenchSearch();
        this._forgetVisual.ToolTipText = Strings.MainSettingsForgetVisualTip;
        this._forgetVisual.Click += (_, _) => this.ForgetVisualAnalysis();
        this._ocrResultStyle.ToolTipText = Strings.MainSettingsOcrResultStyleTip;
        this._ocrArrowCurved.ToolTipText = Strings.MainSettingsOcrArrowCurvedTip;
        this._ocrArrowCurved.Click += (_, _) => this.SetOcrArrow(this._explorer.ArrowStyle with { Curved = !this._explorer.ArrowStyle.Curved });
        this._ocrArrowThickness.ToolTipText = Strings.MainSettingsOcrArrowThicknessTip;
        this._ocrArrowColor.ToolTipText = Strings.MainSettingsOcrArrowColorTip;
        this._ocrArrowColor.Click += (_, _) => this.PickOcrArrowColor();
        this._openAppFolder.ToolTipText = Strings.MainSettingsOpenAppFolderTip;
        this._openAppFolder.Click += (_, _) => this.ShowInExplorer(Environment.ProcessPath ?? Application.ExecutablePath);
        this._componentUpdates.ToolTipText = Strings.MainSettingsComponentUpdatesTip;
        this._componentUpdates.Click += (_, _) => this.ShowComponents();
        this._keyboardShortcuts.ToolTipText = Strings.MainSettingsKeyboardShortcutsTip;
        this._keyboardShortcuts.Click += (_, _) => this.ShowShortcuts();
        _explorer.OpenChanged += (_, _) =>
        {
            _explorerSplitter.Visible = _explorer.Open;
            SaveExplorerPanelOpen();
        };
        _explorerSplitter.SplitterMoved += (_, _) =>
        {
            // The dragged width, in logical pixels — read here, where the DPI is the window's current one.
            _explorer.OpenWidth = DeviceToLogicalUnits(_explorer.Width);
            SaveExplorerWidth();
        };
        _explorer.TileSizeChanged += (_, _) => SaveExplorerTileSize();
        _explorer.FolderViewChanged += (_, _) => SaveExplorerFolderView();
        this._explorer.PeopleReset += (_, _) => this._history.Rebase(this._explorer.PeopleState);
        this._explorer.FileOrderChanged += (_, _) => this.SaveExplorerFileOrder();
        this._explorer.ViewChanged += (_, _) => this.SaveExplorerView();
        this._explorer.GroupsChanged += (_, _) => this.SaveExplorerGroups();
        this._explorer.PatternsOffChanged += (_, _) => this.SavePatternsOff();
        _explorer.ChooseFolderRequested += (_, _) => PickExplorerFolder();
        this._explorer.FaceAnalysisRequested += (_, _) =>
        {
            if (!this._explorer.FaceAnalysis)
            {
                this.ToggleFaceAnalysis();
            }
        };
        this._explorer.FaceEngineRequested += (_, _) => this.OfferFaceEngineDownload();
        this._explorer.ComponentsRequested += (_, need) => this.ShowComponents(need);

        // A double-clicked row is added like a file from the Add images picker.
        _explorer.FileActivated += async (_, path) => await AddFilesAsync([path]);
        this._explorer.PresetActivated += async (_, preset) => await this.AddFilesAsync([preset.Path], look: FileExplorerPanel.PresetLookOf(preset.Effects));
        _copyButton.Click += (_, _) => CopyToClipboard();
        _saveButton.Click += (_, _) => Save();
        _copyGif.Click += (_, _) => Copy(GridExport.Format.Gif);
        _copyMp4.Click += (_, _) => Copy(GridExport.Format.Mp4);
        _copyForSharing.Click += (_, _) => CopyForSharing();
        this.AddPngMaxSizes(this._copyPngMaxSize, side => this.Copy(null, side));
        _copyMenu.Items.AddRange([_copyGif, _copyMp4, _copyForSharing, this._copyPngMaxSize, new ToolStripSeparator(), _copyLast]);
        _saveGif.Click += (_, _) => SaveAs(GridExport.Format.Gif);
        _saveMp4.Click += (_, _) => SaveAs(GridExport.Format.Mp4);
        this.AddPngMaxSizes(this._savePngMaxSize, side => this.SaveAs(null, side));
        _saveMenu.Items.AddRange([_saveGif, _saveMp4, this._savePngMaxSize, new ToolStripSeparator(), _saveLast]);
        foreach (var (item, icon) in new (ToolStripItem, UiIcon)[]
        {
            (this._copyGif, UiIcons.Gif), (this._copyMp4, UiIcons.Video), (this._copyForSharing, UiIcons.Share),
            (this._copyPngMaxSize, UiIcons.Png), (this._copyLast, UiIcons.LastVideo),
            (this._saveGif, UiIcons.Gif), (this._saveMp4, UiIcons.Video), (this._savePngMaxSize, UiIcons.Png),
            (this._saveLast, UiIcons.LastVideo),
        })
        {
            UiIcons.Set(item, icon);
        }

        UiIcons.Attach(this._copyMenu);
        UiIcons.Attach(this._saveMenu);

        // The last video's tooltips say whether the grid has changed since: refreshed as they are about to show.
        _copyLastButton.Click += (_, _) => CopyLastVideo();
        _copyLast.Click += (_, _) => CopyLastVideo();
        _saveLast.Click += (_, _) => SaveLastVideo();
        _copyMenu.ShowItemToolTips = true;
        _saveMenu.ShowItemToolTips = true;
        _copyLastButton.MouseEnter += (_, _) => RefreshLastVideoTooltips();
        _copyMenu.Opening += (_, _) => RefreshLastVideoTooltips();
        _saveMenu.Opening += (_, _) => RefreshLastVideoTooltips();

        // The PNG sizes follow the grid as it stands — a zoom, a separator: computed as they are about to show.
        this._copyMenu.Opening += (_, _) => this.RefreshPngMaxSizes(this._copyPngMaxSize);
        this._saveMenu.Opening += (_, _) => this.RefreshPngMaxSizes(this._savePngMaxSize);
        this._copyMenu.Opening += (_, _) => this.RefreshVideoSizeTooltips();
        this._saveMenu.Opening += (_, _) => this.RefreshVideoSizeTooltips();
        this._copyButton.MouseEnter += (_, _) => this.RefreshPngSizeTooltips();
        this._saveButton.MouseEnter += (_, _) => this.RefreshPngSizeTooltips();
        this._copyButton.Menu = this._copyMenu;
        this._saveButton.Menu = this._saveMenu;
        this.SetUpExportChoices();
        _cancelButton.Click += (_, _) => _export?.Cancel();
        UpdateEffectIcons();
        FitEffectRows();

        // The Reset button sizes itself to its font and DPI: the tabs follow it.
        _resetButton.SizeChanged += (_, _) => FitEffectRows();
        _tabsRow.Paint += (_, e) => PaintOptionsEdge(e.Graphics, _tabsRow, standing: false);
        _effectTabs.TabClicked += (_, effect) => SelectEffect(effect);
        this._preview.EffectStripClicked += (_, click) => this.StripClicked(click);
        _effectTabs.CheckClicked += (_, effect) => ToggleEffect(effect);
        _toolTip.SetToolTip(_effectResetButton, Strings.MainEffectResetTip);
        _toolTip.SetToolTip(_resetButton, Strings.MainResetTip);
        _effectResetButton.Click += (_, _) => ResetSelectedEffect();
        _resetButton.Click += (_, _) => ResetEffects();
        this._toolTip.SetToolTip(this._presetButton, Strings.MainPresetTip);
        this._presetButton.Click += (_, _) =>
        {
            if (this._preview.SelectedImage is { } image)
            {
                this.SavePreset(image, fromHandle: false);
            }
        };
        _zoom.ValueChanged += (_, _) => SetZoom();
        this._zoom.Wheel = this.StepZoom;
        this._zoomFit.Picked += (_, fit) => this.SetZoomFit(fit);
        this._toolTip.SetToolTip(this._motionKind, Strings.MainMotionKindTip);
        this._toolTip.SetToolTip(this._motionCycle, Strings.MainMotionCycleTip);
        this._motionKind.SelectedIndexChanged += (_, _) => this.ChangeMotion(motion => motion.WithKind((MotionKind)this._motionKind.SelectedIndex));
        this._motionCycle.ValueChanged += (_, _) =>
        {
            this._motionCycleLabel.Text = CycleText(-this._motionCycle.Value);
            this.ChangeMotion(motion => motion.WithCycle(TimeSpan.FromSeconds(-this._motionCycle.Value)));
        };
        this._quarterTurns.Picked += (_, degrees) => this.ChangeLook(ImageEffect.Rotate, look => look.WithRotation(degrees));

        this._angle.ValueChanged += (_, _) => this.SetAngle();
        this._crop.Picked += (_, choice) =>
        {
            if (choice.Keep)
            {
                this.KeepCrop();
            }
            else if (choice.Whole)
            {
                this.SetCropWhole();
            }
            else
            {
                this.SetCropRatio(choice.Ratio);
            }
        };

        this._flip.Picked += (_, axis) => this.ChangeLook(ImageEffect.Flip, look => axis == FlipAxis.Horizontal ? look.ToggleFlipX() : look.ToggleFlipY());
        _frames.ValueChanged += (_, _) => ChangeFrames(frames => frames.AtPage(_frames.Value, this.FrameCount));
        _frames.ControlWheel = notches => this.StepFrames(this._frames, notches);
        this._framesField.ValueChanged += (_, _) => this._frames.Value = this._framesField.Value;

        // A bound pushed against the other stops there, one frame of the content at least.
        this._trimFrom.ValueChanged += (_, _) =>
        {
            if (!this._syncingEffects && this._trimFrom.Value > this._trimTo.Value)
            {
                this._trimFrom.Value = this._trimTo.Value;
                return;
            }

            // From brings the starting point back to it, 0 of the played part, rather than carrying it
            // along; To leaves it alone (workfiles/20261008-video-trim.md, Iteration 7).
            this.ChangeFrames(frames => frames.WithTrim(this._trimFrom.Value, this._trimTo.Value, this.FrameCount).AtPage(this._trimFrom.Value, this.FrameCount));
        };
        this._trimTo.ValueChanged += (_, _) =>
        {
            if (!this._syncingEffects && this._trimTo.Value < this._trimFrom.Value)
            {
                this._trimTo.Value = this._trimFrom.Value;
                return;
            }

            this.ChangeFrames(frames => frames.WithTrim(this._trimFrom.Value, this._trimTo.Value, this.FrameCount));
        };
        this._trimFrom.ControlWheel = notches => this.StepFrames(this._trimFrom, notches);
        this._trimTo.ControlWheel = notches => this.StepFrames(this._trimTo, notches);
        this._trimFromField.ValueChanged += (_, _) => this._trimFrom.Value = this._trimFromField.Value;
        this._trimToField.ValueChanged += (_, _) => this._trimTo.Value = this._trimToField.Value;
        _freeze.CheckedChanged += (_, _) => ChangeFrames(frames => frames.WithFrozen(_freeze.Checked));
        this._toolTip.SetToolTip(this._speed, Strings.MainSpeedTip);
        this._speed.ValueChanged += (_, _) => this.ChangeFrames(frames => frames.WithSpeed(this._speed.Value * FramesEffect.SpeedStep));
        foreach (var slider in (TrackBar[])[this._saturation, this._hue, this._brightness, this._contrast])
        {
            slider.ValueChanged += (_, _) => this.SetColors();
        }

        // The kind already shown is picked too: choosing it still turns the blur on.
        this._blurKind.Picked += (_, kind) => this.SetBlurKind(kind);
        this._cutoutMode.Picked += (_, mode) => this.PickCutoutMode(mode);
        this._cutoutGrow.ValueChanged += (_, _) =>
        {
            this._cutoutGrowLabel.Text = GrowText(this._cutoutGrow.Value);
            this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithGrow(this._cutoutGrow.Value / 100.0)));
        };
        this._cutoutSoften.ValueChanged += (_, _) =>
        {
            this._cutoutSoftenLabel.Text = SoftenText(this._cutoutSoften.Value);
            this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithSoften(this._cutoutSoften.Value / 100.0)));
        };
        this._cutoutInvert.CheckedChanged += (_, _) => this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithInvert(this._cutoutInvert.Checked)));
        this._toolTip.SetToolTip(this._cutoutGrow, Strings.MainCutoutGrowTip);
        this._toolTip.SetToolTip(this._cutoutSoften, Strings.MainCutoutSoftenTip);
        this._toolTip.SetToolTip(this._cutoutInvert, Strings.MainCutoutInvertTip);
        this._cutoutTolerance.ValueChanged += (_, _) =>
        {
            this._cutoutToleranceLabel.Text = ToleranceText(this._cutoutTolerance.Value);
            this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithTolerance(this._cutoutTolerance.Value / 100.0)));
        };
        this._cutoutGaps.ValueChanged += (_, _) =>
        {
            this._cutoutGapsLabel.Text = GapsText(this._cutoutGaps.Value);
            this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithCloseGaps(this._cutoutGaps.Value / 100.0)));
        };
        this._cutoutFillHoles.CheckedChanged += (_, _) => this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithFillHoles(this._cutoutFillHoles.Checked)));
        this._toolTip.SetToolTip(this._cutoutTolerance, Strings.MainCutoutToleranceTip);
        this._toolTip.SetToolTip(this._cutoutGaps, Strings.MainCutoutGapsTip);
        this._preview.Cutouts = this._cutouts;
        this._cutouts.Failed += (_, message) => this.ShowStatus(message, error: true);
        this._preview.Upscales = this._upscales;
        this._upscaleModel.Picked += (_, model) => this.ChooseUpscale(setting => setting.WithModel(model));
        this._upscaleStrip.Picked += (_, factor) => this.ChooseUpscale(setting => setting.WithFactor(UpscaleStrip.FactorOf(factor)));
        this._upscaleButton.Click += (_, _) =>
        {
            if (this._preview.SelectedImage is { } image)
            {
                this.ApplyUpscale(image, this.UpscaleChosen(image));
            }
        };
        this._toolTip.SetToolTip(this._upscaleButton, Strings.MainUpscaleButtonTip);
        this._preview.CutoutPicked += (_, pick) => this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithPoint(pick.Point, pick.Add)));
        this._preview.CutoutPickEnded += (_, _) => this._cutoutMode.Armed = false;
        this._cutoutReach.Picked += (_, reach) => this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithReach(reach)));

        // Transparent turns every treatment off; another thumbnail toggles its own.
        this._cutoutBackground.Picked += (_, treatment) => this.ChangeLook(
            ImageEffect.Cutout,
            look => look.WithCutout(look.Cutout!.WithTreatment(treatment, treatment == CutoutBackground.Transparent || !look.Cutout.Has(treatment))));
        foreach (var (treatment, (slider, label)) in this._cutoutAmounts)
        {
            label.MinimumSize = new Size(TextRenderer.MeasureText(AmountText(treatment, 100), label.Font).Width, 0);
            this._toolTip.SetToolTip(slider, treatment switch
            {
                CutoutBackground.Opacity => Strings.MainCutoutAmountOpacityTip,
                CutoutBackground.Color => Strings.MainCutoutAmountColorTip,
                CutoutBackground.Blur => Strings.MainCutoutAmountBlurTip,
                _ => Strings.MainCutoutAmountPixelateTip,
            });
            slider.ValueChanged += (_, _) =>
            {
                label.Text = AmountText(treatment, slider.Value);
                this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithAmount(treatment, slider.Value / 100.0)));
            };
        }

        this._cutoutColor.Describe(this._toolTip, Strings.MainCutoutColorTarget);
        this._cutoutColor.Dialog.Click += (_, _) => this.PickColor(this.CutoutRoute());
        this._cutoutColor.Eyedropper.Click += (_, _) => this.ArmEyedropper(this._cutoutColor, this.CutoutRoute());
        _blurIntensity.ValueChanged += (_, _) => SetBlurIntensity();
        _volume.ValueChanged += (_, _) =>
        {
            _volumeLabel.Text = VolumeText(_volume.Value);
            ChangeLook(ImageEffect.Volume, look => look.WithVolume(look.Volume!.WithLevel(_volume.Value / 100.0)));
        };
        _mute.CheckedChanged += (_, _) => ChangeLook(ImageEffect.Volume, look => look.WithVolume(look.Volume!.WithMuted(_mute.Checked)));
        this._backgroundColor.Describe(this._toolTip, Strings.MainBackgroundColorTarget, Strings.MainBackgroundColorNote);
        _backgroundOpacity.ValueChanged += (_, _) =>
        {
            _backgroundOpacityLabel.Text = OpacityText(_backgroundOpacity.Value);
            ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithOpacity(_backgroundOpacity.Value / 100.0)));
        };
        this._backgroundColor.Dialog.Click += (_, _) => this.PickColor(this.BackgroundRoute());
        this._backgroundColor.Eyedropper.Click += (_, _) => this.ArmEyedropper(this._backgroundColor, this.BackgroundRoute());
        this._toolTip.SetToolTip(this._backgroundEdgeOpacity, Strings.MainBackgroundEdgeOpacityTip);
        this._backgroundEdgeOpacity.ValueChanged += (_, _) =>
        {
            this._backgroundEdgeOpacityLabel.Text = EdgeOpacityText(this._backgroundEdgeOpacity.Value);
            this.ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithEdgeOpacity(this._backgroundEdgeOpacity.Value / 100.0)));
        };
        this._toolTip.SetToolTip(this._backgroundBlend, Strings.MainBackgroundBlendTip);
        this._toolTip.SetToolTip(this._backgroundSoften, Strings.MainBackgroundSoftenTip);
        this._backgroundFill.Picked += (_, mode) => this.ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithMode(mode)));
        this._backgroundBlend.ValueChanged += (_, _) =>
        {
            this._backgroundBlendLabel.Text = BlendText(this._backgroundBlend.Value);
            this.ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithBlend(this._backgroundBlend.Value / 100.0)));
        };
        this._backgroundSoften.CheckedChanged += (_, _) =>
            this.ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithSoften(this._backgroundSoften.Checked)));
        _globalResetButton.SizeChanged += (_, _) => FitEffectRows();
        _globalTabsRow.Paint += (_, e) => PaintOptionsEdge(e.Graphics, _globalTabsRow, standing: true);
        _globalTabs.TabClicked += (_, effect) => SelectGlobalEffect(effect);
        _globalTabs.CheckClicked += (_, effect) => ToggleGlobalEffect(effect);
        _formatStrip.Picked += (_, format) => SetFormat(format);
        this._customWidth.ValueChanged += (_, _) => this.CustomFieldChanged(width: true, committed: true);
        this._customHeight.ValueChanged += (_, _) => this.CustomFieldChanged(width: false, committed: true);
        this._customWidth.TextChanged += (_, _) => this.CustomFieldChanged(width: true, committed: false);
        this._customHeight.TextChanged += (_, _) => this.CustomFieldChanged(width: false, committed: false);
        this._customExact.CheckedChanged += (_, _) => this.CustomExactChanged();
        this._formatAutoFit.Click += (_, _) => this.FitFormat();
        this._toolTip.SetToolTip(this._formatAutoFit, Strings.MainFormatAutoFitTip);
        this.SetCustomFieldTip(this._customWidth, Strings.MainCustomWidthTip);
        this.SetCustomFieldTip(this._customHeight, Strings.MainCustomHeightTip);
        this._toolTip.SetToolTip(
            this._customExact,
            Strings.MainCustomExactTip);
        _toolTip.SetToolTip(_globalEffectResetButton, Strings.MainGlobalEffectResetTip);
        _toolTip.SetToolTip(_globalResetButton, Strings.MainGlobalResetTip);
        _globalEffectResetButton.Click += (_, _) =>
        {
            if (_selectedGlobalEffect is { } effect)
            {
                ResetGlobalEffects(effect);
            }
        };
        _globalResetButton.Click += (_, _) => ResetGlobalEffects();
        _toolTip.SetToolTip(_soundtrackBrowse, Strings.MainSoundtrackBrowseTip);
        _soundtrackBrowse.Click += (_, _) => BrowseSoundtrack();
        _soundtrackVolume.ValueChanged += (_, _) => SetSoundtrackVolume();

        // The soundtrack's part and its loop (workfiles/20261106-video-range.md § Soundtrack Trim).
        this._soundtrackFromField.SetFrameRate(Animation.FramesPerSecond);
        this._soundtrackToField.SetFrameRate(Animation.FramesPerSecond);
        foreach (var control in new Control[] { this._soundtrackFromLabel, this._soundtrackFrom, this._soundtrackToLabel, this._soundtrackTo })
        {
            this._toolTip.SetToolTip(control, Strings.MainSoundtrackTrimTip);
        }

        this._toolTip.SetToolTip(this._soundtrackLoop, Strings.MainSoundtrackLoopTip);
        this._soundtrackFrom.ValueChanged += (_, _) => this.TrimSoundtrack(Animation.FrameTime(this._soundtrackFrom.Value), null);
        this._soundtrackTo.ValueChanged += (_, _) => this.TrimSoundtrack(null, Animation.FrameTime(this._soundtrackTo.Value));
        this._soundtrackFromField.ValueChanged += (_, _) => this.TrimSoundtrack(Animation.FrameTime(this._soundtrackFromField.Value), null);
        this._soundtrackToField.ValueChanged += (_, _) => this.TrimSoundtrack(null, Animation.FrameTime(this._soundtrackToField.Value));
        this._soundtrackLoop.CheckedChanged += (_, _) => this.LoopSoundtrack(this._soundtrackLoop.Checked);
        _toolTip.SetToolTip(_fadeDuration, Strings.MainFadeDurationTip);
        _toolTip.SetToolTip(_fadeSquared, Strings.MainFadeSquaredTip);
        _toolTip.SetToolTip(_fadeLinear, Strings.MainFadeLinearTip);
        _fadeDuration.ValueChanged += (_, _) =>
        {
            _fadeDurationLabel.Text = FadeText(_fadeDuration.Value);
            ChangeFade(fade => fade.WithDuration(TimeSpan.FromSeconds(_fadeDuration.Value / 10.0)));
        };
        _fadeSquared.Click += (_, _) => ChangeFade(fade => fade.WithCurve(FadeCurve.Squared));
        _fadeLinear.Click += (_, _) => ChangeFade(fade => fade.WithCurve(FadeCurve.Linear));
        this._toolTip.SetToolTip(this._seamsDepth, Strings.MainSeamsDepthTip);
        this._seamsDepth.ValueChanged += (_, _) =>
        {
            this._seamsDepthLabel.Text = DepthText(this._seamsDepth.Value);
            this.ChangeSeams(seams => seams.WithDepth(this._seamsDepth.Value / 100.0));
        };
        this._toolTip.SetToolTip(this._cascadePause, Strings.MainCascadePauseTip);
        this._cascadePause.ValueChanged += (_, _) =>
        {
            this._cascadePauseLabel.Text = PauseText(this._cascadePause.Value);
            this.ChangeCascade(cascade => cascade.WithPause(TimeSpan.FromSeconds(this._cascadePause.Value / 10.0)));
        };
        _toolTip.SetToolTip(_bordersStyle, Strings.MainBordersStyleTip);
        this._bordersColor.Describe(this._toolTip, Strings.MainBordersColorTarget, Strings.MainBordersColorNote);
        this._bordersColor.Dialog.Click += (_, _) => this.PickBorderColor();
        this._bordersColor.Eyedropper.Click += (_, _) => this.ArmEyedropper(this._bordersColor, this.BordersRoute());
        _toolTip.SetToolTip(_bordersThickness, Strings.MainBordersThicknessTip);
        _toolTip.SetToolTip(_bordersOuterFrame, Strings.MainBordersOuterFrameTip);
        _bordersStyle.SelectedIndexChanged += (_, _) => ChangeBorders(borders => borders with { Pattern = (BorderPattern)_bordersStyle.SelectedIndex });
        _bordersThickness.ValueChanged += (_, _) =>
        {
            _bordersThicknessLabel.Text = ThicknessText(_bordersThickness.Value);
            ChangeBorders(borders => borders with { Thickness = _bordersThickness.Value / 1000.0 });
        };
        _toolTip.SetToolTip(_bordersOpacity, Strings.MainBordersOpacityTip);
        _bordersOpacity.ValueChanged += (_, _) =>
        {
            _bordersOpacityLabel.Text = OpacityText(_bordersOpacity.Value);
            ChangeBorders(borders => borders with { Opacity = _bordersOpacity.Value / 100.0 });
        };
        this._toolTip.SetToolTip(this._bordersInnerLines, Strings.MainBordersInnerLinesTip);
        this._bordersInnerLines.CheckedChanged += (_, _) => this.ChangeBorders(borders => borders with { InnerLines = this._bordersInnerLines.Checked });
        _bordersOuterFrame.CheckedChanged += (_, _) => ChangeBorders(borders => borders with { OuterFrame = _bordersOuterFrame.Checked });
        _toolTip.SetToolTip(_bordersRounded, Strings.MainBordersRoundedTip);
        _bordersRounded.CheckedChanged += (_, _) => ChangeBorders(borders => borders with { Rounded = _bordersRounded.Checked });
        // A file dropped onto the Global toolbar goes to the effect under the cursor (workfiles/20261107-soundtrack-drop-from-url-zone.md).
        this.WireGlobalDrops(this._globalTabsRow);
        this.WireGlobalDrops(this._globalOptionsRow);
        // Freezing the last playing content turns the export back into an image.
        _preview.SelectedImageChanged += (_, _) => UpdateButtons();
        _preview.ImagesChanged += (_, _) => UpdateButtons();
        _preview.LayoutChanged += (_, _) =>
        {
            _layouts.ActiveLayout = _preview.ActiveLayout;

            // A text may fit its new cell, or no longer: it stops or starts scrolling.
            UpdateButtons();
        };
        _preview.RatioChanged += (_, _) =>
        {
            _layouts.Ratio = _preview.CanvasRatio;
            UpdateButtons();
        };
        this._preview.CanvasResizeStarting += (_, e) => this.StartCanvasResize(e);
        this._preview.CanvasResized += (_, pixels) => this.ResizeCanvas(pixels);
        _layouts.LayoutPicked += (_, layout) => _preview.SetLayout(layout);
        _layouts.MirrorToggled += (_, _) => _preview.SetLayout(_preview.ActiveLayout!.Mirrored());
        _layouts.ActiveLayoutClicked += (_, _) => _preview.ResetCellSizes();
        _layouts.AutoSizeClicked += (_, vertical) => this._preview.AutoSizeCells(vertical);
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        _preview.DragEnter += OnDragEnter;
        _preview.DragOver += OnPreviewDragOver;
        _preview.DragLeave += (_, _) => _preview.ShowDropTarget(null);
        _preview.DragDrop += OnDragDrop;
        _preview.AddImagesClicked += (_, _) => PickFiles();
        _preview.ShowInExplorerClicked += (_, path) => ShowInExplorer(path);
        _preview.SwapDragMoved += (_, point) => _explorer.ShowDropFrame(point is { } at && _explorer.ContainsScreenPoint(at));
        _preview.ReleasedOffGrid += (_, released) =>
        {
            // Onto the search box, it looks for similar images (workfiles/20261027-image-content-analysis.md § Similar Images).
            if (this._explorer.CanFindSimilar && this._explorer.SearchBoxContainsScreenPoint(released.ScreenPoint))
            {
                this.FindSimilar(released.Image);
            }
            else if (_explorer.ContainsScreenPoint(released.ScreenPoint))
            {
                // A cell with effects offers them as a preset; without, its file becomes a favorite, as ever.
                if (LookPreset.HasEffects(released.Image.Look))
                {
                    this.SavePreset(released.Image, fromHandle: true);
                }
                else
                {
                    AddToFavorites(released.Image);
                }
            }
        };
        this._preview.MouseUp += (_, e) => this.ShowCellMenu(e);
        this._findSimilarCell.Click += (_, _) =>
        {
            if (this._cellMenu.Tag is SourceImage image && this._preview.Images.Contains(image))
            {
                this.FindSimilar(image);
            }
        };
        this._copyCell.Click += (_, _) =>
        {
            int cell = this._cellMenuCell;
            this.CopyAlone(() => this._preview.RenderCellAlone(cell), Strings.MainCopyWhatCell);
        };
        this._saveUpscaledCell.Click += (_, _) =>
        {
            if (this._cellMenu.Tag is SourceImage image && this._preview.Images.Contains(image))
            {
                _ = this.SaveUpscaledAsync(image);
            }
        };
        this._saveDownloadedCell.Click += (_, _) =>
        {
            if (this._cellMenu.Tag is SourceImage image && this._preview.Images.Contains(image))
            {
                _ = this.SaveDownloadedAsync(image);
            }
        };
        this._cellMenu.Items.Add(this._copyCell);
        this._cellMenu.Items.Add(this._findSimilarCell);
        this._saveToDefaultCell.Click += (_, _) =>
        {
            if (this._cellMenu.Tag is SourceImage image && this._preview.Images.Contains(image))
            {
                _ = this.SaveDownloadedAsync(image, toDefaultFolder: true);
            }
        };
        this._cellMenu.Items.Add(this._saveDownloadedCell);
        this._cellMenu.Items.Add(this._saveToDefaultCell);
        this._cellMenu.Items.Add(this._saveUpscaledCell);
        UiIcons.Set(this._copyCell, UiIcons.Copy);
        UiIcons.Set(this._saveDownloadedCell, UiIcons.Save);
        UiIcons.Set(this._saveToDefaultCell, UiIcons.SaveToDefault);
        UiIcons.Set(this._saveUpscaledCell, UiIcons.SaveUpscaled);
        UiIcons.Set(this._findSimilarCell, UiIcons.FindSimilar);
        UiIcons.Attach(this._cellMenu);
        _explorer.MessageWhileCollapsed += (_, message) => ShowStatus(message.Text, message.Error);
        this._explorer.SearchEscaped += (_, _) => this._preview.Focus();
        _layouts.DragEnter += OnDragEnter;
        _layouts.DragDrop += OnDragDrop;
        _preview.Borders = ActiveBorders;
        UpdateButtons();
        FitStatusWidth();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Before the images they draw from.
            this.DisposeSurfacePreviews();

            // Before the preview, which disposes the images it shows: the history disposes the others.
            this._history.Dispose();
            this._cutouts.Dispose();
            this._upscales.Dispose();
            this._transportTimer.Dispose();
            this._outputTimer.Dispose();
            this.DisposeMemory();
            _settingsMenu.Dispose();
            this._cellMenu.Dispose();
            _copyMenu.Dispose();
            _saveMenu.Dispose();
            this._trials?.Dispose();
            _toolTip.Dispose();
            _resetButton.Image?.Dispose();
            _effectResetButton.Image?.Dispose();
            _globalResetButton.Image?.Dispose();
            _globalEffectResetButton.Image?.Dispose();
            _effectsLabel.Font.Dispose();
            _globalLabel.Font.Dispose();
            _fadeSquared.Image?.Dispose();
            _fadeLinear.Image?.Dispose();
            _blurIntensityIcon.Image?.Dispose();
            _backgroundOpacityIcon.Image?.Dispose();

            _colorDialog.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// What the window did not wait for, once it has shown: the file explorer's content, then the emoji icons handed out
    /// blank while it was built — each control shows them at its next paint, the split buttons, which keep a list of their
    /// own, given theirs again.
    /// </summary>
    private void FinishStartup(object? sender, EventArgs e)
    {
        Application.Idle -= this.FinishStartup;
        this._explorer.ContentHeld = false;
        if (UiIcon.DrawDeferred() > 0)
        {
            this.UpdateEffectIcons();
            this.Invalidate(invalidateChildren: true);
        }
    }

    /// <summary>The icons are drawn at the monitor's DPI: again when the window moves to another one.</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyExplorerSplitterBounds();
        UpdateEffectIcons();
        FitEffectRows();
    }

    private void UpdateEffectIcons()
    {
        int size = LogicalToDeviceUnits(16);
        Image?[] previous = [_resetButton.Image, _effectResetButton.Image, _globalResetButton.Image, _globalEffectResetButton.Image, _fadeSquared.Image, _fadeLinear.Image, _blurIntensityIcon.Image, _backgroundOpacityIcon.Image,
            this._bordersOpacityIcon.Image, this._cutoutColorOpacityIcon.Image];
        foreach (var effect in Enum.GetValues<ImageEffect>())
        {
            // Emoji first; Crop's drawing kept, no emoji saying it (RULES.md § Icons) — the effects strip's icons too.
            _effectTabs.SetIcon(effect, UiIcons.Effect(effect).Copy(size));
        }

        // Its icon with a gap after it: a button lays its image and its text side by side, touching.
        using (var icon = UiIcons.Upscale.Copy(size))
        {
            var spaced = new Bitmap(size + this.LogicalToDeviceUnits(6), size);
            using (var g = Graphics.FromImage(spaced))
            {
                g.DrawImage(icon, 0, 0, size, size);
            }

            var previousIcon = this._upscaleButton.Image;
            this._upscaleButton.Image = spaced;
            previousIcon?.Dispose();
        }

        _globalTabs.SetIcon(GlobalEffect.Format, EffectIcons.Format(size));
        _globalTabs.SetIcon(GlobalEffect.Soundtrack, UiIcons.Soundtrack.Copy(size));
        _globalTabs.SetIcon(GlobalEffect.Fade, EffectIcons.Fade(size));
        _globalTabs.SetIcon(GlobalEffect.Borders, EffectIcons.Borders(size));
        this._globalTabs.SetIcon(GlobalEffect.Seams, EffectIcons.Seams(size));
        this._globalTabs.SetIcon(GlobalEffect.GridBackground, UiIcons.GridBackground.Copy(size));
        this._globalTabs.SetIcon(GlobalEffect.Cascade, UiIcons.Cascade.Copy(size));
        this._globalTabs.SetIcon(GlobalEffect.Layers, UiIcons.Layers.Copy(size));
        this._globalTabs.SetIcon(GlobalEffect.Surfaces, UiIcons.Surfaces.Copy(size));
        this.UpdateLayerIcons(size);
        this.UpdateSurfaceIcons(size);
        _resetButton.Image = UiIcons.Reset.Copy(size);
        _effectResetButton.Image = UiIcons.Reset.Copy(size);
        _globalResetButton.Image = UiIcons.Reset.Copy(size);
        _globalEffectResetButton.Image = UiIcons.Reset.Copy(size);
        this.UpdateOpenFolderLinkIcon(size);
        foreach (var (button, icon) in new (ButtonBase, UiIcon)[]
        {
            (this._presetButton, UiIcons.Preset), (this._clearButton, UiIcons.ClearAll), (this._settingsButton, UiIcons.Settings),
            (this._copyLastButton, UiIcons.LastVideo), (this._soundtrackBrowse, UiIcons.OpenFolder),
            (this._fitToSoundtrack, UiIcons.FitToSoundtrack), (this._rangeAuto, UiIcons.RangeAuto), (this._memoryReadout, UiIcons.Memory),
            (this._formatAutoFit, UiIcons.FormatAutoFit),
        })
        {
            UiIcons.SetImage(button, icon, size);
        }

        using (var copy = UiIcons.Copy.Copy(size))
        {
            this._copyButton.SetIcon(copy);
        }

        using (var save = UiIcons.Save.Copy(size))
        {
            this._saveButton.SetIcon(save);
        }

        this._playIconSize = 0;
        this.UpdatePlayButton();
        _fadeSquared.Image = EffectIcons.Curve(size, FadeCurve.Squared);
        _fadeLinear.Image = EffectIcons.Curve(size, FadeCurve.Linear);
        _blurIntensityIcon.Image = EffectIcons.Intensity(size);
        _blurIntensityIcon.Size = new Size(size, size);
        _backgroundOpacityIcon.Image = EffectIcons.Opacity(size);
        _backgroundOpacityIcon.Size = new Size(size, size);
        foreach (var icon in new[] { this._bordersOpacityIcon, this._cutoutColorOpacityIcon })
        {
            icon.Image = EffectIcons.Opacity(size);
            icon.Size = new Size(size, size);
        }

        using (var eyedropper = EffectIcons.Eyedropper(size))
        {
            foreach (var button in new[] { this._backgroundColor, this._bordersColor, this._cutoutColor })
            {
                button.SetIcon(eyedropper);
            }

            this.UpdateFillIcons(size, eyedropper);
        }

        foreach (var image in previous)
        {
            image?.Dispose();
        }

        UpdateBorderColorSwatch();
        this.UpdateOcrArrowColorSwatch();
        if (this._backgroundSwatchColor is { } backgroundSwatch)
        {
            this.SetSwatch(this._backgroundColor.Dialog, backgroundSwatch);
        }

        if (this._cutoutSwatchColor is { } cutoutSwatch)
        {
            this.SetSwatch(this._cutoutColor.Dialog, cutoutSwatch);
        }
    }

    /// <summary>The Borders' Color… button shows the borders' color as a swatch, drawn at the monitor's DPI.</summary>
    private void UpdateBorderColorSwatch()
    {
        this._bordersSwatchColor = this._borders.Color;
        this.SetSwatch(this._bordersColor.Dialog, this._borders.Color);
    }

    /// <summary>The ⚙ menu's Arrow color item shows the OCR arrow's color as a swatch, drawn at the monitor's DPI.</summary>
    private void UpdateOcrArrowColorSwatch() => this.SetSwatch(this._ocrArrowColor, this._explorer.ArrowStyle.Color);

    /// <summary>A menu item's image becomes the swatch of <paramref name="color"/>; the one it replaces is disposed.</summary>
    private void SetSwatch(ToolStripMenuItem item, Color color)
    {
        var previous = item.Image;
        item.Image = this.Swatch(color);
        previous?.Dispose();
    }

    /// <summary>A button's image becomes the swatch of <paramref name="color"/>; the one it replaces is disposed.</summary>
    private void SetSwatch(ButtonBase button, Color color)
    {
        var previous = button.Image;
        button.Image = this.Swatch(color);
        previous?.Dispose();
    }

    /// <summary>
    /// The swatch of <paramref name="color"/> in the Windows 11 style every mini-app shares (shared RULES.md § Colour
    /// Items): a rounded square, opaque, outlined, antialiased, at the monitor's DPI.
    /// </summary>
    private Bitmap Swatch(Color color)
    {
        int size = this.LogicalToDeviceUnits(16);
        var corner = new Size(this.LogicalToDeviceUnits(6), this.LogicalToDeviceUnits(6));
        var swatch = new Bitmap(size, size);
        using (var g = Graphics.FromImage(swatch))
        using (var fill = new SolidBrush(Color.FromArgb(255, color)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, size - 1, size - 1);
            g.FillRoundedRectangle(fill, bounds, corner);
            g.DrawRoundedRectangle(SystemPens.ControlDark, bounds, corner);
        }

        return swatch;
    }

    /// <summary>
    /// The tabs as tall as the Reset beside them; each options row as tall as its tallest options, so
    /// nothing beyond it moves when another tab is selected — the cell effects' and the global effects'.
    /// </summary>
    private void FitEffectRows()
    {
        _effectTabs.Size = new Size(_effectTabs.GetPreferredSize(Size.Empty).Width, _resetButton.GetPreferredSize(Size.Empty).Height);
        // Below the options, the room of the scrollbar a tab laid out as feature lines shows while wider than the
        // window, kept in every tab so nothing moves (RULES.md § Options Toolbar › Feature Lines).
        int room = FeatureLinesPanel.ScrollRoom(this.DeviceDpi);
        int options = _options.Values.Max(row => row.GetPreferredSize(Size.Empty).Height) + room;
        int reset = _effectResetButton.GetPreferredSize(Size.Empty).Height + _effectResetButton.Margin.Vertical;
        _optionsRow.Height = Math.Max(options, reset) + _optionsRow.Padding.Vertical;
        _globalTabs.Size = new Size(_globalTabs.GetPreferredSize(Size.Empty).Width, _globalResetButton.GetPreferredSize(Size.Empty).Height);
        int globalOptions = _globalOptions.Values.Max(row => row.GetPreferredSize(Size.Empty).Height) + room;
        int globalReset = _globalEffectResetButton.GetPreferredSize(Size.Empty).Height + _globalEffectResetButton.Margin.Vertical;
        _globalOptionsRow.Height = Math.Max(globalOptions, globalReset) + _globalOptionsRow.Padding.Vertical;
    }

    /// <summary>
    /// The edge of the options row across a tabs row: along its top when the tabs hang from the row
    /// above, along its bottom when they stand on the row below; the tabs open it at the selected one.
    /// </summary>
    private static void PaintOptionsEdge(Graphics g, Control tabsRow, bool standing)
    {
        using var border = new Pen(SystemColors.ControlDark);
        int y = standing ? tabsRow.Height - 1 : 0;
        g.DrawLine(border, 0, y, tabsRow.Width, y);
    }

    /// <summary>
    /// The window opens at the size it had at its last use, else at its default size made taller by
    /// the global effects' tabs row, so the preview keeps the size it had when the global effects
    /// sat in a single row; either way within the working area of its screen — the monitor it was last
    /// used on, else the primary one — and centered on it, wherever the mouse is.
    /// </summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _opened = true;

        var area = this._startScreen.WorkingArea;
        int height = _sizeRemembered ? Height : Height + _globalTabsRow.Height;
        Size = new Size(
            Math.Max(MinimumSize.Width, Math.Min(Width, area.Width)),
            Math.Max(MinimumSize.Height, Math.Min(height, area.Height)));

        // By hand: CenterToScreen centers on the screen under the mouse.
        this.Location = new Point(
            Math.Max(area.Left, area.Left + (area.Width - this.Width) / 2),
            Math.Max(area.Top, area.Top + (area.Height - this.Height) / 2));
    }

    /// <summary>
    /// Files a later launch of the exe handed over: loaded like a drop — refused while exporting — or, the window
    /// not shown yet, with the startup files.
    /// </summary>
    public async void AddLaunchFiles(string[] paths)
    {
        if (paths.Length == 0)
        {
            return;
        }

        if (!this._shown)
        {
            this._launchFiles.AddRange(paths);
            return;
        }

        await this.AddFilesAsync(paths);
    }

    /// <summary>Closes the window for real, instead of hiding it; the tray's Quit.</summary>
    public void CloseForGood()
    {
        _closingForGood = true;
        Close();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = Task.Run(CleanTempVideos);

        // The file explorer's content and the emoji icons the cache did not hold, once the window has painted — the first
        // idle moment, every pending paint done (workfiles/20261105-initial-load-speed.md § C).
        Application.Idle += this.FinishStartup;

        // Copy and Save start disabled, so the slider would take the focus and move with unaimed keys or wheel.
        _preview.Focus();

        // The cached index first, then the folder rescanned in the background: the window is up already.
        _explorer.Start(AppSettings.ExplorerFolder);
        this._explorer.SecondarySourceEntries = AppSettings.SecondarySources;

        // Files dropped on the .exe icon; loaded once the window is visible so startup stays fast.
        string[] files = [.. _startupFiles, .. this._launchFiles];
        this._launchFiles.Clear();
        this._shown = true;
        if (files.Length > 0)
        {
            await AddFilesAsync(files);
        }

        this._history.Start();
        this.ShowComponentsStatus();
        _ = this.ShowOrphanIndexesAsync();

        // The emoji fonts offered at the first launch — by the normal instance only, a --new-instance offering nothing of
        // its own accord —, never again once declined (workfiles/20261102-emoji-fonts.md § Shipped Fonts).
        if (this._savesWindowSize && !EmojiFonts.AnyPresent && !AppSettings.EmojiFontsDeclined)
        {
            this.OfferEmojiFontsAtLaunch();
        }
    }

    /// <summary>
    /// Hidden in the tray, the preview stops playing; shown again, it plays from the start. The shortcuts window,
    /// which would stay on screen without it, closes.
    /// </summary>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _preview.WindowVisibleChanged();
        if (!this.Visible)
        {
            this._shortcutsWindow?.Close();
            this.ReleaseWhileHidden();
        }
    }

    /// <summary>Minimised, the window gives back what it draws again, as when hidden in the tray.</summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (this.WindowState == FormWindowState.Minimized)
        {
            this.ReleaseWhileHidden();
        }
    }

    /// <summary>
    /// F1 and the ⚙ menu: the shortcuts window, modeless and owned by this one; already open, it comes back to the
    /// front (workfiles/20261029-shortcuts-list.md § Shortcuts Window).
    /// </summary>
    private void ShowShortcuts()
    {
        if (this._shortcutsWindow is { IsDisposed: false } open)
        {
            open.Activate();
            return;
        }

        this._shortcutsWindow = new ShortcutsWindow(ShortcutList.Load());
        this._shortcutsWindow.FormClosed += (_, _) => this._shortcutsWindow = null;
        this._shortcutsWindow.Show(this);
    }

    /// <summary>
    /// Alt released after turning the wheel over the grid with it held was a modifier, not the menu key:
    /// the menu mode its release would start is swallowed (RULES.md § Resizable Zones). The mouse's Back / Forward
    /// buttons — and a keyboard's Back / Forward keys —, which Windows sends up to this window from any control as
    /// app commands, walk the file explorer's history (workfiles/20261120-explorer-back-navigation.md).
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_KEYMENU = 0xF100;
        const int WM_APPCOMMAND = 0x0319;
        const int APPCOMMAND_BROWSER_BACKWARD = 1;
        const int APPCOMMAND_BROWSER_FORWARD = 2;
        if (m.Msg == WM_APPCOMMAND && (int)(((long)m.LParam >> 16) & 0x0FFF) is var command
            && command is APPCOMMAND_BROWSER_BACKWARD or APPCOMMAND_BROWSER_FORWARD)
        {
            if (command == APPCOMMAND_BROWSER_BACKWARD)
            {
                this._explorer.GoBack();
            }
            else
            {
                this._explorer.GoForward();
            }

            m.Result = 1;
            return;
        }

        if (m.Msg == WM_SYSCOMMAND && ((int)(long)m.WParam & 0xFFF0) == SC_KEYMENU && m.LParam == IntPtr.Zero
            && this._preview.TakeAltWheel())
        {
            return;
        }

        base.WndProc(ref m);
    }

    /// <summary>
    /// The ×, Alt+F4 and the taskbar's Close window only hide it: the app keeps running in the tray,
    /// grid unchanged. A real close (Quit, logoff, shutdown) during an export cancels it first; the
    /// window closes once it has stopped. Either way, its size and monitor are remembered first.
    /// </summary>
    /// <summary>The window left — Alt+Tab, another app clicked: an armed eyedropper is cancelled.</summary>
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        this._preview.CancelEyedropper();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        this.SaveWindowPlacement();

        if (e.CloseReason == CloseReason.UserClosing && !_closingForGood)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        // Quit while components install: asked first, the app staying up on No (workfiles/20261102-component-update-verification.md).
        if (e.CloseReason == CloseReason.UserClosing && this._componentsWindow is { IsDisposed: false } components && !components.ConfirmCancel())
        {
            e.Cancel = true;
            _closingForGood = false;
            return;
        }

        if (_export is not null)
        {
            e.Cancel = true;
            _closeAfterExport = true;
            _export.Cancel();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // F1 means nothing to a text field: the shortcuts window opens wherever the focus is.
        if (keyData == Keys.F1)
        {
            this.ShowShortcuts();
            return true;
        }

        // A tab's access key selects it wherever the focus is, a text field included: Alt + a letter types nothing there.
        if (this.SelectTabByKey(keyData))
        {
            return true;
        }

        // Typed in the file explorer's search box, or in a Frames field, these keys edit its text, not the grid.
        if ((_explorer.IsEditingText || this.IsEditingFrameField || this._layerText.Focused || this.IsEditingCustomField || ValueField.IsEditing) && keyData is (Keys.Control | Keys.V) or (Keys.Control | Keys.C) or Keys.Delete or Keys.Escape
            or (Keys.Control | Keys.Z) or (Keys.Control | Keys.Y) or (Keys.Control | Keys.Shift | Keys.Z))
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // The explorer's tiles focused, Ctrl+C copies the selected tile's file, never the grid
        // (see workfiles/20261008-explorer-tile-copy-menu.md).
        if (keyData == (Keys.Control | Keys.C) && this._explorer.TilesFocused)
        {
            this._explorer.CopySelected();
            return true;
        }

        // The preview focused, the arrows move the selected image within its cell, whatever tab is selected;
        // any other focused control keeps them (see workfiles/20261006-keyboard-image-move.md).
        // Ctrl + Shift jumps to the next stop instead.
        if (this._preview.Focused && !this.IsExporting && ArrowDirection(keyData) is { } direction
            && ((keyData & (Keys.Control | Keys.Shift)) == (Keys.Control | Keys.Shift)
                ? this._preview.JumpSelected(direction)
                : this._preview.PanSelected(direction * ((keyData & Keys.Control) != 0 ? ArrowControlStep : ArrowStep))))
        {
            return true;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.Z:
                this.StepHistory(undo: true);
                return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                this.StepHistory(undo: false);
                return true;
            case Keys.Control | Keys.V:
                Paste();
                return true;
            case Keys.Control | Keys.C:
                this.CopySelectionOrGrid();
                return true;
            case Keys.Control | Keys.Shift | Keys.C:
                CopyToClipboard();
                return true;
            case Keys.Control | Keys.S:
                Save();
                return true;
            case Keys.Control | Keys.N:
                // The Clear all button, its own guards included; ignored while a gesture runs, like undo.
                if (!this._preview.InGesture && MouseButtons == MouseButtons.None)
                {
                    this.ClearAll();
                }

                return true;
            case Keys.Control | Keys.R when !this.IsExporting:
                this.TurnQuarter(1);
                return true;
            case Keys.Control | Keys.Shift | Keys.R when !this.IsExporting:
                this.TurnQuarter(-1);
                return true;
            case Keys.Control | Keys.F when this._explorer.IsEditingText || this.FocusedControl() is not TextBoxBase:
                this._explorer.FocusSearch(1);
                return true;
            case Keys.Control | Keys.Shift | Keys.F when this._explorer.IsEditingText || this.FocusedControl() is not TextBoxBase:
                this._explorer.FocusSearch(-1);
                return true;
            // The URL zone's field, under Ctrl+F's guard (workfiles/20261107-content-download-improvements.md § Ctrl+L).
            case Keys.Control | Keys.L when this._explorer.IsEditingText || this.FocusedControl() is not TextBoxBase:
                this._explorer.FocusUrl();
                return true;
            // The file explorer's history, anywhere but in a text field of the grid's options (workfiles/20261120-explorer-back-navigation.md).
            case Keys.Alt | Keys.Left when this._explorer.IsEditingText || this.FocusedControl() is not TextBoxBase:
                this._explorer.GoBack();
                return true;
            case Keys.Alt | Keys.Right when this._explorer.IsEditingText || this.FocusedControl() is not TextBoxBase:
                this._explorer.GoForward();
                return true;
            // Play / Pause over every control but a text field — a focused button included, so Space never
            // runs a Copy or a Save again; the transport disabled (no length, an export running), it does nothing.
            case Keys.Space when this._timeline.Enabled && !this._explorer.IsEditingText && !this.IsEditingFrameField && this.FocusedControl() is not TextBoxBase:
                this.TogglePlayback();
                return true;
            // A layer's edit view closes first; then the selected layer: the two selections are exclusive (workfiles/20261029-layers.md).
            case Keys.Escape when this._preview.CutoutPickArmed:
                this._preview.CancelCutoutPick();
                return true;
            case Keys.Escape when this._preview.EditingLayer:
                this._preview.EndLayerEdit();
                return true;
            case Keys.Delete when this._preview.HasLayerSelection && !IsExporting:
                this._preview.RemoveSelectedLayer();
                return true;
            case Keys.Delete when _preview.HasSelection && !IsExporting:
                _preview.RemoveSelected();
                return true;
            case Keys.Escape when _preview.HasSelection || this._preview.HasLayerSelection:
                _preview.ClearSelection();
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>
    /// Ctrl+R / Ctrl+Shift+R: the hovered cell's image, else the selected one's, turned onto the next
    /// quarter turn clockwise (<paramref name="direction"/> positive) or counter-clockwise — +37° to 90°, or
    /// to 0° — that cell selected and the Rotate tab with it; the effect is turned on from its kept settings,
    /// and the fine angle goes back to 0°, like the quarter-turn thumbnails (see
    /// workfiles/20260930-rotation-ctrl-r.md, workfiles/20260926-rotation-slider.md).
    /// </summary>
    private void TurnQuarter(int direction)
    {
        if (!this._preview.SelectUnderPointer())
        {
            return;
        }

        this.SelectEffect(ImageEffect.Rotate);
        this.ChangeLook(ImageEffect.Rotate, look => look.WithRotation(look.NextQuarterTurn(direction)));
    }

    /// <summary>
    /// The control holding the focus, down through the nested containers: Ctrl+F leaves a text field
    /// other than the explorer's search box to itself.
    /// </summary>
    private Control? FocusedControl()
    {
        Control? control = this.ActiveControl;
        while (control is ContainerControl { ActiveControl: { } inner })
        {
            control = inner;
        }

        return control;
    }

    /// <summary>
    /// The direction of an arrow key, a unit step, Ctrl and Shift held or not; <c>null</c> for any other key.
    /// </summary>
    private static Size? ArrowDirection(Keys keyData) => (keyData & ~(Keys.Control | Keys.Shift)) switch
    {
        Keys.Left => new Size(-1, 0),
        Keys.Right => new Size(1, 0),
        Keys.Up => new Size(0, -1),
        Keys.Down => new Size(0, 1),
        _ => null,
    };

    private static void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data is { } data && (data.GetDataPresent(DataFormats.FileDrop) || TextData.IsIn(data))
            ? DragDropEffects.Copy
            : DragDropEffects.None;

        // WinForms hands the drag to the shell helper only when a drop image type is set, and the
        // following DragOver events keep it: that is what keeps Explorer's thumbnail over the window.
        if (e.Effect == DragDropEffects.Copy)
        {
            e.DropImageType = DropImageType.Copy;
        }
    }

    private void OnPreviewDragOver(object? sender, DragEventArgs e)
    {
        if (e.Effect != DragDropEffects.None && !IsExporting && !this._preview.EditingLayer)
        {
            _preview.ShowDropTarget(_preview.PointToClient(new Point(e.X, e.Y)));
        }
    }

    private async void OnDragDrop(object? sender, DragEventArgs e)
    {
        _preview.ShowDropTarget(null);

        // In a layer's edit view, the grid's cells are not shown: a drop is added like a paste.
        bool editing = this._preview.EditingLayer;
        this._preview.EndLayerEdit();

        // Onto a cell: replaces it. Onto the drop zone or elsewhere in the window: added like a paste.
        int target = sender == _preview && !editing ? DropCell(e) : -1;
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
        {
            await AddFilesAsync(paths, target, FileExplorerPanel.PresetLookOf(e.Data));
        }
        else if (e.Data is not null && TextData.TryGet(e.Data) is { } text)
        {
            await AddTextAsync(text, target, Strings.MainStatusDroppedTextEmpty, dropped: true);
        }
    }

    /// <summary>
    /// A cell's image dropped by its ✥ handle onto the file explorer: its file becomes a favorite. An
    /// image without one is saved first into favorites-from-pasted — a pasted image as a PNG, a text in
    /// the form it arrived — and adopts that file (see workfiles/20260930-favorites-drag-drop.md).
    /// </summary>
    private void AddToFavorites(SourceImage image)
    {
        if (this.FileOf(image, Strings.MainRefusedFavorite) is { } path)
        {
            this._explorer.AddFavorites([path]);
        }
    }

    /// <summary>
    /// The image's file, for a favorite or an effect preset: an image without one is saved first into
    /// favorites-from-pasted and adopts that file. Null, the status line saying why after
    /// <paramref name="refused"/>, when it cannot be saved.
    /// </summary>
    private string? FileOf(SourceImage image, string refused)
    {
        if (image.FilePath is null)
        {
            string? saved;
            try
            {
                saved = image.TextOrigin is { } text ? PastedFavorites.SaveText(text.Content, text.Extension)
                    : image.Pages is null ? PastedFavorites.SaveImage(image.Bitmap)
                    : null;
            }
            catch (Exception ex) when (FileIndex.IsFileError(ex) || ex is ExternalException)
            {
                _explorer.Report(Texts.Format(Strings.MainRefusedImageNotSaved, refused, ex.Message), error: true);
                return null;
            }

            if (saved is null)
            {
                _explorer.Report(Texts.Format(Strings.MainRefusedImageNoFile, refused), error: true);
                return null;
            }

            image.AdoptFile(saved);
            _preview.RefreshSourceName();
        }

        return image.FilePath;
    }

    /// <summary>
    /// The effects of <paramref name="image"/>'s cell saved as an effect preset of its file, described in
    /// the preset dialog — from the effects toolbar's ★ Preset… button, or from the ✥ handle released over
    /// the file explorer (<paramref name="fromHandle"/>), whose <b>File only</b> makes a plain favorite.
    /// See workfiles/20261026-effect-preset-favorites.md § Creating a Preset.
    /// </summary>
    private void SavePreset(SourceImage image, bool fromHandle)
    {
        var look = image.Look;
        string name = image.FilePath is { } file ? Path.GetFileName(file)
            : image.TextOrigin is not null ? Strings.MainPresetNamePastedText
            : Strings.MainPresetNamePastedImage;
        using var dialog = new EffectPresetDialog(name, LookPreset.Describe(look), "", fromHandle ? EffectPresetDialog.Purpose.SaveOrFileOnly : EffectPresetDialog.Purpose.Save);
        var answer = dialog.ShowDialog(this);
        if (answer == DialogResult.Ignore)
        {
            this.AddToFavorites(image);
        }
        else if (answer == DialogResult.OK && this.FileOf(image, Strings.MainRefusedPreset) is { } path)
        {
            this._explorer.AddPreset(path, look, dialog.Description);
        }
    }

    private int DropCell(DragEventArgs e) => _preview.CellAt(_preview.PointToClient(new Point(e.X, e.Y)));

    /// <summary>Files chosen from the picker (drop zone or empty canvas) are added like a drop onto the drop zone.</summary>
    private async void PickFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Strings.MainPickerAddImages,
            Multiselect = true,
            Filter = PickerFilter(),
            InitialDirectory = ExistingFolder(AppSettings.AddFolder) ?? "",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            RememberFolder(AppSettings.SaveAddFolder, dialog.FileName, Strings.MainPickerAddImages);
            await AddFilesAsync(dialog.FileNames);
        }
    }

    private static string Patterns(IEnumerable<string> extensions) => string.Join(";", extensions.Select(e => $"*.{e}"));

    /// <summary>
    /// Every supported type at once, then one filter per type, then all files. Videos mirror
    /// <see cref="VideoFrames"/>; text is detected by content, so only its common extensions are listed.
    /// </summary>
    private static string PickerFilter()
    {
        (string Name, string[] Extensions)[] types =
        [
            (Strings.MainPickerImages, new[] { "png", "jpg", "jpeg", "bmp", "gif", "tif", "tiff", "webp" }),
            (Strings.MainPickerVideos, SoundtrackFile.VideoExtensions),
            ("PDF", new[] { "pdf" }),
            (Strings.MainPickerText, new[] { "txt", "md", "log", "csv", "json", "xml" }),
        ];

        return string.Join(
            "|",
            types.Select(t => $"{t.Name}|{Patterns(t.Extensions)}")
                .Prepend($"{Strings.MainPickerSupportedFiles}|{Patterns(types.SelectMany(t => t.Extensions))}")
                .Append($"{Strings.MainPickerAllFiles}|*.*"));
    }

    private async void Paste()
    {
        if (RefuseWhileExporting())
        {
            return;
        }

        string nothing = Strings.MainStatusNothingToPaste;
        string[]? files = null;
        TextData? text = null;
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                files = Clipboard.GetFileDropList().Cast<string>().ToArray();
            }
            else if (ClipboardImage.Get() is { } image)
            {
                // An image wins over the text that may come with it: Excel cells paste as a picture.
                using (image)
                {
                    _preview.Add([ImageLoader.FromImage(image)]);
                }

                return;
            }
            else if (Clipboard.GetDataObject() is { } data)
            {
                text = TextData.TryGet(data);
            }
        }
        catch (ExternalException ex)
        {
            ShowStatus(Texts.Format(Strings.MainStatusPasteFailed, ex.Message), error: true);
            return;
        }

        if (text is not null)
        {
            await this.AddTextAsync(text, -1, nothing, dropped: false);
        }
        else if (files is null)
        {
            this.ShowStatus(nothing);
        }
        else
        {
            await AddFilesAsync(files);
        }
    }

    /// <summary>
    /// Adds a text as an image rendered like a text file, placed like a file: into the target cell,
    /// else a free slot, else by the replace rule. Parsed and laid out off the UI thread.
    /// <paramref name="dropped"/> tells a dropped text from a pasted one, the name the preview gives it.
    /// </summary>
    private async Task AddTextAsync(TextData text, int targetCell, string blankMessage, bool dropped)
    {
        if (RefuseWhileExporting())
        {
            return;
        }

        var (image, length) = await Task.Run(() =>
        {
            var parsed = text.Parse();
            if (parsed is not { Text: var styled, Origin: var origin } || styled.Text.Length > StyledText.MaxLength)
            {
                return ((SourceImage?)null, parsed?.Text.Text.Length ?? 0);
            }

            var loaded = ImageLoader.FromText(styled);
            loaded?.TextOrigin = origin;
            return (loaded, styled.Text.Length);
        });

        if (length > StyledText.MaxLength)
        {
            ShowStatus(Texts.Format(Strings.MainStatusTextTooLong, length, StyledText.MaxLength));
        }
        else if (image is null)
        {
            ShowStatus(blankMessage);
        }
        else
        {
            image.Dropped = dropped;
            _preview.Add([image], targetCell);
        }
    }

    /// <summary>
    /// Loads files in the given order, off the UI thread, and only as many as can be placed:
    /// the target cell, the free slots, and one excess file for the replace rule. With
    /// <paramref name="look"/> — an effect preset's — they arrive with its effects.
    /// </summary>
    private async Task AddFilesAsync(string[] paths, int targetCell = -1, ImageLook? look = null)
    {
        if (RefuseWhileExporting())
        {
            return;
        }

        int wanted = (targetCell >= 0 ? 1 : 0) + _preview.FreeSlots + 1;
        var (images, skipped, notLoaded) = await Task.Run(() =>
        {
            var loaded = new List<SourceImage>();
            int unreadable = 0, attempted = 0;
            foreach (var path in paths)
            {
                if (loaded.Count == wanted)
                {
                    break;
                }

                attempted++;
                if (ImageLoader.TryLoadFile(path) is { } image)
                {
                    loaded.Add(image);
                }
                else
                {
                    unreadable++;
                }
            }

            return (loaded, unreadable, paths.Length - attempted);
        });
        if (look is not null)
        {
            foreach (var image in images)
            {
                image.Look = look;
            }
        }

        int ignored = notLoaded + _preview.Add(images, targetCell);

        var messages = new List<string>();
        if (skipped > 0)
        {
            messages.Add(Texts.Format(Strings.MainStatusFilesSkipped, Files(skipped)));
        }

        if (ignored > 0)
        {
            messages.Add(Texts.Format(Strings.MainStatusFilesIgnored, Files(ignored), GridLayout.MaxImages));
        }

        if (messages.Count > 0)
        {
            ShowStatus(string.Join(" · ", messages) + ".");
        }
    }

    /// <summary>Everything the user composes, as it stands: what a step of the undo history holds.</summary>
    private GridState CaptureState() => new(
        [.. this._preview.Images.Select(i => new CellState(i, i.Look))],
        this._preview.ActiveLayout,
        this._preview.Format,
        this._preview.Custom,
        new GlobalState(
            this._soundtrack,
            this._soundtrackOn,
            this._soundtrackLevel,
            this._fade,
            this._fadeOn,
            this._borders with { Color = Color.Empty },
            this._bordersOn,
            this._seams,
            this._seamsOn,
            this._cascade,
            this._cascadeOn,
            this._preview.Layers,
            this._layersOn,
            this._gridBackground,
            this._gridBackgroundOn,
            this._range,
            this._keepRangeOn),
        this._explorer.PeopleState,
        this.CaptureDeck());

    /// <summary>
    /// Ctrl+Z (<paramref name="undo"/>) or Ctrl+Y / Ctrl+Shift+Z: the grid one step back or forward, the
    /// status line naming what changed and how many steps remain that way. Locked while exporting, and
    /// while a gesture runs.
    /// </summary>
    private void StepHistory(bool undo)
    {
        if (!this._history.Started || this.IsExporting || this._preview.InGesture || MouseButtons != MouseButtons.None)
        {
            return;
        }

        if ((undo ? this._history.Undo() : this._history.Redo()) is not { } step)
        {
            this.ShowStatus(undo ? Strings.MainStatusNothingToUndo : Strings.MainStatusNothingToRedo);
            return;
        }

        this.RestoreState(step.From, step.To);

        // An undo names the action it takes back: the one that led from the restored state to the one left.
        string action = undo ? GridHistory.Describe(step.To, step.From) : GridHistory.Describe(step.From, step.To);
        int left = undo ? this._history.UndoCount : this._history.RedoCount;
        string remaining = left == 0 ? Strings.MainStatusNothingMore : Texts.Format(Strings.MainStatusMore, left);
        this.ShowStatus(Texts.Format(undo ? Strings.MainStatusUndone : Strings.MainStatusRedone, action, remaining));
    }

    /// <summary>
    /// Puts back <paramref name="to"/>, the state <paramref name="from"/> stood for: the global effects —
    /// the borders' color among them —, then the cells, the layout and the format.
    /// </summary>
    private void RestoreState(GridState from, GridState to)
    {
        this._restoringState = true;
        try
        {
            this.RestoreStateAs(from, to);
        }
        finally
        {
            this._restoringState = false;
        }

        this.UpdateButtons();
    }

    /// <summary>The body of <see cref="RestoreState"/>, the range's reset held off meanwhile.</summary>
    private void RestoreStateAs(GridState from, GridState to)
    {
        var global = to.Global;
        this.RestoreDeck(to.Deck);
        this._range = global.Range;
        this._keepRangeOn = global.KeepRange;
        this._soundtrack = global.Soundtrack;
        this._soundtrackOn = global.SoundtrackOn;
        this._soundtrackLevel = global.SoundtrackLevel;
        this._fade = global.Fade;
        this._fadeOn = global.FadeOn;
        this._borders = global.Borders;
        this._bordersOn = global.BordersOn;
        this._seams = global.Seams;
        this._seamsOn = global.SeamsOn;
        this._cascade = global.Cascade;
        this._cascadeOn = global.CascadeOn;
        var goneBackgroundImage = this._gridBackground.Image?.Image;
        this._gridBackground = global.GridBackground;
        this._gridBackgroundOn = global.GridBackgroundOn;

        // The sound first: a grid starting over then starts the soundtrack restored from its beginning.
        this._preview.Soundtrack = this.ActiveSoundtrack;
        this._preview.Fade = this.ActiveFade;
        this._preview.Cascade = this.ActiveCascade;
        this._preview.Surfaces = this.CurrentPlan;
        this._preview.Restore(to.Cells, to.Layout, to.Format, to.Custom, RestoredSelection(from.SurfaceAt(to.Deck.Active).Cells, to, this._preview.SelectedImage));

        // After the format, which tells whether the Twitter corners apply.
        this._preview.Borders = this.ActiveBorders;
        this._preview.Seams = this.ActiveSeams;

        // The cells' looks came back with their Background as the Grid background had them.
        this._preview.GridBackground = this.ActiveGridBackground;
        this._preview.BackgroundsForcedOff = this._gridBackgroundOn;
        this.ReleaseGoneBackgroundImage(goneBackgroundImage);

        // The layers as they stood, the selected one kept while it still stands at its place.
        this._layersOn = global.LayersOn;
        this._preview.SetLayers(global.Layers);
        this._preview.LayersShown = this._layersOn;

        // The loop the restored range stands on, read once everything is back: no reset follows (RestoreState).
        this._rangeLoop = this.NaturalVideoLength;
        this._preview.PlaybackRange = this._range;

        // The people's decisions, unless the step is of a generation gone — loaded, or forgotten since:
        // the step then takes the people as they stand, so the history sees no change to commit.
        if (!ReferenceEquals(to.People, this._explorer.PeopleState) && !this._explorer.RestorePeople(to.People))
        {
            this._history.Rebase(this._explorer.PeopleState);
        }
    }

    /// <summary>
    /// The cell selected once <paramref name="to"/> is restored: the one the step touches when it touches
    /// exactly one — none if it ends up empty —, else the cell of <paramref name="selected"/> as it is,
    /// none if that cell ends up empty.
    /// </summary>
    private static int RestoredSelection(IReadOnlyList<CellState> from, GridState to, SourceImage? selected)
    {
        int count = Math.Max(from.Count, to.Cells.Count);
        var touched = Enumerable.Range(0, count)
            .Where(i => i >= from.Count || i >= to.Cells.Count || from[i] != to.Cells[i])
            .ToList();
        int cell = touched.Count == 1 ? touched[0]
            : selected is null ? -1
            : from.ToList().FindIndex(c => c.Image == selected);
        return cell < to.Cells.Count ? cell : -1;
    }

    /// <summary>Removes every image, the global effects and the format: back to the initial state.</summary>
    private void ClearAll()
    {
        if (IsExporting)
        {
            return;
        }

        int count = _preview.Images.Count;
        bool soundtrack = _soundtrack is not null;
        bool borders = !BordersInitial;
        bool fade = !FadeInitial;
        bool seams = !this.SeamsInitial;
        bool gridBackground = !this.GridBackgroundInitial;
        bool cascade = !this.CascadeInitial;
        int layers = this._preview.Layers.Count;
        bool layersSet = !this.LayersInitial;
        bool format = !FormatInitial;
        bool range = !this.RangeInitial;
        bool soundtrackInitial = SoundtrackInitial;
        int surfaces = this._surfaces.Count;
        if (count == 0 && soundtrackInitial && !borders && !fade && !seams && !gridBackground && !cascade && !layersSet && !format && !range && this.SurfacesInitial)
        {
            return;
        }

        _preview.Clear();
        ResetGlobalEffects();

        var removed = new List<string>();
        if (count > 0)
        {
            removed.Add(Texts.Format(count == 1 ? Strings.MainImageCountOne : Strings.MainImageCountMany, count));
        }

        if (soundtrack)
        {
            removed.Add(Strings.MainRemovedSoundtrack);
        }

        if (layers > 0)
        {
            removed.Add(Texts.Format(layers == 1 ? Strings.MainLayerCountOne : Strings.MainLayerCountMany, layers));
        }

        if (surfaces > 1)
        {
            removed.Add(Texts.Format(Strings.MainSurfaceCountMany, surfaces - 1));
        }

        // What was only set, not removed: a soundtrack level without a file, the borders, the fade, the format.
        var reset = new List<string>();
        if (!soundtrack && !soundtrackInitial)
        {
            reset.Add(Strings.MainResetNameSoundtrack);
        }

        if (borders)
        {
            reset.Add(Strings.MainResetNameBorders);
        }

        if (fade)
        {
            reset.Add(Strings.MainResetNameFade);
        }

        if (seams)
        {
            reset.Add(Strings.MainResetNameSeams);
        }

        if (gridBackground)
        {
            reset.Add(Strings.MainResetNameGridBackground);
        }

        if (cascade)
        {
            reset.Add(Strings.MainResetNameCascade);
        }

        // Turned on with no layer: only its state goes back.
        if (layersSet && layers == 0)
        {
            reset.Add(Strings.MainResetNameLayers);
        }

        if (format)
        {
            reset.Add(Strings.MainResetNameFormat);
        }

        if (range)
        {
            reset.Add(Strings.MainResetNameRange);
        }

        string resetText = reset.Count > 1 ? Texts.Format(Strings.MainListAnd, string.Join(", ", reset[..^1]), reset[^1]) : reset.FirstOrDefault() ?? "";
        this.ShowStatus(removed.Count > 0
            ? StartingSentence(Strings.MainStatusRemoved, removed.Aggregate((all, next) => Texts.Format(Strings.MainListAnd, all, next)))
            : StartingSentence(reset.Count > 1 || borders || seams ? Strings.MainStatusBackToInitialPlural : Strings.MainStatusBackToInitial, resetText));
    }

    /// <summary>A sentence made of <paramref name="list"/>: capitalized when <paramref name="format"/> starts with it.</summary>
    private static string StartingSentence(string format, string list)
    {
        string text = Texts.Format(format, list);
        return format.StartsWith("{0}", StringComparison.Ordinal) ? char.ToUpper(text[0], CultureInfo.CurrentUICulture) + text[1..] : text;
    }

    /// <summary>Copies the grid in the format its content suits: a PNG, or an MP4 video while a content plays or a soundtrack is on.</summary>
    private void CopyToClipboard() => Copy(AdaptedFormat);

    /// <summary>
    /// Copies the grid: a still image, its longer side at most <paramref name="stillMaxSide"/>, or —
    /// <paramref name="format"/> given — an MP4 video or a GIF,
    /// written to the temp folder and put on the clipboard as a file; a GIF also as its bytes, in the
    /// clipboard's GIF format that some apps paste directly. The video or GIF becomes the last video,
    /// offered back by Copy last and Save last.
    /// </summary>
    private async void Copy(GridExport.Format? format, int stillMaxSide = CanvasSizer.MaxLongSide)
    {
        if (!this.HasContent || IsExporting)
        {
            return;
        }

        var cellFiles = this.CellFiles();
        if (format is { } animated)
        {
            string path = TempExportPath(Extension(animated));
            int gridVersion = _preview.ContentVersion;
            var expected = this.MainOutput();
            var animationClock = Stopwatch.StartNew();
            if (await ExportAnimationAsync(path, animated) is { } animation)
            {
                var encoding = animationClock.Elapsed;
                LastVideo? last = null;
                try
                {
                    // Kept before the clipboard step: a copy failing there is retried with Copy last.
                    last = new LastVideo(path, animated, DateTime.Now, animation, new FileInfo(path).Length, encoding, gridVersion);
                    _lastVideo = last;
                    this.KeepOutputSize(expected, animated, stillMaxSide, last.Bytes, gridVersion);
                    UpdateButtons();
                    PutOnClipboard(last);
                    var (kept, keptFile) = KeepPrevious(() => PreviousCopy.KeepCopyOf(path, cellFiles));
                    ShowStatus(AnimationSummary(Texts.Format(Strings.MainStatusCopied, last.FileName), last) + kept, savedFile: keptFile);
                    NotifyIfAway(Texts.Format(Strings.MainNotifyCopied, FormatName(animated)), Texts.Format(Strings.MainNotifyCopiedBody, last.FileName, FormatName(animated)), error: false);
                }
                catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
                {
                    string why = ErrorLog.Describe(ex);
                    ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, why), error: true);
                    NotifyIfAway(Strings.MainNotifyCopyFailed, last is null ? why : Texts.Format(Strings.MainNotifyCopyFailedBody, why, FormatName(animated), last.FileName), error: true);
                }
            }

            return;
        }

        var clock = Stopwatch.StartNew();
        int stillVersion = this._preview.ContentVersion;
        var stillExpected = this.MainOutput();
        using var result = await this.RenderStillAsync(stillMaxSide);
        if (result is null)
        {
            return;
        }

        try
        {
            using var png = new MemoryStream();
            result.Save(png, ImageFormat.Png);
            var encoding = clock.Elapsed;
            this.KeepOutputSize(stillExpected, null, stillMaxSide, png.Length, stillVersion);
            PutStillOnClipboard(result, png);
            var (kept, keptFile) = KeepPrevious(() => PreviousCopy.Keep(png.ToArray(), ".png", cellFiles));
            ShowStatus(StillSummary(Strings.MainStatusCopiedToClipboard, "PNG", result.Size, png.Length, encoding) + kept, savedFile: keptFile);
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, ErrorLog.Describe(ex)), error: true);
        }
    }

    /// <summary>
    /// Puts a still on the clipboard: a standard bitmap for most apps, flattened on white as it carries
    /// no transparency, plus the PNG format that browsers — and this app's paste — read, which keeps it.
    /// </summary>
    private static void PutStillOnClipboard(Bitmap still, MemoryStream png)
    {
        using var flat = Compositor.Flattened(still);
        var data = new DataObject();
        data.SetImage(flat);
        data.SetData("PNG", png);
        Clipboard.SetDataObject(data, copy: true);
    }

    /// <summary>
    /// Ctrl+C: the selected layer or cell alone when there is one (<see cref="CopyAlone"/>), else the grid
    /// as the Copy button copies it (workfiles/20261029-copy-single-cell.md).
    /// </summary>
    private void CopySelectionOrGrid()
    {
        if (this._preview.CanCopySelectedAlone)
        {
            this.CopyAlone(this._preview.RenderSelectedAlone, this._preview.SelectedLayer is null ? Strings.MainCopyWhatCell : Strings.MainCopyWhatLayer);
        }
        else
        {
            this.CopyToClipboard();
        }
    }

    /// <summary>
    /// Copies one cell's image or one layer alone, as <paramref name="render"/> gives it — its effects but
    /// the Background, at its native size, cut to the image, the frame shown now —: a PNG keeping its
    /// transparency, kept as the previous copy like any Copy (workfiles/20261029-copy-single-cell.md).
    /// <paramref name="what"/> names it in the status line: Cell or Layer.
    /// </summary>
    private async void CopyAlone(Func<(Bitmap Bitmap, SourceImage Image)?> render, string what)
    {
        if (this.IsExporting)
        {
            return;
        }

        if (!this.EnsureUpscaled())
        {
            return;
        }

        await this.WaitForCutoutsAsync();
        var clock = Stopwatch.StartNew();
        (Bitmap Bitmap, SourceImage Image)? rendered;

        // Rendered at once on the UI thread, the grid held meanwhile, as the grid's still copy.
        this._preview.HoldPlayback();
        try
        {
            Cursor.Current = Cursors.WaitCursor;
            rendered = render();
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, ErrorLog.Describe(ex)), error: true);
            return;
        }
        finally
        {
            this._preview.ReleasePlayback();
        }

        if (rendered is not { } copy)
        {
            this.ShowStatus(Strings.MainStatusNothingToCopy);
            return;
        }

        using var result = copy.Bitmap;
        try
        {
            using var png = new MemoryStream();
            result.Save(png, ImageFormat.Png);
            var encoding = clock.Elapsed;
            PutStillOnClipboard(result, png);
            var (kept, keptFile) = KeepPrevious(() => PreviousCopy.Keep(png.ToArray(), ".png", [copy.Image.FilePath]));
            ShowStatus(StillSummary(Texts.Format(Strings.MainStatusWhatCopied, what), "PNG", result.Size, png.Length, encoding) + kept, savedFile: keptFile);
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, ErrorLog.Describe(ex)), error: true);
        }
    }

    /// <summary>The cells' files in cell order, null for an image without one: what the previous copy is named after.</summary>
    private List<string?> CellFiles() => _preview.Images.Select(image => image.FilePath).ToList();

    /// <summary>
    /// Keeps the copied content in the previous folder (<see cref="PreviousCopy"/>). Returns the status
    /// line's suffix saying why it could not, empty when it was kept: the Copy succeeded either way — and the
    /// file kept, for the Open directory link, <c>null</c> when none was (workfiles/20261105-open-directory-link.md).
    /// </summary>
    private static (string Suffix, string? File) KeepPrevious(Func<string> keep)
    {
        try
        {
            return (string.Empty, keep());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (" · " + Texts.Format(Strings.MainStatusNotKept, PreviousCopy.FolderName, e.Message), null);
        }
    }

    /// <summary>Long edge of the light copy: chat apps recompress to about 1600 px anyway.</summary>
    /// <summary>A GIF heavier than this goes on the clipboard as its file only: its bytes would be held two to three times over.</summary>
    private const long ClipboardGifBytes = 64L << 20;

    /// <summary>
    /// Puts a generated MP4 or GIF on the clipboard: its file, plus its bytes in the clipboard's GIF
    /// format for a GIF up to <see cref="ClipboardGifBytes"/> — the file is on disk already, and the
    /// clipboard holds its path (workfiles/20261010-optimisation-lack-of-memory.md § 2.5).
    /// </summary>
    private static void PutOnClipboard(LastVideo video)
    {
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { video.FilePath });
        if (video.Format == GridExport.Format.Gif && video.Bytes <= ClipboardGifBytes)
        {
            data.SetData("GIF", new MemoryStream(File.ReadAllBytes(video.FilePath)));
        }

        Clipboard.SetDataObject(data, copy: true);
    }

    /// <summary>
    /// Puts the last video back on the clipboard, as its copy did — nothing generated: the clipboard
    /// was overwritten before it was pasted. The grid may have changed since, or be empty.
    /// </summary>
    private void CopyLastVideo()
    {
        if (_lastVideo is not { } last || RefuseWhileExporting() || !LastVideoStillThere(last))
        {
            return;
        }

        try
        {
            PutOnClipboard(last);
            ShowStatus(AnimationSummary(Texts.Format(Strings.MainStatusCopiedAgain, last.FileName, last.GeneratedAt), last), savedFile: last.FilePath);
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, ErrorLog.Describe(ex)), error: true);
        }
    }

    /// <summary>Saves the last video where the user chooses: its file copied there, nothing generated.</summary>
    private void SaveLastVideo()
    {
        if (_lastVideo is not { } last || RefuseWhileExporting() || !LastVideoStillThere(last))
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = SaveFilter(last.Format),
            DefaultExt = Extension(last.Format),
            FileName = last.FileName,
            InitialDirectory = this._explorer.SaveFolder,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.Copy(last.FilePath, dialog.FileName, overwrite: true);
            ShowStatus(AnimationSummary(Texts.Format(Strings.MainStatusSavedLast, Path.GetFileName(dialog.FileName), FormatName(last.Format), last.GeneratedAt), last), savedFile: dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusSaveFailed, ex.Message), error: true);
        }
    }

    /// <summary>
    /// Whether the last video's file is still in the temp folder. Gone — a temp cleaner, a deletion by
    /// hand — it is forgotten, the status line saying so, and the actions go back to their disabled state.
    /// </summary>
    private bool LastVideoStillThere(LastVideo last)
    {
        if (File.Exists(last.FilePath))
        {
            return true;
        }

        ShowStatus(Texts.Format(Strings.MainStatusLastVideoGone, FormatName(last.Format), last.FileName), error: true);
        _lastVideo = null;
        UpdateButtons();
        return false;
    }

    /// <summary>The tooltips of Copy last and Save last: what the last video holds, and whether the grid has changed since it was generated.</summary>
    private void RefreshLastVideoTooltips()
    {
        string text = "";
        if (_lastVideo is { } last)
        {
            text = AnimationSummary(Texts.Format(Strings.MainLastVideoGeneratedAt, last.GeneratedAt), last);
            if (last.GridVersion != _preview.ContentVersion)
            {
                text += " — " + Strings.MainLastVideoGridChanged;
            }
        }

        _toolTip.SetToolTip(_copyLastButton, text);
        _copyLast.ToolTipText = text;
        _saveLast.ToolTipText = text;
    }

    /// <summary>
    /// The length readout: what the MP4 video Copy and Save would produce lasts — the longest playing
    /// loop, or the soundtrack's length over stills (Animation.VideoLength) — "—" while they produce
    /// a PNG. Refreshed with the captions, so the two never disagree; its tooltip names what sets the
    /// length and how many times every other animated content plays.
    /// </summary>
    private void RefreshLength()
    {
        var images = _preview.Images;
        var soundtrack = ActiveSoundtrack;
        var natural = this.NaturalVideoLength;
        this.FollowLoop(natural);
        var length = this.VideoLengthNow;
        var start = Animation.VideoStart(natural, this._range);
        var schedule = this.ActiveSchedule;
        _lengthReadout.Text = length > TimeSpan.Zero ? $"⏱ {Seconds(length)}" : "⏱ —";
        // As wide as a length under 1000 s: the digits change without moving the gear.
        _lengthReadout.MinimumSize = new Size(TextRenderer.MeasureText("⏱ 000.0 s", _lengthReadout.Font).Width, 0);
        string detail = LengthDetail(images, soundtrack, natural, this.ActiveCascade);
        if (schedule is not null)
        {
            detail = this.SurfacesDetail(schedule, natural) + Environment.NewLine + detail;
        }
        if (length > TimeSpan.Zero && this._range is not null)
        {
            detail = Texts.Format(Strings.MainLengthRange, Seconds(start), Seconds(start + length), Seconds(natural)) + Environment.NewLine + detail;
        }

        _toolTip.SetToolTip(_lengthReadout, detail);

        // The transport's timeline spans the grid's loop — further while the range ends past it —, its handles on the
        // range, disabled without a length and while an export holds the grid.
        var extent = length > TimeSpan.Zero ? VideoRange.Extent(natural, this._range) : TimeSpan.Zero;
        this._timeline.Length = extent;
        this._timeline.Loop = natural;
        this._timeline.RangeStart = start;
        this._timeline.RangeEnd = start + length;
        this._timeline.Marks = schedule is not null ? this.SurfaceMarks(schedule, extent) : CascadeMarks(images, this.ActiveCascade, extent);
        this._timeline.Enabled = length > TimeSpan.Zero && !this.IsExporting;
        this.ShowRangeControls(start, length);
        this.ShowRangeGap(natural, length);
        this.RefreshTransport();
    }

    /// <summary>
    /// What the video lasts without a range — the grid's loop, else the soundtrack's part over stills —, zero for a
    /// still: the loop the range is set on (workfiles/20261106-video-range.md § State).
    /// </summary>
    /// <remarks>With the surface cascade on, the whole sequence (workfiles/20261106-surface-cascade.md § With the Video Range).</remarks>
    private TimeSpan NaturalVideoLength =>
        !this.HasContent ? TimeSpan.Zero
        : this.ActiveSchedule is { } schedule ? Animation.NaturalLength(schedule.Total, this.ActiveSoundtrack)
        : Animation.VideoLength(this._preview.Images, this.ActiveSoundtrack, this.ActiveCascade, this.ActiveBesideCells);

    /// <summary>What the video lasts as the grid stands — the range's, else the natural length —, zero for a still.</summary>
    private TimeSpan VideoLengthNow =>
        !this.HasContent ? TimeSpan.Zero
        : this.ActiveSchedule is { } schedule ? Animation.VideoLength(schedule.Total, this.ActiveSoundtrack, this._range)
        : Animation.VideoLength(this._preview.Images, this.ActiveSoundtrack, this.ActiveCascade, this.ActiveBesideCells, this._range);

    /// <summary>The range set, or the whole loop: what a handle or a field moves from.</summary>
    private VideoRange CurrentRange => this._range ?? VideoRange.Whole(this.NaturalVideoLength);

    /// <summary>The grid's loop has become <paramref name="natural"/>: Keep range checked, the range is kept as it is, its
    /// start included, the contents looping past a shorter loop; unchecked, it goes back to the whole loop. A step put back
    /// keeps the range it holds (Iteration 15).</summary>
    private void FollowLoop(TimeSpan natural)
    {
        // Another surface being put in place, the loop read meanwhile is half the old surface's, half the new one's.
        if (natural != this._rangeLoop && !this._switchingSurface)
        {
            if (!this._restoringState && this._range is not null)
            {
                this._range = this._keepRangeOn ? this._range : null;
            }

            this._rangeLoop = natural;
        }

        this._preview.PlaybackRange = this._range;
    }

    /// <summary>
    /// Sets the range — the whole loop when <paramref name="range"/> covers it exactly —, the preview looping on it
    /// and the exports playing it. An ordinary change: one step of the undo history. Called by the user's settings only
    /// — a handle, a field, Fit to soundtrack, Auto —, it checks Keep range for a range set, unchecks it for the whole
    /// loop: what the user set is never lost to a content added (Iteration 15).
    /// </summary>
    private void SetRange(VideoRange range)
    {
        var natural = this.NaturalVideoLength;
        if (this.IsExporting || natural <= TimeSpan.Zero)
        {
            return;
        }

        this._range = range.IsWhole(natural) ? null : range;
        this._keepRangeOn = this._range is not null;
        this._preview.PlaybackRange = this._range;
        this.UpdateButtons();
    }

    /// <summary>A range handle dragged to <paramref name="time"/>: the range follows, the grid shown where the handle stands.</summary>
    private void MoveRangeHandle(TimelineHandle handle, TimeSpan time)
    {
        var range = handle == TimelineHandle.Start ? this.CurrentRange.WithStart(time) : this.CurrentRange.WithEnd(time);
        this.SetRange(range);
        this.SeekTimeline(handle == TimelineHandle.Start ? range.Start : range.End - TimeSpan.FromTicks(1), scrub: true);
        this.RefreshTransportPosition();
    }

    /// <summary>The range's fields on its start and end, its checkbox on Keep range, Fit to soundtrack enabled with a soundtrack.</summary>
    private void ShowRangeControls(TimeSpan start, TimeSpan length)
    {
        int first = RangeFrame(start);
        int last = RangeFrame(start + length);
        this._showingRange = true;
        this._rangeStartField.Set(first, 0, Math.Max(0, last - 1));
        this._rangeEndField.Set(last, length > TimeSpan.Zero ? first + 1 : first, RangeFrame(TimeSpan.FromHours(10)));
        this._keepRange.Checked = this._keepRangeOn;
        this._showingRange = false;
        bool enabled = this._timeline.Enabled;
        this._rangeStartField.Enabled = enabled;
        this._rangeEndField.Enabled = enabled;
        this._rangeAuto.Enabled = enabled && this._range is not null;
        this._keepRange.Enabled = !this.IsExporting;
        this._fitToSoundtrack.Enabled = enabled && this.ActiveSoundtrack is not null;
        this.ShowAllSurfaces();
    }

    /// <summary>
    /// The grid's loop and how much the video lasts more (`+`) or less (`−`) than it: what the range adds past the
    /// real content, or cuts from it (Iteration 12); the loop alone without a range, nothing without a video.
    /// </summary>
    private void ShowRangeGap(TimeSpan natural, TimeSpan length)
    {
        var gap = length - natural;
        this._rangeLoopReadout.Text = length <= TimeSpan.Zero ? string.Empty
            : this._range is null || gap == TimeSpan.Zero ? Texts.Format(Strings.MainRangeLoop, Seconds(natural))
            : Texts.Format(Strings.MainRangeLoopGap, Seconds(natural), (gap > TimeSpan.Zero ? "+" : "−") + Seconds(gap.Duration()));
        this._rangeLoopReadout.ForeColor = this._range is null ? SystemColors.GrayText : SystemColors.ControlText;
    }

    /// <summary>The frame of the exported video at <paramref name="time"/>, rounded.</summary>
    private static int RangeFrame(TimeSpan time) => (int)Math.Round(time.Ticks * (double)Animation.FramesPerSecond / TimeSpan.TicksPerSecond);

    /// <summary>The range as the Global toolbar's Reset and Clear all leave it: the whole loop, Keep range unchecked.</summary>
    private bool RangeInitial => this._range is null && !this._keepRangeOn;

    /// <summary>
    /// The timeline's ticks: where each turn of the Cascade begins over the whole <paramref name="length"/>,
    /// the cascade starting over when a longer loop plays beside it; none while it is off.
    /// </summary>
    private static IReadOnlyList<TimeSpan> CascadeMarks(IReadOnlyList<SourceImage> images, VideoCascade? cascade, TimeSpan length)
    {
        var schedule = cascade is null ? null : CascadeSchedule.Of(images, cascade);
        if (schedule is null || schedule.Length <= TimeSpan.Zero)
        {
            return [];
        }

        var marks = new List<TimeSpan>();
        for (var start = TimeSpan.Zero; start < length; start += schedule.Length)
        {
            for (int i = 0; i < images.Count; i++)
            {
                if (schedule.Has(i) && start + schedule.TurnAt(i) < length)
                {
                    marks.Add(start + schedule.TurnAt(i));
                }
            }
        }

        return marks;
    }

    /// <summary>Pauses the grid, or plays it again, from the transport's button or Space.</summary>
    /// <remarks>Play with several surfaces plays the sequence (workfiles/20261106-surface-cascade.md § Activation and Preview).</remarks>
    private void TogglePlayback()
    {
        this._preview.PlaybackPaused = !this._preview.PlaybackPaused;
    }

    /// <summary>The Play / Pause button shows what a click does, enabled with the timeline; the thumb and the grid's time follow.</summary>
    private void RefreshTransport()
    {
        this.UpdatePlayButton();
        this._playButton.Enabled = this._timeline.Enabled;
        this.RefreshTransportPosition();
    }

    /// <summary>Play while paused, Pause while playing: drawn again only when that or the DPI changes.</summary>
    private void UpdatePlayButton()
    {
        bool paused = this._preview.PlaybackPaused;
        int size = this.LogicalToDeviceUnits(UiIcons.LogicalSize);
        if (size == this._playIconSize && paused == this._playShowsPlay)
        {
            return;
        }

        this._playIconSize = size;
        this._playShowsPlay = paused;
        this._playButton.AccessibleName = paused ? Strings.MainPlay : Strings.MainPause;
        UiIcons.SetImage(this._playButton, paused ? UiIcons.Play : UiIcons.Pause, size);
    }

    /// <summary>
    /// The timeline's thumb on the grid's time, and the video's time — counted from the range's start, as the exported
    /// video counts it — left of the length readout: as wide as under 1000 s, so nothing moves.
    /// </summary>
    private void RefreshTransportPosition()
    {
        var position = this._timeline.Length > TimeSpan.Zero ? this._preview.PlaybackPosition : TimeSpan.Zero;
        this._timeline.Position = position;
        var inVideo = position - this._timeline.RangeStart;
        this._positionReadout.Text = this._timeline.Length > TimeSpan.Zero ? $"{Texts.Number(Math.Max(0, inVideo.TotalSeconds), "0.0")} s /" : string.Empty;
        this._positionReadout.MinimumSize = new Size(TextRenderer.MeasureText("000.0 s /", this._positionReadout.Font).Width, 0);
    }

    /// <summary>
    /// The length readout's tooltip: what sets the length, then every other animated content with its
    /// loop and how many times it plays (a frozen one is a still), in cell order, and the soundtrack,
    /// cut or looping, when one is on over playing contents. With the <paramref name="cascade"/> on, the
    /// turns, each with its length and where it begins.
    /// </summary>
    private static string LengthDetail(IReadOnlyList<SourceImage> images, Soundtrack? soundtrack, TimeSpan length, VideoCascade? cascade)
    {
        if (images.Count == 0)
        {
            return Strings.MainLengthNoImage;
        }

        string Name(SourceImage image) => image.FilePath is { } path
            ? Path.GetFileName(path)
            : Texts.Format(Strings.MainLengthCellName, Enumerable.Range(0, images.Count).First(n => images[n] == image) + 1);

        var schedule = cascade is null ? null : CascadeSchedule.Of(images, cascade);
        bool cascading = schedule is not null && schedule.Length > TimeSpan.Zero;

        // In the cascade, a content taking part plays its turn: only the cycle of its Animations effect loops beside it.
        TimeSpan Beside(SourceImage image) => cascading && CascadeSchedule.TakesPart(image)
            ? Animation.LoopOf(TimeSpan.Zero, image.Look)
            : Animation.LoopOf(image);

        // A loop is a playing content's, or the cycle of an Animations effect when longer.
        string Loop(SourceImage image) => image.Plays && Beside(image) == image.LoopLength
            ? Texts.Format(Strings.MainLengthLoopOf, Name(image))
            : Texts.Format(Strings.MainLengthLoopAnimation, Name(image));

        var lines = new List<string>();
        var longest = images.Where(i => Beside(i) > TimeSpan.Zero).OrderByDescending(Beside).FirstOrDefault();
        bool cascadeSets = cascading && (longest is null || schedule!.Length >= Beside(longest));
        if (cascadeSets)
        {
            longest = null;
            int turns = images.Count(CascadeSchedule.TakesPart);
            string pause = cascade!.Pause > TimeSpan.Zero ? Texts.Format(Strings.MainLengthCascadePause, Seconds(cascade.Pause)) : "";
            lines.Add(Texts.Format(Strings.MainLengthCascade, Seconds(length), Texts.Format(turns == 1 ? Strings.MainContentCountOne : Strings.MainContentCountMany, turns), pause));
        }
        else if (longest is not null)
        {
            lines.Add(Texts.Format(Strings.MainLengthLongestLoop, Seconds(length), Loop(longest)));
        }
        else if (soundtrack is not null)
        {
            lines.Add(Texts.Format(Strings.MainLengthSoundtrack, Seconds(length), Path.GetFileName(soundtrack.Path)));
        }
        else
        {
            lines.Add(Strings.MainLengthPng);
        }

        for (int i = 0; cascading && i < images.Count; i++)
        {
            if (schedule!.Has(i))
            {
                lines.Add(Texts.Format(Strings.MainLengthTurn, Name(images[i]), Seconds(CascadeSchedule.TurnOf(images[i])), Seconds(schedule.TurnAt(i))));
            }
        }

        // A content taking part in the cascade is listed again only for the cycle of its Animations effect.
        foreach (var image in images.Where(i => (i.IsAnimated || i.Moves) && i != longest
            && !(cascading && CascadeSchedule.TakesPart(i) && Beside(i) == TimeSpan.Zero)))
        {
            var loop = Beside(image);
            string what = loop == TimeSpan.Zero
                ? Texts.Format(Strings.MainLengthFrozen, Name(image))
                : Texts.Format(Strings.MainLengthPlays, Name(image), Seconds(loop), Times(length, loop));
            bool motion = !image.Plays || (cascading && CascadeSchedule.TakesPart(image));
            lines.Add(!motion || loop == TimeSpan.Zero ? what : Texts.Format(Strings.MainLengthItsAnimation, what));
        }

        if (soundtrack is not null && (longest is not null || cascadeSets))
        {
            string name = Path.GetFileName(soundtrack.Path);
            var part = soundtrack.PlayedLength;
            lines.Add(!soundtrack.Loops && part < length ? Texts.Format(Strings.MainLengthSoundtrackOnce, name, Seconds(part))
                : part > length ? Texts.Format(Strings.MainLengthSoundtrackCut, name, Seconds(part), Seconds(length))
                : Texts.Format(Strings.MainLengthSoundtrackPlays, name, Seconds(part), Times(length, part)));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>How many times a loop of <paramref name="loop"/> plays within <paramref name="length"/>: "once", "3.1 times".</summary>
    private static string Times(TimeSpan length, TimeSpan loop)
    {
        double times = loop > TimeSpan.Zero ? Math.Round(length.Ticks / (double)loop.Ticks, 1) : 0;
        return times == 1 ? Strings.MainTimesOnce : Texts.Format(Strings.MainTimesMany, times);
    }

    private const int SharingMaxEdge = 2560;

    private const long SharingJpegQuality = 90;

    /// <summary>
    /// Copies a light JPEG of the still, for chat apps capping image size (WhatsApp: 16 MB): its long
    /// edge at most <see cref="SharingMaxEdge"/> px, flattened on white. Written to the temp folder and
    /// put on the clipboard as a file, plus the same image as a bitmap for apps pasting bitmaps only.
    /// </summary>
    private async void CopyForSharing()
    {
        if (!this.HasContent || IsExporting)
        {
            return;
        }

        var cellFiles = this.CellFiles();
        var clock = Stopwatch.StartNew();
        using var result = await this.RenderStillAsync(CanvasSizer.MaxSharedLongSide);
        if (result is null)
        {
            return;
        }

        try
        {
            using var light = Compositor.Flattened(result, SharingMaxEdge);
            string path = TempExportPath("jpg");
            var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using (var parameters = new EncoderParameters(1))
            {
                parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, SharingJpegQuality);
                light.Save(path, jpeg, parameters);
            }

            var encoding = clock.Elapsed;
            var data = new DataObject();
            data.SetFileDropList(new StringCollection { path });
            data.SetImage(light);
            Clipboard.SetDataObject(data, copy: true);
            var (kept, keptFile) = KeepPrevious(() => PreviousCopy.KeepCopyOf(path, cellFiles));
            ShowStatus(StillSummary(Strings.MainStatusCopiedForSharing, "JPEG", light.Size, new FileInfo(path).Length, encoding) + kept, savedFile: keptFile);
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusCopyFailed, ErrorLog.Describe(ex)), error: true);
        }
    }

    /// <summary>
    /// The PNG max size entries of the Copy and Save menus: each caps the PNG's longer side, the PNG
    /// keeping its native size below it (workfiles/20261015-png-native-resolution.md).
    /// </summary>
    private static readonly (string Name, int LongSide)[] PngMaxSizes = [("720p", 1280), ("1080p", 1920), ("2K", 2560), ("4K", 3840), ("8K", 7680)];

    /// <summary>Fills <paramref name="menu"/> with one entry per <see cref="PngMaxSizes"/>, each running <paramref name="export"/> with its cap.</summary>
    private void AddPngMaxSizes(ToolStripMenuItem menu, Action<int> export)
    {
        foreach (var (name, side) in PngMaxSizes)
        {
            var item = new ToolStripMenuItem(name) { ToolTipText = Texts.Format(Strings.MainPngMaxSizeTip, side) };
            item.Click += (_, _) => export(side);
            menu.DropDownItems.Add(item);
        }
    }

    /// <summary>Names each entry of <paramref name="menu"/> with the size its PNG will have, the grid as it stands.</summary>
    private void RefreshPngMaxSizes(ToolStripMenuItem menu)
    {
        for (int i = 0; i < PngMaxSizes.Length; i++)
        {
            var (name, side) = PngMaxSizes[i];
            menu.DropDownItems[i].Text = this.PngSize(side) is { } size ? $"{name} — {size.Width} × {size.Height}" : name;
        }
    }

    /// <summary>
    /// The MP4 and GIF entries' tooltips: the size of the video they produce, the grid as it stands — clamped
    /// to the Video size, its sides even (workfiles/20261104-custom-output-format.md § Sizing).
    /// </summary>
    private void RefreshVideoSizeTooltips()
    {
        string? text = this.PngSize(AppSettings.VideoMaxSide) is { } size && Animation.EvenSize(size) is var video
            ? Texts.Format(Strings.MainVideoSizeTip, video.Width, video.Height, AppSettings.VideoMaxSide)
            : null;
        foreach (var item in new[] { this._copyMp4, this._copyGif, this._saveMp4, this._saveGif })
        {
            item.ToolTipText = text;
        }
    }

    /// <summary>The Copy and Save tooltips: the size of the PNG they produce, none while they produce a video.</summary>
    private void RefreshPngSizeTooltips()
    {
        string? text = !this.ProducesVideo && this.PngSize(CanvasSizer.MaxLongSide) is { } size ? $"PNG {size.Width} × {size.Height}" : null;
        this._toolTip.SetToolTip(this._copyButton, text);
        this._toolTip.SetToolTip(this._saveButton, text);
    }

    /// <summary>The size of the PNG the grid gives as it stands, its longer side at most <paramref name="maxLongSide"/>; <c>null</c> without images.</summary>
    private Size? PngSize(int maxLongSide) =>
        this._preview.Images.Count == 0
            ? this.ActiveLayers is { } layers
                ? CanvasSizer.ForLayers(layers.Items.Select(l => new LayerFrame(l.FrameAt(TimeSpan.Zero), l.Place)), this._preview.CanvasRatio, maxLongSide, this._preview.ExactSize)
                : this.ActiveGridBackground?.Image is { } background
                ? CanvasSizer.ForBackground(background.FrameAt(TimeSpan.Zero), this._preview.CanvasRatio, maxLongSide, this._preview.ExactSize)
                : null
            : this._preview.ActiveLayout is not { } layout || layout.Count != this._preview.Images.Count
            ? null
            : CanvasSizer.Compute(this._preview.Images.Select(i => i.Sizing).ToList(), layout, this._preview.CanvasRatio, this.ActiveBorders, maxLongSide, this._preview.ExactSize);

    /// <summary>Saves the grid in the format its content suits: a PNG, or an MP4 video while a content plays or a soundtrack is on.</summary>
    private void Save() => SaveAs(AdaptedFormat);

    /// <summary>
    /// Saves the grid as a PNG, its longer side at most <paramref name="stillMaxSide"/>, or —
    /// <paramref name="format"/> given — as an MP4 video or a GIF.
    /// </summary>
    private async void SaveAs(GridExport.Format? format, int stillMaxSide = CanvasSizer.MaxLongSide)
    {
        if (!this.HasContent || IsExporting)
        {
            return;
        }

        string extension = Extension(format);
        using var dialog = new SaveFileDialog
        {
            Filter = SaveFilter(format),
            DefaultExt = extension,
            FileName = $"fusion-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
            InitialDirectory = this._explorer.SaveFolder,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        string saved =Texts.Format(Strings.MainStatusSaved, Path.GetFileName(dialog.FileName));
        var clock = Stopwatch.StartNew();
        int gridVersion = this._preview.ContentVersion;
        var expected = this.MainOutput();
        if (format is { } animated)
        {
            if (await ExportAnimationAsync(dialog.FileName, animated) is { } result)
            {
                this.KeepSavedSize(expected, format, stillMaxSide, dialog.FileName, gridVersion);
                ShowStatus(AnimationSummary(saved, dialog.FileName, animated, result, clock.Elapsed), savedFile: dialog.FileName);
                NotifyIfAway(Texts.Format(Strings.MainNotifySaved, FormatName(animated)), Path.GetFileName(dialog.FileName), error: false);
            }

            return;
        }

        using var still = await this.RenderStillAsync(stillMaxSide);
        if (still is null)
        {
            return;
        }

        try
        {
            still.Save(dialog.FileName, ImageFormat.Png);
            this.KeepSavedSize(expected, null, stillMaxSide, dialog.FileName, gridVersion);
            ShowStatus(StillSummary(saved, "PNG", still.Size, new FileInfo(dialog.FileName).Length, clock.Elapsed), savedFile: dialog.FileName);
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            ShowStatus(Texts.Format(Strings.MainStatusSaveFailed, ErrorLog.Describe(ex)), error: true);
        }
    }

    private bool IsExporting => _export is not null;

    /// <summary>Content that plays, or moves by its Animations effect — a layer's too: a frozen one that does not move is exported as a still.</summary>
    private bool HasAnimation => _preview.Images.Any(i => i.Moves) || this.ActiveBesideCells.Any(i => i.Moves);

    /// <summary>The layers drawn over the grid, in the preview and every export; <c>null</c> while their effect is off.</summary>
    private GridLayers? ActiveLayers => this._layersOn ? this._preview.Layers.Shown : null;

    /// <summary>The contents of the layers drawn: they play, sound and count in the video length beside the cells.</summary>
    private IReadOnlyList<SourceImage> ActiveLayerImages => this.ActiveLayers?.Items.Select(l => l.Image).ToList() ?? [];

    /// <summary>Whether the layers are as the app starts: off, none.</summary>
    private bool LayersInitial => !this._layersOn && this._preview.Layers.Count == 0;

    /// <summary>
    /// Whether the grid gives an image: cells, or layers alone over a transparent canvas
    /// (workfiles/20261029-layers.md, Iteration 12).
    /// </summary>
    private bool HasContent => this._preview.Images.Count > 0 || this.ActiveLayers is not null || this.ActiveBackgroundImage is not null || this.SurfacesHaveContent;

    /// <summary>The soundtrack mixed into the preview and the MP4 export; <c>null</c> while off.</summary>
    private Soundtrack? ActiveSoundtrack => _soundtrackOn ? _soundtrack : null;

    /// <summary>
    /// The borders drawn on the preview and the exports; <c>null</c> while off. Their Twitter corners
    /// are drawn in the Twitter format only, their setting kept in the others.
    /// </summary>
    private GridBorders? ActiveBorders => !_bordersOn ? null : TwitterCornersApply ? _borders : _borders with { Rounded = false };

    /// <summary>Whether the borders' Twitter corners apply: in the Twitter format only.</summary>
    private bool TwitterCornersApply => _preview.Format == OutputFormat.Twitter;

    /// <summary>Whether the format is as the app starts: Twitter.</summary>
    private bool FormatInitial => _preview.Format == OutputFormat.Twitter && this._preview.Custom is null;

    /// <summary>A Custom field focused: the keys a text field takes are its own.</summary>
    private bool IsEditingCustomField => this._customWidth.ContainsFocus || this._customHeight.ContainsFocus;

    /// <summary>A Custom format field: a number, its bounds set by the mode (<see cref="ShowCustomFields"/>).</summary>
    private static NumericUpDown CustomField() => new()
    {
        Minimum = CustomFormat.MinRatioSide,
        Maximum = CustomFormat.MaxSide,
        Width = 64,
        TextAlign = HorizontalAlignment.Right,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3, 3, 0, 3),
    };

    /// <summary>The tooltip of a Custom field, on its text box and its arrows too.</summary>
    private void SetCustomFieldTip(NumericUpDown field, string tip)
    {
        this._toolTip.SetToolTip(field, tip);
        foreach (Control part in field.Controls)
        {
            this._toolTip.SetToolTip(part, tip);
        }
    }

    /// <summary>The Custom fields' values while unset: a ratio of the PNG native size of the format in force.</summary>
    private CustomFormat CustomDefault() =>
        CustomFormat.RatioOf(this.PngSize(CanvasSizer.MaxLongSide) ?? CanvasSizer.Smallest(this._preview.CanvasRatio));

    /// <summary>
    /// A Custom field changed: <paramref name="committed"/>, its value — arrows, wheel, Enter, focus leaving —
    /// brought back within the bounds against the other field; else its text as typed, applied live only while it
    /// fits as it is, so a number typed digit by digit is never rewritten under the caret. Picks Custom.
    /// </summary>
    private void CustomFieldChanged(bool width, bool committed)
    {
        if (this._showingCustom || this.IsExporting)
        {
            return;
        }

        var field = width ? this._customWidth : this._customHeight;
        var current = this._preview.Custom ?? this.CustomDefault();
        int value;
        if (committed)
        {
            value = (int)field.Value;
        }
        else if (!int.TryParse(field.Text, out value) || !CustomFormat.Fits(value, width ? current.Height : current.Width, current.Exact))
        {
            return;
        }

        this.ApplyCustom(width ? current.WithWidth(value) : current.WithHeight(value), committed);
    }

    /// <summary>The Exact pixels checkbox changed: the fields brought within the new mode's bounds. Picks Custom.</summary>
    private void CustomExactChanged()
    {
        if (this._showingCustom || this.IsExporting)
        {
            return;
        }

        this.ApplyCustom((this._preview.Custom ?? this.CustomDefault()).WithExact(this._customExact.Checked), rewrite: true);
    }

    /// <summary>
    /// A drag of the canvas's edges begins (workfiles/20261104-output-format-edge-drag.md): the canvas's size in
    /// the Custom fields' units is the PNG export's size of the format in force — exact pixels, or the native
    /// size —, the Custom format keeping its mode, a ratio while unset. Nothing while exporting.
    /// </summary>
    private void StartCanvasResize(CanvasResizeStartingEventArgs e)
    {
        this._canvasResizeFrom = null;
        if (this.IsExporting)
        {
            return;
        }

        var pixels = this.PngSize(CanvasSizer.MaxLongSide) ?? CanvasSizer.Smallest(this._preview.CanvasRatio);
        this._canvasResizeFrom = CustomFormat.Of(pixels.Width, pixels.Height, this._preview.Custom?.Exact ?? false);
        e.Pixels = pixels;
    }

    /// <summary>
    /// The canvas dragged to <paramref name="pixels"/>, in the Custom fields' units: the Custom format in force
    /// with them, each side brought within the bounds against the other — the route of the fields themselves.
    /// </summary>
    private void ResizeCanvas(Size pixels)
    {
        if (this._canvasResizeFrom is not { } from || this.IsExporting)
        {
            return;
        }

        this.ApplyCustom(from.WithWidth(pixels.Width).WithHeight(pixels.Height), rewrite: true);
    }

    /// <summary>
    /// The Format tab's Auto button: the separators and the ratio showing the most of the images, every zoom kept
    /// (<see cref="GridPreview.FitFormat"/>), the ratio put in the Custom format — Exact pixels as it was: on, its longer
    /// side kept — then the images still on their arrival zoom shown whole in their new cells. One undo step.
    /// </summary>
    private void FitFormat()
    {
        if (this.IsExporting || this._preview.FitFormat() is not { } ratio)
        {
            return;
        }

        var from = this._preview.Custom ?? this.CustomDefault();
        CustomFormat custom;
        if (from.Exact)
        {
            int longer = Math.Max(from.Width, from.Height);
            custom = ratio >= 1
                ? CustomFormat.Of(longer, (int)Math.Round(longer / ratio), exact: true)
                : CustomFormat.Of((int)Math.Round(longer * ratio), longer, exact: true);
        }
        else
        {
            var simplest = AutoFormat.Simplest(ratio);
            custom = CustomFormat.Of(simplest.Width, simplest.Height, exact: false);
        }

        this.ApplyCustom(custom, rewrite: true);
        this._preview.RefitArrivalZooms();
    }

    /// <summary>
    /// <paramref name="custom"/> in force: acting on a Custom field picks the Custom format (the Format's
    /// <i>acting on any option activates the effect</i>); <paramref name="rewrite"/>, the fields show it at once,
    /// the focused one included.
    /// </summary>
    private void ApplyCustom(CustomFormat custom, bool rewrite)
    {
        this._preview.Custom = custom;
        if (this._preview.Format != OutputFormat.Custom)
        {
            this._preview.Format = OutputFormat.Custom;
            this._preview.Borders = this.ActiveBorders;
        }

        this.UpdateButtons();
        if (rewrite)
        {
            this.ShowCustomFields(all: true);
        }
    }

    /// <summary>
    /// The Custom fields and the Custom thumbnail as the state stands: its values, or, unset, the values its
    /// first pick takes, greyed. A focused field keeps its text unless <paramref name="all"/>: the user is typing.
    /// </summary>
    private void ShowCustomFields(bool all = false)
    {
        var custom = this._preview.Custom ?? this.CustomDefault();
        this._formatStrip.SetCustom(this._preview.Custom, custom.Ratio);
        this._showingCustom = true;
        try
        {
            this._customExact.Checked = custom.Exact;
            foreach (var (field, value) in new[] { (this._customWidth, custom.Width), (this._customHeight, custom.Height) })
            {
                if (all || !field.ContainsFocus)
                {
                    field.Minimum = CustomFormat.MinRatioSide;
                    field.Value = value;
                    field.Minimum = custom.MinSide;
                }

                field.ForeColor = this._preview.Custom is null ? SystemColors.GrayText : SystemColors.WindowText;
            }
        }
        finally
        {
            this._showingCustom = false;
        }
    }

    /// <summary>Whether the borders are as the app starts: off, with their initial settings.</summary>
    private bool BordersInitial => !_bordersOn && _borders == GridBorders.Initial(AppSettings.DefaultBorderColor, _roundedByDefault);

    /// <summary>Whether the soundtrack is in its initial state: no file, off, the level at 100 %.</summary>
    private bool SoundtrackInitial => _soundtrack is null && _soundtrackLevel == 1;

    /// <summary>The fade, <c>null</c> while it is off.</summary>
    private SoundFade? ActiveFade => _fadeOn ? _fade : null;

    /// <summary>Whether the fade is in its initial state: off, 1 s, squared.</summary>
    private bool FadeInitial => !_fadeOn && _fade == SoundFade.Initial;

    /// <summary>
    /// Why the fade does not apply — nothing is heard: no video plays with its sound, and no soundtrack
    /// is on above 0 % — or <c>null</c> when it does.
    /// </summary>
    private string? FadeUnavailable =>
        Animation.Heard(_preview.Images.Concat(this.ActiveBesideCells)).Count > 0 || ActiveSoundtrack is { Level: > 0 }
            ? null
            : Strings.MainFadeUnavailable;

    /// <summary>The seams, <c>null</c> while they are off; the compositor leaves them out while the borders leave a gap.</summary>
    private SeamFade? ActiveSeams => this._seamsOn ? this._seams : null;

    /// <summary>Whether the seams are in their initial state: off, 10 %.</summary>
    private bool SeamsInitial => !this._seamsOn && this._seams == SeamFade.Initial;

    /// <summary>Why the seams do not apply — the borders leave a gap, the cells no longer touch — or <c>null</c> when they do.</summary>
    private string? SeamsUnavailable =>
        this.ActiveBorders is { HasGap: true } ? Strings.MainSeamsUnavailable : null;

    /// <summary>The cascade, <c>null</c> while it is off.</summary>
    private VideoCascade? ActiveCascade => this._cascadeOn ? this._cascade : null;

    /// <summary>Whether the cascade is in its initial state: off, no pause.</summary>
    private bool CascadeInitial => !this._cascadeOn && this._cascade == VideoCascade.Initial;

    /// <summary>Why the cascade does not apply — no video nor animated GIF plays — or <c>null</c> when it does.</summary>
    private string? CascadeUnavailable =>
        this._preview.Images.Any(CascadeSchedule.TakesPart) ? null : Strings.MainCascadeUnavailable;

    /// <summary>A video to export: content that plays, or a soundtrack over stills.</summary>
    /// <remarks>With the surface cascade on, the sequence of surfaces: a video, its stills lasting their duration.</remarks>
    private bool ProducesVideo => HasAnimation || ActiveSoundtrack is not null || (this._surfacesOn && this.HasContent);

    /// <summary>What Copy and Save produce without a format picked from their menu: an MP4 video while a content plays or a soundtrack is on, else a PNG (null).</summary>
    private GridExport.Format? AdaptedFormat => ProducesVideo ? GridExport.Format.Mp4 : null;

    private static string Extension(GridExport.Format? format) => format switch
    {
        GridExport.Format.Mp4 => "mp4",
        GridExport.Format.Gif => "gif",
        _ => "png",
    };

    private static string SaveFilter(GridExport.Format? format) => format switch
    {
        GridExport.Format.Mp4 => Strings.MainSaveFilterMp4,
        GridExport.Format.Gif => Strings.MainSaveFilterGif,
        _ => Strings.MainSaveFilterPng,
    };

    /// <summary>"MP4" or "GIF", as the buttons and the notifications name the format.</summary>
    private static string FormatName(GridExport.Format format) => format == GridExport.Format.Gif ? "GIF" : "MP4";

    /// <summary>
    /// Renders the still: the images as shown, or, for animated content, the page each one shows (a
    /// frozen one, its frame), at full size — no image downscaled, its longer side at most
    /// <paramref name="maxLongSide"/> — off the UI thread, the grid locked meanwhile. Returns null on failure.
    /// </summary>
    private async Task<Bitmap?> RenderStillAsync(int maxLongSide)
    {
        await this.StopTrialsAsync();
        if (!this.EnsureUpscaled())
        {
            return null;
        }

        await this.WaitForCutoutsAsync();
        if (!_preview.Images.Concat(this.ActiveBesideCells).Any(i => i.IsAnimated))
        {
            // Rendered at once on the UI thread, the grid held all the same: its motions and soundtrack stand still.
            this._preview.HoldPlayback();
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                return Compositor.Render(_preview.Images, _preview.ActiveLayout, _preview.CanvasRatio, ActiveBorders, this.ActiveSeams, maxLongSide, this.ActiveLayers, this.ActiveGridBackground, this._preview.ExactSize);
            }
            catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
            {
                this.ShowStatus(Texts.Format(Strings.MainStatusExportFailed, ErrorLog.Describe(ex)), error: true);
                return null;
            }
            finally
            {
                this._preview.ReleasePlayback();
            }
        }

        // The stills are copied here, on the UI thread: a copy failing for want of memory fails like the export.
        GridExport.Job job;
        try
        {
            job = GridExport.Job.Capture(_preview.Images, _preview.ActiveLayout, _preview.CanvasRatio, ActiveBorders, seams: this.ActiveSeams, stillMaxSide: maxLongSide, layers: this.ActiveLayers, background: this.ActiveGridBackground, exact: this._preview.ExactSize);
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusExportFailed, ErrorLog.Describe(ex)), error: true);
            return null;
        }

        using (job)
        {
            BeginExport(Strings.MainStatusRendering, cancellable: false);
            try
            {
                return await Task.Run(() => GridExport.RenderStill(job));
            }
            catch (Exception ex) when (ex is ExternalException or InvalidOperationException or OutOfMemoryException)
            {
                ShowStatus(Texts.Format(Strings.MainStatusExportFailed, ErrorLog.Describe(ex)), error: true);
                return null;
            }
            finally
            {
                EndExport();
            }
        }
    }

    /// <summary>
    /// Writes the MP4 video or the GIF to <paramref name="path"/> off the UI thread, with its progress
    /// and a Cancel button in the status line, the grid locked meanwhile: the contents playing.
    /// Returns null when cancelled or failing.
    /// </summary>
    private async Task<GridExport.Result?> ExportAnimationAsync(string path, GridExport.Format format)
    {
        // A trial render closes the preview's readers too: it ends before the export takes them.
        await this.StopTrialsAsync();
        if (!this.EnsureUpscaled())
        {
            return null;
        }

        await this.WaitForCutoutsAsync();

        // With the surface cascade on, the surfaces one after the other (workfiles/20261106-surface-cascade.md § Export).
        if (this._surfacesOn)
        {
            return await this.ExportSequenceAsync(path, format);
        }

        // The stills are copied here, on the UI thread: a copy failing for want of memory fails like the export.
        GridExport.Job job;
        try
        {
            job = this.CaptureAnimationJob();
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusExportFailed, ErrorLog.Describe(ex)), error: true);
            return null;
        }

        using (job)
        {
            bool gif = format == GridExport.Format.Gif;
            var choice = CurrentExportChoice;
            bool gpu = !gif && choice.UsesGpu(HardwareEncoding.Available);
            this.BeginWriting(path, format);
            var cancellation = BeginExport(gif ? Strings.MainStatusExportingGif0 : Strings.MainStatusExportingVideo0, cancellable: true);
            var clock = Stopwatch.StartNew();
            var progress = new Progress<double>(done =>
            {
                // Reports still queued when the export ends are dropped: they would hide its outcome.
                if (IsExporting)
                {
                    ShowStatus(gif ? Texts.Format(Strings.MainStatusExportingGif, done) : ExportingVideoText(done, clock.Elapsed));
                }
            });
            try
            {
                var result = await Task.Run(() => GridExport.RenderAnimation(job, format, path, progress, cancellation, ExportLogPath(), choice, gpu));
                if (!gif)
                {
                    this.KeepThroughput(choice, gpu, result);
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                ShowStatus(format == GridExport.Format.Gif ? Strings.MainStatusExportCancelledGif : Strings.MainStatusExportCancelledVideo);
                return null;
            }
            catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or OutOfMemoryException)
            {
                // A memory shortage included: Media Foundation's E_OUTOFMEMORY is raised as an OutOfMemoryException,
                // not a COMException (workfiles/20261010-optimisation-lack-of-memory.md § 1).
                string why = ErrorLog.Describe(ex);
                ShowStatus(Texts.Format(Strings.MainStatusExportFailed, why), error: true);
                NotifyIfAway(Texts.Format(Strings.MainNotifyExportFailed, FormatName(format)), why, error: true);
                return null;
            }
            finally
            {
                this.EndWriting();
                EndExport();
            }
        }
    }

    /// <summary>
    /// The grid as an animated export captures it: its contents, layers and background, its global effects, its range;
    /// the stills copied, which may fail for want of memory.
    /// </summary>
    private GridExport.Job CaptureAnimationJob() =>
        GridExport.Job.Capture(_preview.Images, _preview.ActiveLayout, _preview.CanvasRatio, ActiveBorders, ActiveSoundtrack, ActiveFade, this.ActiveSeams, this.ActiveCascade, AppSettings.VideoMaxSide, layers: this.ActiveLayers, background: this.ActiveGridBackground, exact: this._preview.ExactSize, range: this._range);

    /// <summary>
    /// The status line while an MP4 is exported: its progress, the time elapsed and, once it can be told, the time left
    /// (workfiles/20261120-long-video-export-speed.md § The Estimate).
    /// </summary>
    private static string ExportingVideoText(double done, TimeSpan elapsed) =>
        ExportDuration.Left(elapsed, done) is { } left
            ? Texts.Format(Strings.MainStatusExportingVideoTimed, done, DurationText(elapsed), DurationText(left))
            : elapsed >= TimeSpan.FromSeconds(1)
            ? Texts.Format(Strings.MainStatusExportingVideoElapsed, done, DurationText(elapsed))
            : Texts.Format(Strings.MainStatusExportingVideo, done);

    /// <summary>
    /// Where a Debug build logs the memory probe of an animated export
    /// (workfiles/20261010-optimisation-lack-of-memory.md § 3): next to the exported files in the temp
    /// folder, removed with them at the next start; <c>null</c> in a Release build, which only keeps the peak.
    /// </summary>
    private static string? ExportLogPath()
    {
#if DEBUG
        return TempExportPath("log");
#else
        return null;
#endif
    }

    private CancellationToken BeginExport(string message, bool cancellable)
    {
        // The export keeps the settings it starts with: an eyedropper's preview is given back first, a text layer
        // still being drawn put in place.
        this._preview.CancelEyedropper();
        this.FlushTextRender();
        _export = new CancellationTokenSource();
        // The preview stands still while the export runs (workfiles/20261009-playback-controls.md), its
        // readers closed meanwhile: the export's own are the only ones open (workfiles/20261010-optimisation-lack-of-memory.md § 2.1).
        this._preview.SuspendPlayback();
        _preview.Locked = true;
        _layouts.Enabled = false;
        _cancelButton.Visible = cancellable;
        UpdateButtons();
        ShowStatus(message);
        return _export.Token;
    }

    private void EndExport()
    {
        _export?.Dispose();
        _export = null;
        this._preview.ResumePlayback();
        _preview.Locked = false;
        _layouts.Enabled = true;
        _cancelButton.Visible = false;
        UpdateButtons();
        if (_closeAfterExport)
        {
            Close();
        }
    }

    /// <summary>
    /// Raised when an animated export ends — in success or failure — while the window is hidden in the
    /// tray and no window of the app is active: what a notification should say.
    /// </summary>
    public event EventHandler<ExportNotice>? ExportEndedHidden;

    /// <summary>What a notification says of an export that ended while the window was hidden.</summary>
    public sealed record ExportNotice(string Title, string Text, bool Error);

    /// <summary>
    /// Draws attention to an animated export that ended while the user was elsewhere: the taskbar
    /// button flashes until the window comes to the front, or, the window hidden in the tray, the tray
    /// icon notifies. Nothing while a window of the app is active, or when the app is quitting.
    /// </summary>
    private void NotifyIfAway(string title, string text, bool error)
    {
        if (Form.ActiveForm is not null || _closingForGood || _closeAfterExport)
        {
            return;
        }

        if (Visible)
        {
            FlashTaskbar();
        }
        else
        {
            ExportEndedHidden?.Invoke(this, new ExportNotice(title, text, error));
        }
    }

    /// <summary>Flashes the taskbar button until the window comes to the foreground.</summary>
    private void FlashTaskbar()
    {
        var flash = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = Handle,
            Flags = FlashTray | FlashUntilForeground,
        };
        FlashWindowEx(ref flash);
    }

    private const uint FlashTray = 0x2;
    private const uint FlashUntilForeground = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    /// <summary>What a still copy or save produced, for the status line: one frame, no duration, no sound.</summary>
    private static string StillSummary(string done, string format, Size size, long bytes, TimeSpan encoding) =>
        Summary(done, format, size, bytes, 1, TimeSpan.Zero, sound: null, encoding);

    /// <summary>What a video or GIF copy or save produced, for the status line, <paramref name="path"/> being the file written.</summary>
    private static string AnimationSummary(string done, string path, GridExport.Format format, GridExport.Result video, TimeSpan encoding) =>
        Summary(
            done,
            format == GridExport.Format.Gif ? "GIF" : Strings.MainSummaryMp4Video,
            video.Size,
            new FileInfo(path).Length,
            video.Frames,
            video.Length,
            SoundSummary(video),
            encoding,
            video.PeakPrivateBytes,
            format == GridExport.Format.Mp4 ? EncoderSummary(video) : null);

    /// <summary>
    /// Which encoder wrote an MP4 — the CPU's taking over a failing GPU's said so — and its frame rate when not 30 fps
    /// (workfiles/20261120-long-video-export-speed.md).
    /// </summary>
    private static string EncoderSummary(GridExport.Result video)
    {
        string encoder = video.GpuFailed ? Strings.MainSummaryGpuFailed : Texts.Format(Strings.MainSummaryEncoder, video.UsedGpu ? "GPU" : "CPU");
        return video.Rate == FrameRate.Default
            ? encoder
            : $"{encoder} · {Texts.Format(Strings.MainSummaryFrameRate, Texts.Number(video.Rate.PerSecond, "0.##"))}";
    }

    /// <summary>What the last video holds, for the status line and the tooltips — from what was kept, its file not read again.</summary>
    private static string AnimationSummary(string done, LastVideo last) =>
        Summary(
            done,
            last.Format == GridExport.Format.Gif ? "GIF" : Strings.MainSummaryMp4Video,
            last.Video.Size,
            last.Bytes,
            last.Video.Frames,
            last.Video.Length,
            SoundSummary(last.Video),
            last.Encoding,
            last.Video.PeakPrivateBytes,
            last.Format == GridExport.Format.Mp4 ? EncoderSummary(last.Video) : null);

    /// <summary>The files whose sound is in the video, then the ones Windows could not re-encode.</summary>
    private static string SoundSummary(GridExport.Result video)
    {
        static string Names(IEnumerable<string> paths) => string.Join(" + ", paths.Select(Path.GetFileName));
        string failed = video.FailedSounds.Count == 0 ? ""
            : Texts.Format(video.FailedSounds.Count == 1 ? Strings.MainSoundFailedOne : Strings.MainSoundFailedMany, Names(video.FailedSounds));
        return video.MixedSounds.Count == 0
            ? failed.Length == 0 ? Strings.MainSoundNone : Texts.Format(Strings.MainSoundNoneWith, failed)
            : Texts.Format(Strings.MainSoundMixed, Names(video.MixedSounds)) + (failed.Length == 0 ? "" : $" ({failed})");
    }

    /// <summary>
    /// One line for the status line and the tooltips; <paramref name="peakBytes"/>, the most memory the
    /// process held during an animated export, shows when it was sampled
    /// (workfiles/20261010-optimisation-lack-of-memory.md § 3).
    /// </summary>
    private static string Summary(string done, string format, Size size, long bytes, int frames, TimeSpan length, string? sound, TimeSpan encoding, long peakBytes = 0, string? encoder = null)
    {
        var fields = new List<string>
        {
            done,
            format,
            $"{size.Width} × {size.Height}",
            FileSize(bytes),
            Texts.Format(frames == 1 ? Strings.MainFrameCountOne : Strings.MainFrameCountMany, frames),
            Seconds(length),
        };
        if (sound is not null)
        {
            fields.Add(sound);
        }

        fields.Add(Texts.Format(Strings.MainSummaryEncodedIn, Seconds(encoding)));
        if (encoder is not null)
        {
            fields.Add(encoder);
        }

        if (peakBytes > 0)
        {
            fields.Add(Texts.Format(Strings.MainSummaryPeak, FileSize(peakBytes)));
        }

        return string.Join(" · ", fields);
    }

    /// <summary>Binary units: whole kilobytes, then one decimal.</summary>
    private static string FileSize(long bytes)
    {
        string[] units = Strings.FileSizeUnits.Split(' ');
        return bytes switch
        {
            < 1024 => $"{bytes} {Strings.MainSizeByteUnit}",
            < 1024 * 1024 => $"{Texts.Number(bytes / 1024.0, "0")} {units[0]}",
            < 1024L * 1024 * 1024 => $"{Texts.Number(bytes / (1024.0 * 1024), "0.0")} {units[1]}",
            _ => $"{Texts.Number(bytes / (1024.0 * 1024 * 1024), "0.0")} {units[2]}",
        };
    }

    private static string Seconds(TimeSpan time) => time == TimeSpan.Zero ? "0 s" : $"{Texts.Number(time.TotalSeconds, "0.0")} s";

    /// <summary>Videos, GIFs and light JPEGs copied to the clipboard live here: the clipboard holds their path.</summary>
    internal static string TempVideoFolder => Path.Combine(Path.GetTempPath(), "ImageGridFusion");

    private static string TempExportPath(string extension)
    {
        Directory.CreateDirectory(TempVideoFolder);
        string stamp = $"fusion-{DateTime.Now:yyyyMMdd-HHmmss}";
        string path = Path.Combine(TempVideoFolder, $"{stamp}.{extension}");

        // Two exports within a second get distinct files: the clipboard, and the last video, hold the earlier one.
        for (int n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(TempVideoFolder, $"{stamp}-{n}.{extension}");
        }

        return path;
    }

    /// <summary>Removes the videos, GIFs and light JPEGs copied by previous sessions.</summary>
    private static void CleanTempVideos()
    {
        try
        {
            if (!Directory.Exists(TempVideoFolder))
            {
                return;
            }

            foreach (var file in new[] { "*.mp4", "*.gif", "*.jpg", "*.log" }.SelectMany(pattern => Directory.EnumerateFiles(TempVideoFolder, pattern)))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // In use, or protected: left for a later session.
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The temp folder cannot be listed: nothing to clean.
        }
    }

    private bool RefuseWhileExporting()
    {
        if (IsExporting)
        {
            ShowStatus(Strings.MainStatusLockedWhileExporting);
        }

        return IsExporting;
    }

    /// <summary>A remembered folder, or its nearest parent that still exists (a drive unplugged, a folder deleted); null when none does.</summary>
    private static string? ExistingFolder(string? folder)
    {
        for (string? current = folder; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if (Directory.Exists(current))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>A file dialog closed on <paramref name="file"/>: its folder is remembered between sessions, where that dialog opens next.</summary>
    private void RememberFolder(Action<string> save, string file, string dialog)
    {
        if (Path.GetDirectoryName(file) is not { Length: > 0 } folder)
        {
            return;
        }

        try
        {
            save(folder);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusFolderNotSaved, dialog, ex.Message), error: true);
        }
    }

    /// <summary>Opens the settings menu above the ⚙ button, ticked from the settings as they are now.</summary>
    private void ShowSettings()
    {
        _startWithWindows.Checked = StartupRegistration.IsEnabled;
        _twitterCornersDefault.Checked = _roundedByDefault;
        foreach (ToolStripMenuItem item in this._videoSize.DropDownItems)
        {
            item.Checked = (int)item.Tag! == AppSettings.VideoMaxSide;
        }

        // The language saved, which may not be the one in force yet: it applies at the next start.
        foreach (ToolStripMenuItem item in this._language.DropDownItems)
        {
            item.Checked = (string)item.Tag! == AppSettings.Language;
        }

        foreach (ToolStripMenuItem item in _explorerPages.DropDownItems)
        {
            item.Checked = (int)item.Tag! == _explorer.PagesPerLoad;
        }

        int[] steps = AppSettings.ThumbnailStepPercents;
        foreach (ToolStripMenuItem item in this._thumbnailSteps.DropDownItems)
        {
            if (item.Tag is int percent)
            {
                item.Checked = steps.Contains(percent);
            }
        }

        foreach (ToolStripMenuItem item in this._thumbnailWorkers.DropDownItems)
        {
            item.Checked = (int)item.Tag! == AppSettings.ThumbnailWorkers;
        }

        this._thumbnailsPass.Checked = this._explorer.ThumbnailsPass;

        this.SyncGiphySettings();
        this.SyncDownloadHistorySettings();
        this.SyncXAccount();

        foreach (var item in this._explorerGroups.DropDownItems.OfType<ToolStripMenuItem>()
            .SelectMany(item => item.DropDownItems.OfType<ToolStripMenuItem>().Prepend(item)))
        {
            if (item.Tag is string id)
            {
                item.Checked = !this._explorer.PatternsOff.Contains(id);
            }
        }

        foreach (ToolStripMenuItem item in this._guideApproach.DropDownItems)
        {
            item.Checked = (int)item.Tag! == this._preview.GuideApproach;
        }

        this._gapBarsFromCenter.Checked = !this._preview.GapBarsFromEdges;
        this._gapBarsFromEdges.Checked = this._preview.GapBarsFromEdges;

        this._explorerContentSearch.Checked = _explorer.ContentSearch;
        this._rebuildContent.Enabled = _explorer.CanRebuildContent;
        this._faceAnalysis.Checked = this._explorer.FaceAnalysis;
        this._faceGrouping.Enabled = this._explorer.FaceAnalysis;
        foreach (ToolStripMenuItem item in this._faceGrouping.DropDownItems)
        {
            item.Checked = (int)item.Tag! == this._explorer.FaceGroupingLevel;
        }

        this._visualAnalysis.Checked = this._explorer.VisualAnalysis;
        this._similarImages.Enabled = this._explorer.VisualAnalysis;
        foreach (ToolStripMenuItem item in this._similarImages.DropDownItems)
        {
            item.Checked = (int)item.Tag! == this._explorer.SimilarImagesLevel;
        }

        this._captions.Checked = this._explorer.Captions;
        this._frenchSearch.Checked = this._explorer.FrenchSearch;
        this._ocrArrowCurved.Checked = this._explorer.ArrowStyle.Curved;
        foreach (ToolStripMenuItem item in this._ocrArrowThickness.DropDownItems)
        {
            item.Checked = (int)item.Tag! == this._explorer.ArrowStyle.Thickness;
        }

        _settingsMenu.Show(_settingsButton, Point.Empty, ToolStripDropDownDirection.AboveRight);
    }

    private void ToggleStartWithWindows()
    {
        bool enable = !_startWithWindows.Checked;
        try
        {
            StartupRegistration.SetEnabled(enable);
            _startWithWindows.Checked = enable;
        }
        catch (Exception ex) when (StartupRegistration.IsStartupError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusStartWithWindowsFailed, ex.Message), error: true);
        }
    }

    private void UpdateButtons()
    {
        bool any = this.HasContent && !IsExporting;
        _clearButton.Enabled = (_preview.Images.Count > 0 || !SoundtrackInitial || !BordersInitial || !FadeInitial || !this.SeamsInitial || !this.GridBackgroundInitial || !this.CascadeInitial || !this.LayersInitial || !FormatInitial || !this.RangeInitial) && !IsExporting;
        // One system split button each: its main part acts with something to copy, its arrow with the last video too.
        this._copyButton.MainEnabled = any;
        this._saveButton.MainEnabled = any;

        // The main parts name what they produce; the menus force a GIF or a video, pointless when nothing
        // plays — the menus stay open for Copy's light JPEG and their PNG max sizes.
        string format = ProducesVideo ? "MP4" : "PNG";
        _copyButton.Text = Texts.Format(Strings.MainButtonCopyFormat, format);
        _saveButton.Text = Texts.Format(Strings.MainButtonSaveFormat, format);
        // The last video is offered back whatever the grid, an empty one included: the arrows open for it.
        bool last = _lastVideo is not null && !IsExporting;
        this._copyButton.Enabled = any || last;
        _copyGif.Enabled = HasAnimation;
        _copyMp4.Enabled = HasAnimation;
        _copyForSharing.Enabled = any;
        this._copyPngMaxSize.Enabled = any;
        this._savePngMaxSize.Enabled = any;
        this._saveButton.Enabled = any || last;
        _saveGif.Enabled = HasAnimation;
        _saveMp4.Enabled = HasAnimation;
        string lastName = _lastVideo is { } video ? FormatName(video.Format) : Strings.MainLastNameVideo;
        _copyLastButton.Enabled = last;
        _copyLastButton.Text = Texts.Format(Strings.MainButtonCopyLast, lastName);
        _copyLast.Enabled = last;
        _copyLast.Text = _lastVideo is { } kept ? Texts.Format(Strings.MainMenuCopyLastAt, lastName, kept.GeneratedAt) : Strings.MainCopyLastVideo;
        _saveLast.Enabled = last;
        _saveLast.Text = Texts.Format(Strings.MainButtonSaveLast, lastName);
        RefreshLength();
        RefreshLastVideoTooltips();
        this.RefreshPngSizeTooltips();
        this.RefreshOutputReadout();
        UpdateEffects();
        UpdateGlobalEffects();
    }

    /// <summary>A split button of the bottom row: Windows' own, its arrow built in, opening its menu.</summary>
    private static SplitButton SplitMain(string text) => new()
    {
        Text = text,
        AutoSize = true,
    };

    /// <summary>A slider of the options; Control + wheel moves it by <paramref name="controlStep"/>, snapped (5 % for a percentage, 5° for an angle).</summary>
    /// <summary>A button of the fade's curve: its shape drawn, its name in the tooltip; the two in a row are exclusive.</summary>
    private static RadioButton CurveButton() => new()
    {
        AutoSize = true,
        Appearance = Appearance.Button,
        BackColor = SystemColors.Control,
        Anchor = AnchorStyles.Left,
        ImageAlign = ContentAlignment.MiddleCenter,
    };

    private static StepSlider OptionSlider(int minimum, int maximum, int largeChange, int controlStep = (int)WheelSteps.Percent) => new()
    {
        Minimum = minimum,
        Maximum = maximum,
        SmallChange = 1,
        LargeChange = largeChange,
        ControlStep = controlStep,
        TickStyle = TickStyle.None,
        BackColor = SystemColors.Window,

        // Without ticks the thumb sits at the top: a height fitted to it keeps it level with the label.
        AutoSize = false,
        Size = new Size(160, 26),
        Anchor = AnchorStyles.Left,
    };

    internal static string EffectTitle(ImageEffect effect) => effect switch
    {
        ImageEffect.Background => Strings.MainEffectBackground,
        ImageEffect.Crop => Strings.MainEffectCrop,
        ImageEffect.Cutout => Strings.MainEffectCutout,
        ImageEffect.Upscale => Strings.MainEffectUpscale,
        ImageEffect.Zoom => Strings.MainEffectZoom,
        ImageEffect.Animations => Strings.MainEffectAnimations,
        ImageEffect.Rotate => Strings.MainEffectRotate,
        ImageEffect.Flip => Strings.MainEffectFlip,
        ImageEffect.Frames => Strings.MainEffectFrames,
        ImageEffect.Colors => Strings.MainEffectColors,
        ImageEffect.Blur => Strings.MainEffectBlur,
        ImageEffect.Volume => Strings.MainEffectVolume,
        _ => effect.ToString(),
    };

    internal static string GlobalEffectTitle(GlobalEffect effect) => effect switch
    {
        GlobalEffect.Format => Strings.MainGlobalFormat,
        GlobalEffect.Soundtrack => Strings.MainGlobalSoundtrack,
        GlobalEffect.Fade => Strings.MainGlobalFade,
        GlobalEffect.Borders => Strings.MainGlobalBorders,
        GlobalEffect.Seams => Strings.MainGlobalSeams,
        GlobalEffect.GridBackground => Strings.MainGlobalGridBackground,
        GlobalEffect.Cascade => Strings.MainGlobalCascade,
        GlobalEffect.Layers => Strings.MainGlobalLayers,
        GlobalEffect.Surfaces => Strings.MainGlobalSurfaces,
        _ => effect.ToString(),
    };

    /// <summary>A slider of the Colors effect, centered on 0: narrower than the others, so its four fit one row.</summary>
    /// <summary>
    /// The Rotate effect's angle, the whole circle by 1°: 1 px a degree, wider than the others; a click
    /// beside the thumb, or PageUp / PageDown, turns 15°.
    /// </summary>
    private static StepSlider AngleSlider()
    {
        var slider = OptionSlider(-180, 180, 15);
        slider.Width = 360;
        return slider;
    }

    private static StepSlider ColorsSlider(int maximum, int largeChange)
    {
        var slider = OptionSlider(-maximum, maximum, largeChange);
        slider.Width = 90;
        return slider;
    }

    /// <summary>The Colors sliders applied to the selected image, the effect turned on first from its kept settings (RULES.md).</summary>
    private void SetColors()
    {
        this.UpdateColorsLabels();
        this.ChangeLook(ImageEffect.Colors, look => look.WithColors(look.Colors!
            .WithSaturation(this._saturation.Value / 100.0)
            .WithHue(this._hue.Value)
            .WithBrightness(this._brightness.Value / 100.0)
            .WithContrast(this._contrast.Value / 100.0)));
    }

    private void UpdateColorsLabels()
    {
        this._saturationLabel.Text = SignedPercentText(Strings.MainColorSaturation, this._saturation.Value);
        this._hueLabel.Text = HueText(this._hue.Value);
        this._brightnessLabel.Text = SignedPercentText(Strings.MainColorBrightness, this._brightness.Value);
        this._contrastLabel.Text = SignedPercentText(Strings.MainColorContrast, this._contrast.Value);
    }

    private static string SignedPercentText(string name, int percent) => Texts.Format(Strings.MainLabelSignedPercent, name, percent);

    private static string HueText(int degrees) => Texts.Format(Strings.MainLabelHue, degrees);

    /// <summary>A click on a tab shows its options, and activates nothing.</summary>
    private void SelectEffect(ImageEffect effect)
    {
        // Another tab ends a move by the arrows, its guides with it.
        if (effect != this._selectedEffect)
        {
            this._preview.EndKeyPan();
        }

        _selectedEffect = effect;
        UpdateEffects();
    }

    /// <summary>
    /// A click on an icon of the effects strip selects its effect's tab; with Ctrl, it also toggles it as its checkbox does —
    /// an effect on turned off, its settings kept, a struck one turned back on with them
    /// (workfiles/20261120-active-effects-visible.md, Iterations 6 and 7).
    /// </summary>
    private void StripClicked(GridPreview.EffectStripClick click)
    {
        this.SelectEffect(click.Effect);
        if (click.Toggle && this._preview.SelectedImage is not null)
        {
            this.ToggleEffect(click.Effect);
        }
    }

    /// <summary>A click on a tab's checkbox turns its effect on or off, keeping its settings, and selects the tab.</summary>
    private void ToggleEffect(ImageEffect effect)
    {
        _selectedEffect = effect;
        // The Upscale turned on through its window, unless the setting chosen is computed already (workfiles/20261029-image-upscale.md).
        if (effect == ImageEffect.Upscale && this._preview.SelectedImage is { } image && !image.Look.IsActive(effect))
        {
            this.ApplyUpscale(image, this.UpscaleChosen(image));
        }
        else if (_preview.SelectedImage?.Look is { } look && (effect != ImageEffect.Cutout || this.CutoutEngineReady(look, look.TurnOn(effect))))
        {
            _preview.SetSelectedLook(look.IsActive(effect) ? look.TurnOff(effect) : look.TurnOn(effect));
        }

        UpdateEffects();
    }

    /// <summary>The options row's Reset: the selected tab's effect back to its default state, off included.</summary>
    private void ResetSelectedEffect()
    {
        if (_selectedEffect is { } effect && ResetLook(effect) is { } look)
        {
            _preview.SetSelectedLook(look);
        }
    }

    /// <summary>
    /// The tabs row's Reset: every effect of the selected image back to its default state, and every
    /// separator of the grid back to its place in the layout; the selected tab stays.
    /// </summary>
    private void ResetEffects()
    {
        if (ResetLook(effect: null) is { } look)
        {
            _preview.SetSelectedLook(look);
        }

        // A layer has no separator of its own: the grid's stay where they are.
        if (!this._preview.HasLayerSelection)
        {
            _preview.ResetCellSizes();
        }

        UpdateEffects();
    }

    /// <summary>
    /// The look of the selected image once <paramref name="effect"/> is reset, or every effect when
    /// <c>null</c>: the default state of each, the Volume's included — heard at 100 %, the effect off.
    /// </summary>
    private ImageLook? ResetLook(ImageEffect? effect)
    {
        if (_preview.SelectedImage is not { } image)
        {
            return null;
        }

        // On the Grid background's image, its default state: the Background off, its sound muted, Fill pressed
        // (workfiles/20261104-grid-background-image.md § Playback).
        if (this._preview.EditingBackground)
        {
            // Composition's record: the form's own BackgroundImage is its picture.
            return effect is { } reset
                ? Composition.BackgroundImage.DefaultOf(reset, image.Look.Reset(reset), image)
                : Composition.BackgroundImage.DefaultLookFor(image);
        }

        // On a layer, the Background's default state is off: its content's transparency kept (workfiles/20261029-layers.md).
        if (this._preview.HasLayerSelection)
        {
            return effect switch
            {
                null => Layer.DefaultLook,
                ImageEffect.Background => image.Look.Reset(ImageEffect.Background).TurnOff(ImageEffect.Background),
                { } reset => image.Look.Reset(reset),
            };
        }

        // While the Grid background is on, a cell's Background comes back off from its Reset (workfiles/20260926-forced-background.md).
        var cleared = effect is { } one ? image.Look.Reset(one) : ImageLook.None;
        return this._gridBackgroundOn && effect is null or ImageEffect.Background ? cleared.ForceBackgroundOff() : cleared;
    }

    /// <summary>The slider snaps to 100 % near its mark.</summary>
    private void SetZoom() => ApplyZoom(Math.Abs(_zoom.Value) <= 4 ? 1 : Math.Pow(2, _zoom.Value / 100.0));

    /// <summary>
    /// The wheel on the zoom slider: the zoom shown moves onto the next multiple of its step, as on the
    /// cell — 5 %, 1 % with <paramref name="fine"/> Control, coarser above 200 % — applied exactly, the
    /// log scale of the slider being too coarse for it at high zooms.
    /// </summary>
    private void StepZoom(int notches, bool fine)
    {
        if (_preview.SelectedImage?.Look is not { } look)
        {
            return;
        }

        double current = this._preview.SelectedZoom(look.TurnOn(ImageEffect.Zoom));
        double zoom = Math.Clamp(WheelSteps.Zoom(current * 100, notches, fine) / 100, ImageLook.MinZoom, ImageLook.MaxZoom);
        _syncingEffects = true;
        _zoom.Value = Math.Clamp((int)Math.Round(Math.Log2(zoom) * 100), _zoom.Minimum, _zoom.Maximum);
        _syncingEffects = false;
        ApplyZoom(zoom);
    }

    /// <summary>
    /// A fit mode's button: the image put in that mode, the other one left; the pressed one unpressed
    /// leaves the mode, the zoom kept as it was shown.
    /// </summary>
    private void SetZoomFit(ZoomFit fit)
    {
        if (this._preview.SelectedImage?.Look is not { } look)
        {
            return;
        }

        // Acting on an option turns its effect on, from the settings it kept (RULES.md).
        var zoomed = look.TurnOn(ImageEffect.Zoom);
        this._preview.SetSelectedLook(zoomed);
        this._preview.FitSelected(zoomed.ZoomFit == fit ? ZoomFit.None : fit);
    }

    private void ApplyZoom(double zoom)
    {
        _zoomLabel.Text = Texts.Format(Strings.MainLabelZoom, zoom * 100);
        if (!_syncingEffects && _preview.SelectedImage?.Look is { } look)
        {
            // Acting on an option turns its effect on, from the settings it kept (RULES.md).
            _preview.SetSelectedLook(look.TurnOn(ImageEffect.Zoom));
            _preview.ZoomSelected(zoom);
        }
    }

    /// <summary>
    /// Every option slider's caption opens the field typing its value, in the unit it shows (RULES.md § Options
    /// Toolbar › Typed Values, workfiles/20261105-slider-exact-value.md). The fills' Angle and second Opacity attach
    /// in <see cref="FillControls"/>; the Frames' starting point and trim have fields of their own.
    /// </summary>
    private void AttachValueFields()
    {
        ValueField.Attach(this._zoomLabel, this._zoom, SliderValue.Zoom(this.ApplyTypedZoom));
        ValueField.Attach(this._motionCycleLabel, this._motionCycle, SliderValue.Negated);
        ValueField.Attach(this._angleLabel, this._angle, SliderValue.Angle);
        ValueField.Attach(this._speedLabel, this._speed, SliderValue.Scaled(FramesEffect.SpeedStep));
        ValueField.Attach(this._saturationLabel, this._saturation, SliderValue.Plain);
        ValueField.Attach(this._hueLabel, this._hue, SliderValue.Angle);
        ValueField.Attach(this._brightnessLabel, this._brightness, SliderValue.Plain);
        ValueField.Attach(this._contrastLabel, this._contrast, SliderValue.Plain);
        ValueField.Attach(this._blurIntensityLabel, this._blurIntensity, SliderValue.Plain);
        ValueField.Attach(this._cutoutGrowLabel, this._cutoutGrow, SliderValue.Scaled(CutoutEffect.MaxEdge));
        ValueField.Attach(this._cutoutSoftenLabel, this._cutoutSoften, SliderValue.Scaled(CutoutEffect.MaxEdge));
        ValueField.Attach(this._cutoutToleranceLabel, this._cutoutTolerance, SliderValue.Plain);
        ValueField.Attach(this._cutoutGapsLabel, this._cutoutGaps, SliderValue.Scaled(CutoutEffect.MaxGap));
        foreach (var (slider, label) in this._cutoutAmounts.Values)
        {
            ValueField.Attach(label, slider, SliderValue.Plain);
        }

        ValueField.Attach(this._volumeLabel, this._volume, SliderValue.Plain);
        ValueField.Attach(this._backgroundOpacityLabel, this._backgroundOpacity, SliderValue.Plain);
        ValueField.Attach(this._backgroundEdgeOpacityLabel, this._backgroundEdgeOpacity, SliderValue.Plain);
        ValueField.Attach(this._backgroundBlendLabel, this._backgroundBlend, SliderValue.Plain);
        ValueField.Attach(this._soundtrackVolumeLabel, this._soundtrackVolume, SliderValue.Plain);
        ValueField.Attach(this._fadeDurationLabel, this._fadeDuration, SliderValue.Scaled(0.1));
        ValueField.Attach(this._bordersThicknessLabel, this._bordersThickness, SliderValue.Scaled(0.1));
        ValueField.Attach(this._bordersOpacityLabel, this._bordersOpacity, SliderValue.Plain);
        ValueField.Attach(this._seamsDepthLabel, this._seamsDepth, SliderValue.Plain);
        ValueField.Attach(this._cascadePauseLabel, this._cascadePause, SliderValue.Scaled(0.1));
        ValueField.Attach(this._gridBackgroundOpacityLabel, this._gridBackgroundOpacity, SliderValue.Plain);
        ValueField.Attach(this._backgroundImageOpacityLabel, this._backgroundImageOpacity, SliderValue.Plain);
        ValueField.Attach(this._backgroundImageZoomLabel, this._backgroundImageZoom, SliderValue.Zoom(this.ApplyTypedBackgroundImageZoom));
        ValueField.Attach(this._layerColorOpacityLabel, this._layerColorOpacity, SliderValue.Plain);
        ValueField.Attach(this._layerOutlineOpacityLabel, this._layerOutlineOpacity, SliderValue.Plain);
        ValueField.Attach(this._layerOutlineWidthLabel, this._layerOutlineWidth, SliderValue.Plain);
        ValueField.Attach(this._layerBackgroundOpacityLabel, this._layerBackgroundOpacity, SliderValue.Plain);
        ValueField.Attach(this._layerShadowOpacityLabel, this._layerShadowOpacity, SliderValue.Plain);
        ValueField.Attach(this._layerShadowSizeLabel, this._layerShadowSize, SliderValue.Plain);
    }

    /// <summary>
    /// A zoom typed in the Zoom effect's field, applied exactly as the slider's wheel does — the log scale of the
    /// slider too coarse for it — the thumb rounded to it.
    /// </summary>
    private void ApplyTypedZoom(double zoom)
    {
        zoom = Math.Clamp(zoom, ImageLook.MinZoom, ImageLook.MaxZoom);
        this._syncingEffects = true;
        this._zoom.Value = Math.Clamp((int)Math.Round(Math.Log2(zoom) * 100), this._zoom.Minimum, this._zoom.Maximum);
        this._syncingEffects = false;
        this.ApplyZoom(zoom);
    }

    /// <summary>
    /// Control + wheel on a Frames slider — the starting point, a trim bound: it moves by 5 % of the
    /// frames the slider covers, snapped onto the multiples of 5 % of its course, at least one frame per notch.
    /// </summary>
    private void StepFrames(StepSlider slider, int notches)
    {
        int count = slider.Maximum - slider.Minimum + 1;
        double at = WheelSteps.Snap((slider.Value - slider.Minimum) * 100.0 / count, WheelSteps.Percent, notches);
        slider.Value = WheelSteps.Within(slider.Value, slider.Minimum + (int)Math.Round(at * count / 100), notches, slider.Minimum, slider.Maximum);
    }

    /// <summary>A field of the Frames options holds the focus: it keeps the editing keys (RULES.md § Undo History).</summary>
    private bool IsEditingFrameField => this._framesField.IsEditing || this._trimFromField.IsEditing || this._trimToField.IsEditing
        || this._rangeStartField.IsEditing || this._rangeEndField.IsEditing || this._soundtrackFromField.IsEditing || this._soundtrackToField.IsEditing;

    /// <summary>The frames, or pages, of the selected image's content; 1 without one.</summary>
    private int FrameCount => this._preview.SelectedImage?.Pages?.Count ?? 1;

    private void SetAngle()
    {
        this._angleLabel.Text = AngleText(this._angle.Value);
        this.ChangeLook(ImageEffect.Rotate, look => look.WithAngle(this._angle.Value));
    }

    private static string AngleText(int degrees) => Texts.Format(Strings.MainLabelAngle, degrees);

    private static string CycleText(int seconds) => Texts.Format(Strings.MainLabelBackAndForth, seconds);

    /// <summary>Changes the settings of the Animations effect, turning it on first (RULES.md).</summary>
    private void ChangeMotion(Func<MotionEffect, MotionEffect> change) =>
        this.ChangeLook(ImageEffect.Animations, look => look.Motion is { } motion ? look.WithMotion(change(motion)) : look);

    private static string VolumeText(int percent) => Texts.Format(Strings.MainLabelVolume, percent);

    /// <summary>Not frozen, the slider sets where the content starts playing; frozen, the frame it shows.</summary>
    private void ChangeFrames(Func<FramesEffect, FramesEffect> change)
    {
        UpdateFramesLabel();
        ChangeLook(ImageEffect.Frames, look => look.Frames is { } frames ? look.WithFrames(change(frames)) : look);
    }

    /// <summary>
    /// The starting point's caption, and its value: in its fields for a video or a GIF, kept in step
    /// with the sliders; as a label for the pages of a PDF or a text.
    /// </summary>
    private void UpdateFramesLabel()
    {
        var pages = _preview.SelectedImage?.Pages;
        this._framesCaption.Text = _freeze.Checked ? Strings.MainFramesFrozenOn : Strings.MainFramesStartsAt;
        _framesLabel.Text = pages is null ? "" : pages.Label(Math.Clamp(_frames.Value, 0, pages.Count - 1));
        this._framesField.Set(this._frames.Value, this._frames.Minimum, this._frames.Maximum);
        this._trimFromField.Set(this._trimFrom.Value, this._trimFrom.Minimum, this._trimTo.Value);
        this._trimToField.Set(this._trimTo.Value, this._trimFrom.Value, this._trimTo.Maximum);

        // A frozen content plays nothing: its speed is kept for when it plays again.
        this._speedLabel.Text = Texts.Format(Strings.MainLabelSpeed, FramesEffect.SpeedText(this._speed.Value * FramesEffect.SpeedStep));
        this._speed.Enabled = !this._freeze.Checked;
    }

    /// <summary>A ratio button: the kept part reshaped to it around its center, or freed.</summary>
    private void SetCropRatio(double? ratio)
    {
        if (_preview.SelectedImage is { } image)
        {
            ChangeLook(ImageEffect.Crop, look => look.Crop is { } crop ? look.WithCrop(crop.WithRatio(ratio, look, image.Bitmap.Size)) : look);
        }
    }

    /// <summary>The 100 % button: the kept part becomes the whole image, its ratio freed.</summary>
    private void SetCropWhole() =>
        this.ChangeLook(ImageEffect.Crop, look => look.Crop is { } crop ? look.WithCrop(crop.Whole()) : look);

    /// <summary>Why the Crop's Keep cannot make the kept part the selected cell's image; <c>null</c> when it can.</summary>
    private string? CropKeepRefusal(SourceImage? image) =>
        image is null ? Strings.MainCropKeepNoCell
        : this._preview.HasLayerSelection ? Strings.MainCropKeepLayer
        : image.Pages is not null ? Strings.MainCropKeepStills
        : image.Look.Crop is null ? Strings.MainCropKeepCropOff
        : null;

    /// <summary>
    /// The Crop's Keep: the kept part of the image as loaded becomes the cell's image — no orientation, color nor any
    /// effect drawn into it — its look carried over as effects but the Crop and the Cutout, back to their defaults, and
    /// the Upscale, turned off; named after the file it was cut from (workfiles/20261029-image-upscale.md § Crop to a New
    /// Image).
    /// </summary>
    private void KeepCrop()
    {
        if (this.IsExporting || this._preview.SelectedImage is not { } image || this.CropKeepRefusal(image) is not null || image.Look.Crop is not { } crop)
        {
            return;
        }

        var part = crop.Pixels(image.Bitmap.Size);
        var kept = new Bitmap(Math.Max(1, part.Width), Math.Max(1, part.Height), PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(kept);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(image.Bitmap, new Rectangle(Point.Empty, kept.Size), part, GraphicsUnit.Pixel);
        }
        catch
        {
            kept.Dispose();
            throw;
        }

        var look = image.Look.Reset(ImageEffect.Crop).Reset(ImageEffect.Cutout);
        this._preview.ReplaceSelectedCell(new SourceImage(kept, filePath: null)
        {
            CroppedFrom = image.FilePath ?? image.CroppedFrom,
            Look = look.IsActive(ImageEffect.Upscale) ? look.TurnOff(ImageEffect.Upscale) : look,
        });
        this.ShowStatus(Texts.Format(Strings.MainStatusKeepCrop, kept.Width, kept.Height));
    }

    /// <summary>
    /// The Cutout's modes: Subject brings the main subject back; Pick turns the effect on and waits for a
    /// click on the selected cell — a layer is picked on in its edit view.
    /// </summary>
    private void PickCutoutMode(CutoutMode mode)
    {
        if (mode != CutoutMode.Picked)
        {
            this._preview.CancelCutoutPick();
            this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(mode == CutoutMode.Plain ? look.Cutout!.WithPlain() : look.Cutout!.WithSubject()));
            return;
        }

        this.ChangeLook(ImageEffect.Cutout, look => look);
        if (this._preview.SelectedImage?.Look.IsActive(ImageEffect.Cutout) == true)
        {
            this._preview.ArmCutoutPick();
            this._cutoutMode.Armed = this._preview.CutoutPickArmed;
        }
    }

    private static string AmountText(CutoutBackground treatment, int value) => treatment switch
    {
        CutoutBackground.Opacity => Texts.Format(Strings.MainLabelOpacity, value),
        CutoutBackground.Color => Texts.Format(Strings.MainLabelColor, value),
        CutoutBackground.Blur => Texts.Format(Strings.MainLabelBlur, value),
        _ => Texts.Format(Strings.MainLabelPixels, value),
    };

    /// <summary>A slider of the Cutout's options, narrower than the others: its two lines hold seven of them.</summary>
    private static StepSlider CutoutSlider(int minimum, int maximum)
    {
        var slider = OptionSlider(minimum, maximum, 10);
        slider.Width = 110;
        return slider;
    }

    /// <summary>
    /// The mask's color routes: the part left out follows the color shown, the Color treatment and the effect on
    /// meanwhile; the color taken turns them on as any option does, a cancel gives the cell its look back (RULES.md
    /// § Color Options). None while the Cutout cannot be turned on.
    /// </summary>
    private ColorRoute? CutoutRoute()
    {
        if (this.IsExporting || this._preview.SelectedImage is not { } image || !this.CutoutEngineReady(image.Look, image.Look.TurnOn(ImageEffect.Cutout)))
        {
            return null;
        }

        var original = image.Look;
        var on = original.TurnOn(ImageEffect.Cutout);
        return new ColorRoute(
            on.Cutout!.Color,
            color => this._preview.SetSelectedLook(on.WithCutout(on.Cutout!.WithTreatment(CutoutBackground.Color, on: true).WithColor(color))),
            () =>
            {
                if (this._preview.SelectedImage == image)
                {
                    this._preview.SetSelectedLook(original);
                }
            },
            color => this.ChangeLook(ImageEffect.Cutout, look => look.WithCutout(look.Cutout!.WithTreatment(CutoutBackground.Color, on: true).WithColor(color))));
    }

    private static string GrowText(int value) => Texts.Format(Strings.MainLabelGrow, value * CutoutEffect.MaxEdge);

    private static string SoftenText(int value) => Texts.Format(Strings.MainLabelSoften, value * CutoutEffect.MaxEdge);

    private static string ToleranceText(int value) => Texts.Format(Strings.MainLabelTolerance, value);

    private static string GapsText(int value) => Texts.Format(Strings.MainLabelGaps, value * CutoutEffect.MaxGap);

    /// <summary>
    /// Whether the Cutout can go from <paramref name="before"/> to <paramref name="after"/>: in a mode
    /// needing no engine (the plain background), already on in one needing it, or its engine installed — else the
    /// Component updates window opened on it, the change not made, as a global effect's file picker
    /// cancelled (RULES.md § Global Toolbar).
    /// </summary>
    private bool CutoutEngineReady(ImageLook before, ImageLook after)
    {
        if (after.Cutout?.NeedsEngine != true || (before.IsActive(ImageEffect.Cutout) && before.Cutout!.NeedsEngine)
            || CutoutEngineFiles.IsAvailable || this.OfferCutoutEngineDownload())
        {
            return true;
        }

        this.UpdateEffects();
        return false;
    }

    /// <summary>
    /// The cutout engine missing for the Cutout's mode: the Component updates window opened on its rows, the Cutout left
    /// off. Returns false: the change is not made (workfiles/20261102-component-update-verification.md § Components Window).
    /// </summary>
    private bool OfferCutoutEngineDownload()
    {
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.CutoutSubject, ComponentRegistry.CutoutPick, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedCutoutEngine));
        return false;
    }

    /// <summary>
    /// The cut-outs an export draws, waited for before it captures the grid — locked meanwhile, the status
    /// line saying so; one that fails is drawn uncut (workfiles/20261029-cutout.md § While a Mask Is Computed).
    /// </summary>
    private async Task WaitForCutoutsAsync()
    {
        var images = this._preview.Images.Concat(this.ActiveBesideCells).ToList();
        if (!images.Any(i => i.CutoutPending && (CutoutEngineFiles.IsAvailable || i.Look.Cutout?.NeedsEngine == false)))
        {
            return;
        }

        this.BeginExport(Strings.MainStatusCuttingOutImages, cancellable: false);
        try
        {
            await this._cutouts.WhenReadyAsync(images);
        }
        finally
        {
            this.EndExport();
        }
    }

    /// <summary>The upscale engine's <paramref name="model"/> missing: the Component updates window opened on its rows.</summary>
    private void OfferUpscaleEngine(UpscaleModel model) =>
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(model == UpscaleModel.Fast ? ComponentRegistry.UpscaleFast : ComponentRegistry.Upscale, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Texts.Format(Strings.MainNeedUpscaleEngine, model == UpscaleModel.Fast ? Strings.MainUpscaleModelFast : Strings.MainUpscaleModelQuality)));

    /// <summary>
    /// Turns the Upscale on for <paramref name="image"/> with <paramref name="setting"/>: at once when the image holds its
    /// enlargement already, else once the Upscale window has computed it — the engine's model installed first. Returns
    /// whether the image now holds it (workfiles/20261029-image-upscale.md § Upscale Window).
    /// </summary>
    private bool ApplyUpscale(SourceImage image, UpscaleEffect setting)
    {
        if (this.IsExporting || image.IsDisposed || !image.Upscales || !UpscaleEffect.Fits(image.UpscaleSize, setting.Factor))
        {
            return false;
        }

        if (!image.HasUpscale(setting))
        {
            if (!UpscaleEngineFiles.IsAvailable(setting.Model))
            {
                this.OfferUpscaleEngine(setting.Model);
                this.UpdateEffects();
                return false;
            }

            string name = image.FilePath is { } path ? Path.GetFileName(path)
                : image.CroppedFrom is { } from ? Texts.Format(Strings.MainUpscaleNameCrop, Path.GetFileNameWithoutExtension(from))
                : Strings.MainUpscaleNameCell;
            using var window = new UpscaleWindow(image, setting, this._upscales, name);
            if (window.ShowDialog(this) != DialogResult.OK || image.IsDisposed || !image.HasUpscale(setting))
            {
                this.UpdateEffects();
                return false;
            }
        }

        this._preview.SetLookOf(image, image.Look.TurnOn(ImageEffect.Upscale).WithUpscale(setting));
        this.UpdateEffects();
        return true;
    }

    /// <summary>
    /// A Copy or a Save of the grid draws no image whose Upscale is on without its enlargement: the Upscale window opens
    /// for each first. Returns false when one is cancelled — the Copy or the Save is then cancelled too
    /// (workfiles/20261029-image-upscale.md § Drawn Bitmap). A text layer still being drawn is put in place first, in
    /// full (workfiles/20261105-text-layer-typing-refresh.md): every export route goes through here.
    /// </summary>
    private bool EnsureUpscaled()
    {
        this.FlushTextRender();
        foreach (var image in this._preview.Images.Concat(this.ActiveBesideCells).Where(i => i.UpscalePending).ToList())
        {
            if (!this.ApplyUpscale(image, image.Look.Upscale!))
            {
                this.ShowStatus(Strings.MainStatusCopyCancelledUpscale, error: true);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The setting the Upscale options show chosen: the selected image's — applied while it is on, kept otherwise —
    /// until a thumbnail picks another, the Upscale button or the checkbox applying it.
    /// </summary>
    private UpscaleEffect UpscaleChosen(SourceImage image)
    {
        var applied = image.Look.TurnOn(ImageEffect.Upscale).Upscale!;
        if (this._upscaleChoice is not { } choice || choice.Image != image || choice.Applied != applied)
        {
            this._upscaleChoice = (image, applied, applied);
        }

        return this._upscaleChoice!.Value.Chosen;
    }

    /// <summary>
    /// Why the Upscale cannot enlarge <paramref name="image"/>, or not every way: the content it does not apply to, else each
    /// factor refused with the size it would make; empty when every factor is possible (workfiles/20261029-image-upscale.md
    /// § Effect and Options).
    /// </summary>
    private static string UpscaleReason(SourceImage image)
    {
        if (!image.Upscales)
        {
            return Unavailable(ImageEffect.Upscale, image) ?? "";
        }

        // The smallest factor refused tells it all: the larger ones are refused with it.
        var size = image.UpscaleSize;
        var refused = UpscaleEffect.Factors.Where(factor => !UpscaleEffect.Fits(size, factor)).ToList();
        if (refused.Count == 0)
        {
            return "";
        }

        int first = refused[0];
        string make = Texts.Format(Strings.MainUpscaleTooLargeMake, first, size.Width * first, size.Height * first, CanvasSizer.MaxLongSide);
        return refused.Count == UpscaleEffect.Factors.Count ? Texts.Format(Strings.MainUpscaleTooLarge, make) : make;
    }

    /// <summary>A thumbnail of the Upscale options picked: the setting chosen changes, nothing is computed nor turned on.</summary>
    private void ChooseUpscale(Func<UpscaleEffect, UpscaleEffect> change)
    {
        if (this._syncingEffects || this._preview.SelectedImage is not { } image)
        {
            return;
        }

        var chosen = change(this.UpscaleChosen(image));
        this._upscaleChoice = (image, this._upscaleChoice!.Value.Applied, chosen);
        this.UpdateEffects();
    }

    /// <summary>
    /// Save… on a cell holding a downloaded content: its file copied where the user chooses — the explorer's dialog —
    /// then adopted by the cell, so a heart or a preset made afterwards points to the file kept, not to the temp one
    /// emptied at the next start (workfiles/20261107-save-downloaded-content.md § Cells).
    /// </summary>
    private async Task SaveDownloadedAsync(SourceImage image, bool toDefaultFolder = false)
    {
        if (this.RefuseWhileExporting() || image.IsDisposed || image.FilePath is not { } path)
        {
            return;
        }

        // Save to <folder> adopts its copy the same way (workfiles/20261121-save-to-default-folder.md).
        string? saved = toDefaultFolder
            ? await this._explorer.SaveToDefaultFolderAsync(path)
            : await this._explorer.SaveDownloadedAsync(path);
        if (saved is not null && !image.IsDisposed)
        {
            image.AdoptFile(saved);
            this._preview.RefreshSourceName();
        }
    }

    /// <summary>
    /// Save upscaled image…: the image enlarged by its Upscale, whole — cut out while its Cutout is on — written where the
    /// user chooses, a still as a PNG, an animated GIF as an animated GIF of its enlarged frames; the cell untouched.
    /// Offered once the enlargement is computed (workfiles/20261029-image-upscale.md § Save Upscaled Image).
    /// </summary>
    private async Task SaveUpscaledAsync(SourceImage image)
    {
        if (this.RefuseWhileExporting() || image.IsDisposed || image.Look.Upscale is not { } upscale || image.UpscalePending)
        {
            return;
        }

        bool animated = image.Pages is not null;
        string extension = animated ? ".gif" : ".png";
        using (var dialog = new SaveFileDialog
        {
            Filter = animated ? Strings.MainSaveFilterAnimatedGif : Strings.MainSaveFilterPng,
            DefaultExt = extension,
            FileName = $"{(image.FilePath is { } file ? Path.GetFileNameWithoutExtension(file)
                : image.CroppedFrom is { } from ? Path.GetFileNameWithoutExtension(from) + "-crop"
                : "upscaled")}-x{upscale.Factor}{extension}",
            InitialDirectory = this._explorer.SaveFolder,
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            string target = dialog.FileName;
            if (image.CutoutPending)
            {
                this.BeginExport(Strings.MainStatusCuttingOutImage, cancellable: false);
                try
                {
                    await this._cutouts.WhenReadyAsync([image]);
                }
                finally
                {
                    this.EndExport();
                }
            }

            if (image.IsDisposed || image.Look.Upscale != upscale || image.UpscalePending)
            {
                this.ShowStatus(Strings.MainStatusUpscaledNotReady, error: true);
                return;
            }

            try
            {
                Size size;
                if (image.DrawnPages is UpscaledPages pages)
                {
                    size = await Task.Run(() => WriteUpscaledGif(pages, target));
                }
                else
                {
                    using var copy = new Bitmap(image.DrawnBitmap);
                    size = copy.Size;
                    await Task.Run(() => copy.Save(target, ImageFormat.Png));
                }

                this.ShowStatus(Texts.Format(Strings.MainStatusSavedUpscaled, Path.GetFileName(target), size.Width, size.Height, upscale.Describe()), savedFile: target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or OutOfMemoryException or ArgumentException)
            {
                this.ShowStatus(Texts.Format(Strings.MainStatusSaveFailed, ErrorLog.Describe(ex)), error: true);
            }
        }
    }

    /// <summary>Writes a GIF's enlarged frames as an animated GIF at <paramref name="path"/>, each with its own delay; returns its size.</summary>
    private static Size WriteUpscaledGif(UpscaledPages pages, string path)
    {
        Size size;
        using (var first = pages.Render(0))
        {
            size = first.Size;
        }

        using var encoder = GifEncoder.Create(path, size);
        for (int page = 0; page < pages.Count; page++)
        {
            using var frame = pages.Render(page);
            var start = pages.TimeOf(page);
            var end = page + 1 < pages.Count ? pages.TimeOf(page + 1) : pages.LoopDuration;
            encoder.WriteFrame(frame, start, end - start);
        }

        encoder.Finish();
        return size;
    }

    private void SetBlurKind(BlurKind kind) =>
        ChangeLook(ImageEffect.Blur, look => look.Blur is { } blur ? look.WithBlur(blur.WithKind(kind)) : look);

    private void SetBlurIntensity()
    {
        _blurIntensityLabel.Text = Texts.Format(Strings.MainLabelIntensity, _blurIntensity.Value);
        ChangeLook(ImageEffect.Blur, look => look.Blur is { } blur ? look.WithBlur(blur.WithIntensity(_blurIntensity.Value / 100.0)) : look);
    }

    private static string OpacityText(int percent) => Texts.Format(Strings.MainLabelOpacity, percent);

    /// <summary>The icon before a color's opacity slider, drawn at the monitor's DPI with the effects' icons.</summary>
    private static PictureBox OpacityIcon() => new() { SizeMode = PictureBoxSizeMode.CenterImage, Anchor = AnchorStyles.Left };

    private static string BlendText(int percent) => Texts.Format(Strings.MainLabelBlend, percent);

    private static string EdgeOpacityText(int percent) => Texts.Format(Strings.MainLabelEdges, percent);

    /// <summary>A line of options inside an options row, as tall and wide as its controls.</summary>
    private static FlowLayoutPanel OptionLine() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = false,
        Margin = Padding.Empty,
        Anchor = AnchorStyles.Left,
    };

    /// <summary>
    /// The Background's color routes: the selected cell's background follows the color shown, the Background on
    /// meanwhile; the color taken leaves the automatic mode — Automatic color unchecked, the Background on — and a
    /// cancel gives the cell its look back (workfiles/20261021-color-eyedropper.md).
    /// </summary>
    private ColorRoute? BackgroundRoute()
    {
        if (this.IsExporting || this._preview.SelectedImage is not { } image)
        {
            return null;
        }

        var original = image.Look;
        var on = original.TurnOn(ImageEffect.Background);
        return new ColorRoute(
            this.BackgroundShown(on.Background!),
            color => this._preview.SetSelectedLook(on.WithBackground(on.Background!.WithColor(color))),
            () =>
            {
                if (this._preview.SelectedImage == image)
                {
                    this._preview.SetSelectedLook(original);
                }
            },
            color => this.ChangeLook(ImageEffect.Background, look => look.WithBackground(look.Background!.WithColor(color))));
    }

    /// <summary>
    /// The Borders' color routes: the borders follow the color shown, turned on meanwhile; the color taken turns
    /// them on and is remembered (<see cref="SetBorderColor"/>), a cancel gives them back as they were.
    /// </summary>
    private ColorRoute? BordersRoute()
    {
        if (this.IsExporting)
        {
            return null;
        }

        var (borders, on) = (this._borders, this._bordersOn);
        return new ColorRoute(
            borders.Color,
            color =>
            {
                this._borders = borders with { Color = color };
                this._bordersOn = true;
                this.ApplyBorders();
            },
            () =>
            {
                this._borders = borders;
                this._bordersOn = on;
                this.ApplyBorders();
            },
            this.SetBorderColor);
    }

    /// <summary>
    /// A color option's routes, given by its owner to the eyedropper and to the color dialog alike: the color in
    /// use, showing a color without taking it, the option back as it was, the color taken — one undo step
    /// (RULES.md § Color Options).
    /// </summary>
    private sealed record ColorRoute(Color Current, Action<Color> Preview, Action Restore, Action<Color> Take);

    /// <summary>
    /// The standard color dialog on the option's color, followed live while it is open — a gesture, so that it is
    /// one undo step: OK takes the color shown, a cancel gives the option back as it was
    /// (workfiles/20261029-eyedropper-ergonomics.md § Live Color Dialog).
    /// </summary>
    private void PickColor(ColorRoute? route)
    {
        if (route is null)
        {
            return;
        }

        bool previewed = false;
        Color? chosen;
        this._preview.ColorDialogOpen = true;
        try
        {
            chosen = this._colorDialog.Show(this, route.Current, color =>
            {
                previewed = true;
                route.Preview(color);
            });
        }
        finally
        {
            this._preview.ColorDialogOpen = false;
        }

        if (chosen is { } color)
        {
            route.Take(color);
        }
        else if (previewed)
        {
            route.Restore();
        }
    }

    /// <summary>
    /// Arms the preview's eyedropper for a color option at its sample, its button pressed meanwhile: the route's
    /// preview shows a color read, its restore the option as it was; a pick has it take the color — one undo
    /// step — and the dialog's custom colors get it.
    /// </summary>
    private void ArmEyedropper(ColorSplitButton button, ColorRoute? route)
    {
        if (route is null)
        {
            return;
        }

        var (preview, restore, take) = (route.Preview, route.Restore, route.Take);
        button.Armed = true;
        this._preview.ArmEyedropper(
            button.Sample,
            color =>
            {
                if (color is { } shown)
                {
                    preview(shown);
                }
                else
                {
                    restore();
                }
            },
            color =>
            {
                // Taken over the color previewed, without restoring first: the cell is drawn once.
                button.Armed = false;
                take(color);
                this._colorDialog.Add(color);
            },
            () =>
            {
                button.Armed = false;
                restore();
            });
    }

    /// <summary>The color in use: its From's — the automatic one of the selected cell, black, white or the chosen one.</summary>
    private Color BackgroundShown(BackgroundEffect background) =>
        background.FirstFor(background.Automatic ? this._preview.SelectedAutomaticBackground ?? Color.White : Color.White);

    /// <summary>The color button's swatch, drawn again only when the color changes: the options follow every move.</summary>
    private void ShowBackgroundColor(Color color)
    {
        color = Color.FromArgb(255, color);
        if (color != this._backgroundSwatchColor)
        {
            this._backgroundSwatchColor = color;
            this.SetSwatch(this._backgroundColor.Dialog, color);
        }
    }

    /// <summary>
    /// Applies an option of <paramref name="effect"/> to the selected image, turning the effect on from
    /// the settings it kept (RULES.md); not while the options follow the image.
    /// </summary>
    private void ChangeLook(ImageEffect effect, Func<ImageLook, ImageLook> change)
    {
        if (!_syncingEffects && _preview.SelectedImage?.Look is { } look && change(look.TurnOn(effect)) is var changed
            && (effect != ImageEffect.Cutout || this.CutoutEngineReady(look, changed)))
        {
            _preview.SetSelectedLook(changed);
        }
    }

    /// <summary>
    /// Shows the effects of the selected image: a checkbox checked per effect on, the options of the
    /// selected tab — the kept settings of an effect that is off — and the blur's bars while it is on.
    /// With no cell selected, or during an export, both rows are disabled.
    /// </summary>
    private void UpdateEffects()
    {
        var image = _preview.SelectedImage;
        var look = image?.Look;
        bool enabled = look is not null && !IsExporting;

        _syncingEffects = true;
        foreach (var effect in Enum.GetValues<ImageEffect>())
        {
            _effectTabs.SetState(effect, look?.IsActive(effect) == true, Unavailable(effect, image));
        }

        _effectTabs.Selected = _selectedEffect;
        _effectTabs.Enabled = enabled;
        _resetButton.Enabled = enabled && (ResetLook(effect: null) != look || (!this._preview.HasLayerSelection && _preview.ActiveLayout?.IsResized == true));

        // A preset belongs to a cell's file: never made from a layer (workfiles/20261029-layers.md).
        this._presetButton.Enabled = enabled && !this._preview.HasLayerSelection;
        if (look is not null)
        {
            // The automatic color is computed only while the tab shows: it changes with every zoom or move.
            if (look.TurnOn(ImageEffect.Background).Background is { } background)
            {
                _backgroundOpacity.Value = (int)Math.Round(background.Opacity * 100);
                this._backgroundFill.Selected = background.Mode;
                this._backgroundBlend.Value = (int)Math.Round(background.Blend * 100);
                this._backgroundEdgeOpacity.Value = (int)Math.Round(background.EdgeOpacity * 100);
                this._backgroundSoften.Checked = background.Soften;
                this.ShowBackgroundStyle(background);
                if (_selectedEffect == ImageEffect.Background)
                {
                    ShowBackgroundColor(BackgroundShown(background));
                }
            }

            var zoomed = look.TurnOn(ImageEffect.Zoom);
            _zoom.Value = Math.Clamp((int)Math.Round(Math.Log2(this._preview.SelectedZoom(zoomed)) * 100), _zoom.Minimum, _zoom.Maximum);
            this._zoomFit.Fit = zoomed.ZoomFit;
            if (look.TurnOn(ImageEffect.Animations).Motion is { } motion)
            {
                this._motionKind.SelectedIndex = (int)motion.Kind;
                this._motionCycle.Value = Math.Clamp(-(int)Math.Round(motion.Cycle.TotalSeconds), this._motionCycle.Minimum, this._motionCycle.Maximum);
            }

            // A quarter turn is pressed only while the angle falls exactly on it.
            var rotated = look.TurnOn(ImageEffect.Rotate);
            this._quarterTurns.Rotation = rotated.FineAngle == 0 ? rotated.Rotation : null;

            // −180° and +180° are one look: the slider stays where it was put, its thumb never jumping across.
            if (ImageLook.WrappedAngle(this._angle.Value) != rotated.Angle)
            {
                this._angle.Value = rotated.Angle;
            }

            if (look.TurnOn(ImageEffect.Crop).Crop is { } crop)
            {
                this._crop.Kept = crop.SeenRatio(look);
            }

            this._crop.KeepRefusal = this.IsExporting ? Strings.MainCropKeepWhileExporting : this.CropKeepRefusal(image);

            var flipped = look.TurnOn(ImageEffect.Flip);
            this._flip.FlipX = flipped.FlipX;
            this._flip.FlipY = flipped.FlipY;
            if (look.TurnOn(ImageEffect.Frames).Frames is { } frames && image!.Pages is { } pages)
            {
                // The kept trim of a video or a GIF; the starting point's slider covers the trimmed part only.
                int count = pages.Count;
                int first = image.Trims ? frames.FirstOf(count) : 0;
                int last = image.Trims ? frames.LastOf(count) : Math.Max(0, count - 1);
                this._trimFrom.SetRange(0, Math.Max(0, count - 1));
                this._trimTo.SetRange(0, Math.Max(0, count - 1));
                this._trimFrom.Value = first;
                this._trimTo.Value = last;
                _frames.SetRange(first, last);
                _frames.Value = Math.Clamp(frames.PageOf(count), first, last);
                _freeze.Checked = frames.Frozen;
                this._speed.Value = (int)Math.Round(frames.Speed / FramesEffect.SpeedStep);
                double? rate = image.Trims ? pages.FrameRate : null;
                this._framesField.SetFrameRate(rate);
                this._trimFromField.SetFrameRate(rate);
                this._trimToField.SetFrameRate(rate);
            }

            // Only a video or a GIF is trimmed and gets the starting point's fields.
            bool trims = image?.Trims == true;
            foreach (var control in new Control[] { this._trimFromLabel, this._trimFrom, this._trimFromField, this._trimToLabel, this._trimTo, this._trimToField })
            {
                control.Enabled = trims;
            }

            this._toolTip.SetToolTip(this._trimFromLabel, trims ? null : Strings.MainTrimTip);
            this._toolTip.SetToolTip(this._trimToLabel, trims ? null : Strings.MainTrimTip);
            this._framesField.Visible = trims;
            _framesLabel.Visible = !trims;

            if (look.TurnOn(ImageEffect.Colors).Colors is { } colors)
            {
                this._saturation.Value = (int)Math.Round(colors.Saturation * 100);
                this._hue.Value = colors.Hue;
                this._brightness.Value = (int)Math.Round(colors.Brightness * 100);
                this._contrast.Value = (int)Math.Round(colors.Contrast * 100);
            }

            if (look.TurnOn(ImageEffect.Cutout).Cutout is { } cutout)
            {
                this._cutoutMode.Mode = cutout.Mode;
                this._cutoutGrow.Value = (int)Math.Round(cutout.Grow * 100);
                this._cutoutSoften.Value = (int)Math.Round(cutout.Soften * 100);
                this._cutoutInvert.Checked = cutout.Invert;
                this._cutoutTolerance.Value = (int)Math.Round(cutout.Tolerance * 100);
                this._cutoutGaps.Value = (int)Math.Round(cutout.CloseGaps * 100);
                this._cutoutFillHoles.Checked = cutout.FillHoles;
                this._cutoutReach.Selected = cutout.Reach;
                this._cutoutBackground.Treatments = cutout.Treatments;
                foreach (var (treatment, (slider, _)) in this._cutoutAmounts)
                {
                    slider.Value = (int)Math.Round(cutout.AmountOf(treatment) * 100);
                }

                if (cutout.Color != this._cutoutSwatchColor)
                {
                    this._cutoutSwatchColor = cutout.Color;
                    this.SetSwatch(this._cutoutColor.Dialog, cutout.Color);
                }
            }

            // The setting chosen, a factor past the PNG's cap refused; Upscale offered unless that setting is the one applied.
            var chosen = this.UpscaleChosen(image!);
            var upscaled = image!.UpscaleSize;
            this._upscaleModel.Selected = chosen.Model;
            this._upscaleStrip.Show(chosen.Factor, factor => UpscaleEffect.Fits(upscaled, factor));
            this._upscaleButton.Enabled = UpscaleEffect.Fits(upscaled, chosen.Factor) && (look.Upscale != chosen || image.UpscalePending);
            this._upscaleReason.Text = UpscaleReason(image);

            if (look.TurnOn(ImageEffect.Blur).Blur is { } blur)
            {
                this._blurKind.Selected = blur.Kind;
                _blurIntensity.Value = (int)Math.Round(blur.Intensity * 100);
            }

            // Muted, the slider keeps its level and stays usable: moving it above 0 brings the sound back.
            if (look.TurnOn(ImageEffect.Volume).Volume is { } volume)
            {
                _volume.Value = (int)Math.Round(volume.Level * 100);
                _mute.Checked = volume.IsMuted;
            }
        }

        _zoomLabel.Text = Texts.Format(Strings.MainLabelZoom, this._preview.SelectedZoom(look?.TurnOn(ImageEffect.Zoom)) * 100);
        this._angleLabel.Text = AngleText(this._angle.Value);
        this._motionCycleLabel.Text = CycleText(-this._motionCycle.Value);
        UpdateFramesLabel();
        this.UpdateColorsLabels();
        _blurIntensityLabel.Text = Texts.Format(Strings.MainLabelIntensity, _blurIntensity.Value);
        this._cutoutGrowLabel.Text = GrowText(this._cutoutGrow.Value);
        this._cutoutSoftenLabel.Text = SoftenText(this._cutoutSoften.Value);
        this._cutoutToleranceLabel.Text = ToleranceText(this._cutoutTolerance.Value);
        this._cutoutGapsLabel.Text = GapsText(this._cutoutGaps.Value);
        foreach (var (treatment, (slider, label)) in this._cutoutAmounts)
        {
            label.Text = AmountText(treatment, slider.Value);
        }

        _volumeLabel.Text = VolumeText(_volume.Value);
        _backgroundOpacityLabel.Text = OpacityText(_backgroundOpacity.Value);
        this._backgroundBlendLabel.Text = BlendText(this._backgroundBlend.Value);
        this._backgroundEdgeOpacityLabel.Text = EdgeOpacityText(this._backgroundEdgeOpacity.Value);
        _syncingEffects = false;

        // An effect that does not apply to the image keeps its tab selectable, its options disabled.
        bool usable = enabled && _selectedEffect is { } selected && Unavailable(selected, image) is null;
        foreach (var (effect, row) in _options)
        {
            row.Visible = _selectedEffect == effect;
            row.Enabled = usable;
        }

        // The edges' opacity, the blend and the soften act on the extended edges: disabled with the flat
        // color, their values kept.
        bool extends = look?.TurnOn(ImageEffect.Background).Background?.Extends == true;
        this._backgroundEdgeOpacity.Enabled = this._backgroundEdgeOpacityLabel.Enabled = extends;
        this._backgroundBlend.Enabled = this._backgroundBlendLabel.Enabled = this._backgroundSoften.Enabled = extends;

        _effectResetButton.Visible = _selectedEffect is not null;
        _effectResetButton.Enabled = usable && ResetLook(_selectedEffect) != look;
        _preview.BarsEffect = _selectedEffect is ImageEffect.Blur or ImageEffect.Crop && look?.IsActive(_selectedEffect.Value) == true
            ? _selectedEffect
            : null;

        // Each treatment's slider, and the mask's color, act while their treatment is on: disabled otherwise, their values kept.
        var treatments = this._cutoutBackground.Treatments;
        foreach (var (treatment, (slider, label)) in this._cutoutAmounts)
        {
            slider.Enabled = label.Enabled = treatments.Contains(treatment);
        }

        this._cutoutColor.Enabled = this._cutoutColorOpacityIcon.Enabled = treatments.Contains(CutoutBackground.Color);

        // The tolerance acts on the plain background, the holes on the others' masks, the gaps on either fill: disabled otherwise, their values kept.
        var kept = look?.TurnOn(ImageEffect.Cutout).Cutout;
        bool plain = kept?.Mode == CutoutMode.Plain;
        this._cutoutTolerance.Enabled = this._cutoutToleranceLabel.Enabled = plain;
        this._cutoutFillHoles.Enabled = !plain;
        this._toolTip.SetToolTip(
            this._cutoutFillHoles,
            plain ? Strings.MainCutoutFillHolesPlainTip
                : Strings.MainCutoutFillHolesTip);
        this._cutoutGaps.Enabled = this._cutoutGapsLabel.Enabled = kept?.ClosesGaps == true;

        // The pick's points show, and Pick stays armed, while the Cutout tab is selected and its effect on.
        bool picking = usable && _selectedEffect == ImageEffect.Cutout && look?.IsActive(ImageEffect.Cutout) == true;
        this._preview.ShowsCutoutPoints = picking;
        if (!picking)
        {
            this._preview.CancelCutoutPick();
        }
    }

    /// <summary>
    /// Alt + a letter selects the cell effect's tab whose access key it is, Alt + Shift + a letter the Global tab's, as a
    /// click on the tab does (workfiles/20261120-effect-tab-shortcuts.md). A toolbar disabled — no cell selected, an export
    /// running — selects nothing, like the mouse; the key is taken all the same, so Windows does not beep.
    /// </summary>
    private bool SelectTabByKey(Keys keyData)
    {
        if (TabAccessKeys.CellEffectFor(keyData) is { } effect)
        {
            if (this._effectTabs.Enabled)
            {
                this.SelectEffect(effect);
            }

            return true;
        }

        if (TabAccessKeys.GlobalEffectFor(keyData) is { } global)
        {
            if (this._globalTabs.Enabled)
            {
                this.SelectGlobalEffect(global);
            }

            return true;
        }

        return false;
    }

    /// <summary>A click on a global tab shows its options, and activates nothing.</summary>
    private void SelectGlobalEffect(GlobalEffect effect)
    {
        _selectedGlobalEffect = effect;
        UpdateGlobalEffects();
    }

    /// <summary>
    /// A click on a global tab's checkbox turns its effect on or off, keeping its settings, and selects
    /// the tab — shown first, since the soundtrack's may open the file picker.
    /// </summary>
    private void ToggleGlobalEffect(GlobalEffect effect)
    {
        _selectedGlobalEffect = effect;
        UpdateGlobalEffects();
        switch (effect)
        {
            case GlobalEffect.Soundtrack:
                ToggleSoundtrack();
                break;
            case GlobalEffect.Fade:
                ToggleFade();
                break;
            case GlobalEffect.Borders:
                ToggleBorders();
                break;
            case GlobalEffect.Seams:
                this.ToggleSeams();
                break;
            case GlobalEffect.GridBackground:
                this.ToggleGridBackground();
                break;
            case GlobalEffect.Cascade:
                this.ToggleCascade();
                break;
            case GlobalEffect.Layers:
                this.ToggleLayers();
                break;
            case GlobalEffect.Surfaces:
                this.ToggleSurfaces();
                break;
            default:
                // The Format's tab has no checkbox.
                break;
        }
    }

    /// <summary>
    /// A format thumbnail picked: the canvas takes its ratio, in the preview and the exports; the
    /// borders' Twitter corners follow it. Locked while exporting, like every global tab.
    /// </summary>
    private void SetFormat(OutputFormat format)
    {
        if (IsExporting)
        {
            return;
        }

        // Custom first picked: its fields take the native size of the format in force (workfiles/20261104-custom-output-format.md).
        if (format == OutputFormat.Custom && this._preview.Custom is null)
        {
            this._preview.Custom = this.CustomDefault();
        }

        _preview.Format = format;
        _preview.Borders = ActiveBorders;
        UpdateButtons();
    }

    /// <summary>
    /// <paramref name="effect"/> back to its initial state, the one Clear all restores — every global
    /// tab when <c>null</c>: the format Twitter; the soundtrack off, with no file, at 100 %; the fade
    /// off, 1 s, squared; the borders off, their initial settings keeping the color and the Twitter
    /// corners default of the ⚙ menu; the seams off, 10 %; the cascade off, no pause. The cells are left alone.
    /// </summary>
    private void ResetGlobalEffects(GlobalEffect? effect = null)
    {
        if (IsExporting)
        {
            return;
        }

        if (effect is null or GlobalEffect.Format)
        {
            _preview.Format = OutputFormat.Twitter;
            this._preview.Custom = null;
            _preview.Borders = ActiveBorders;
        }

        if (effect is null or GlobalEffect.Soundtrack)
        {
            _soundtrack = null;
            _soundtrackOn = false;
            _soundtrackLevel = 1;
            _preview.Soundtrack = ActiveSoundtrack;
        }

        if (effect is null or GlobalEffect.Fade)
        {
            _fade = SoundFade.Initial;
            _fadeOn = false;
            _preview.Fade = ActiveFade;
        }

        if (effect is null or GlobalEffect.Borders)
        {
            _borders = GridBorders.Initial(AppSettings.DefaultBorderColor, _roundedByDefault);
            _bordersOn = false;
            _preview.Borders = ActiveBorders;
        }

        if (effect is null or GlobalEffect.Seams)
        {
            this._seams = SeamFade.Initial;
            this._seamsOn = false;
            this._preview.Seams = this.ActiveSeams;
        }

        if (effect is null or GlobalEffect.GridBackground)
        {
            // Off: the cells' Background it turned off back on; its image let go.
            var goneImage = this._gridBackground.Image?.Image;
            this._gridBackground = GridBackground.Initial;
            this._gridBackgroundOn = false;
            this._preview.GridBackground = this.ActiveGridBackground;
            this.ReleaseGoneBackgroundImage(goneImage);
            if (this._preview.BackgroundsForcedOff)
            {
                this._preview.ForceBackgrounds(false);
            }
        }

        if (effect is null or GlobalEffect.Cascade)
        {
            this._cascade = VideoCascade.Initial;
            this._cascadeOn = false;
            this._preview.Cascade = this.ActiveCascade;
        }

        if (effect is null or GlobalEffect.Layers)
        {
            this._layersOn = false;
            this._preview.SetLayers(GridLayers.Initial, -1);
            this._preview.LayersShown = false;
        }

        // One surface left, the active one, the effect off (workfiles/20261106-surface-cascade.md, Q&A 15).
        if (effect is null or GlobalEffect.Surfaces)
        {
            this.ResetSurfaces();
        }

        // The video range belongs to no tab: the Global toolbar's Reset and Clear all give the whole loop back.
        if (effect is null)
        {
            this._range = null;
            this._keepRangeOn = false;
            this._preview.PlaybackRange = null;
        }

        UpdateButtons();
    }

    /// <summary>
    /// The soundtrack's checkbox: on or off, its file and level kept; with no file yet, it opens the
    /// picker, turned on once a file is chosen.
    /// </summary>
    private void ToggleSoundtrack()
    {
        if (IsExporting)
        {
            return;
        }

        if (_soundtrack is null)
        {
            BrowseSoundtrack();
            return;
        }

        _soundtrackOn = !_soundtrackOn;
        ApplySoundtrack();
    }

    private async void BrowseSoundtrack()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Strings.MainPickerSoundtrackTitle,
            Filter = string.Join(
                "|",
                $"{Strings.MainPickerAudioVideo}|{Patterns(SoundtrackFile.AudioExtensions.Concat(SoundtrackFile.VideoExtensions))}",
                $"{Strings.MainPickerAudio}|{Patterns(SoundtrackFile.AudioExtensions)}",
                $"{Strings.MainPickerVideos}|{Patterns(SoundtrackFile.VideoExtensions)}",
                $"{Strings.MainPickerAllFiles}|*.*"),
            InitialDirectory = ExistingFolder(AppSettings.SoundtrackFolder) ?? "",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            RememberFolder(AppSettings.SaveSoundtrackFolder, dialog.FileName, Strings.MainGlobalSoundtrack);
            await LoadSoundtrackAsync(dialog.FileName);
        }
    }

    /// <summary>
    /// Makes the sound track of <paramref name="path"/> the soundtrack, turned on at the level it
    /// kept; opened off the UI thread. A file without a readable sound track changes nothing.
    /// </summary>
    private async Task LoadSoundtrackAsync(string path)
    {
        if (RefuseWhileExporting())
        {
            return;
        }

        var soundtrack = await Task.Run(() => SoundtrackFile.TryOpen(path));
        if (soundtrack is null)
        {
            ShowStatus(Texts.Format(Strings.MainStatusNoSoundTrack, Path.GetFileName(path)), error: true);
            return;
        }

        // A new file plays whole, looped or not as the previous one.
        _soundtrack = soundtrack.WithLevel(_soundtrack?.Level ?? _soundtrackLevel).WithLoops(this._soundtrack?.Loops ?? true);
        _soundtrackOn = true;
        ApplySoundtrack();
        ShowStatus(Texts.Format(Strings.MainStatusSoundtrack, Path.GetFileName(path), Seconds(soundtrack.Duration)));
    }

    /// <summary>
    /// The soundtrack's level; acting on it turns the soundtrack on (RULES.md) — with no file yet, the
    /// level waits for the first one, there being nothing to hear before it.
    /// </summary>
    private void SetSoundtrackVolume()
    {
        _soundtrackVolumeLabel.Text = VolumeText(_soundtrackVolume.Value);
        if (_syncingEffects || IsExporting)
        {
            return;
        }

        double level = _soundtrackVolume.Value / 100.0;
        if (_soundtrack is null)
        {
            _soundtrackLevel = level;
            UpdateButtons();
            return;
        }

        _soundtrack = _soundtrack.WithLevel(level);
        _soundtrackOn = true;
        ApplySoundtrack();
    }

    /// <summary>
    /// The soundtrack's part, from <paramref name="from"/> to <paramref name="to"/> in its file — each kept as it is
    /// when <c>null</c>; acting on it turns the soundtrack on (RULES.md). Nothing without a file.
    /// </summary>
    private void TrimSoundtrack(TimeSpan? from, TimeSpan? to)
    {
        if (this._syncingEffects || this.IsExporting || this._soundtrack is not { } soundtrack)
        {
            return;
        }

        this._soundtrack = soundtrack.WithTrim(from ?? soundtrack.From, to ?? soundtrack.To);
        this._soundtrackOn = true;
        this.ApplySoundtrack();
    }

    /// <summary>The soundtrack's part looped, or played once; acting on it turns the soundtrack on. Nothing without a file.</summary>
    private void LoopSoundtrack(bool loops)
    {
        if (this._syncingEffects || this.IsExporting || this._soundtrack is not { } soundtrack)
        {
            return;
        }

        this._soundtrack = soundtrack.WithLoops(loops);
        this._soundtrackOn = true;
        this.ApplySoundtrack();
    }

    /// <summary>The soundtrack as it stands, to the preview, then to the row and the output buttons.</summary>
    private void ApplySoundtrack()
    {
        _preview.Soundtrack = ActiveSoundtrack;
        UpdateButtons();
    }

    /// <summary>
    /// Shows the global effects: a checkbox checked per global effect on, the options of the selected
    /// tab — the kept settings of an effect that is off — and the Resets enabled while there is
    /// something to reset. Both rows stay enabled with no cell selected, and are locked while exporting.
    /// </summary>
    private void UpdateGlobalEffects()
    {
        bool enabled = !IsExporting;
        string? fadeUnavailable = FadeUnavailable;
        string? seamsUnavailable = this.SeamsUnavailable;
        string? cascadeUnavailable = this.CascadeUnavailable;
        _globalTabs.SetState(GlobalEffect.Soundtrack, ActiveSoundtrack is not null, unavailable: null);
        _globalTabs.SetState(GlobalEffect.Fade, ActiveFade is not null, fadeUnavailable);
        _globalTabs.SetState(GlobalEffect.Borders, ActiveBorders is not null, unavailable: null);
        this._globalTabs.SetState(GlobalEffect.Seams, this.ActiveSeams is not null, seamsUnavailable);
        this._globalTabs.SetState(GlobalEffect.GridBackground, this.ActiveGridBackground is not null, unavailable: null);
        this._globalTabs.SetState(GlobalEffect.Cascade, this.ActiveCascade is not null, cascadeUnavailable);
        this._globalTabs.SetState(GlobalEffect.Layers, this._layersOn, unavailable: null);
        this._globalTabs.SetState(GlobalEffect.Surfaces, this._surfacesOn, unavailable: null);
        _globalTabs.Selected = _selectedGlobalEffect;
        _globalTabs.Enabled = enabled;
        _globalResetButton.Enabled = enabled && !(SoundtrackInitial && BordersInitial && FadeInitial && this.SeamsInitial && this.GridBackgroundInitial && this.CascadeInitial && this.LayersInitial && FormatInitial && this.RangeInitial && this.SurfacesInitial);

        // The layers take the mouse only while their tab is selected; never during an export.
        this._preview.LayersActive = this._selectedGlobalEffect == GlobalEffect.Layers && enabled;

        // The canvas's edges likewise, with the Format tab (workfiles/20261104-output-format-edge-drag.md).
        this._preview.FormatActive = this._selectedGlobalEffect == GlobalEffect.Format && enabled;

        // The background image's effects strip likewise, with the Grid background tab (workfiles/20261120-active-effects-visible.md).
        this._preview.BackgroundActive = this._selectedGlobalEffect == GlobalEffect.GridBackground && enabled;
        _formatStrip.Selected = _preview.Format;
        _formatStrip.SetGrid(_preview.ActiveLayout, _preview.FreeRatio, this._preview.AutoRatio);
        this.ShowCustomFields();
        foreach (var (effect, row) in _globalOptions)
        {
            row.Visible = _selectedGlobalEffect == effect;

            // An effect that does not apply keeps its tab selectable, its options disabled (RULES.md).
            row.Enabled = enabled
                && (effect != GlobalEffect.Fade || fadeUnavailable is null)
                && (effect != GlobalEffect.Seams || seamsUnavailable is null)
                && (effect != GlobalEffect.Cascade || cascadeUnavailable is null);
        }

        _globalEffectResetButton.Visible = _selectedGlobalEffect is not null;
        _globalEffectResetButton.Enabled = enabled && _selectedGlobalEffect switch
        {
            GlobalEffect.Soundtrack => !SoundtrackInitial,
            GlobalEffect.Fade => !FadeInitial,
            GlobalEffect.Borders => !BordersInitial,
            GlobalEffect.Seams => !this.SeamsInitial,
            GlobalEffect.GridBackground => !this.GridBackgroundInitial,
            GlobalEffect.Cascade => !this.CascadeInitial,
            GlobalEffect.Layers => !this.LayersInitial,
            GlobalEffect.Surfaces => !this.SurfacesInitial,
            GlobalEffect.Format => !FormatInitial,
            _ => false,
        };
        UpdateBorders();
        this.UpdateLayerOptions();
        this.ShowGridBackgroundOptions();
        this.ShowSurfaceOptions();

        // A long name is cut, the whole path in its tooltip; the file is kept while the soundtrack is off.
        const int MaxName = 32;
        string? path = _soundtrack?.Path;
        string name = path is null ? Strings.MainSoundtrackNoFile : Path.GetFileName(path);
        _soundtrackFile.Text = name.Length <= MaxName ? name : name[..(MaxName - 1)] + "…";
        _soundtrackFile.ForeColor = path is null ? SystemColors.GrayText : SystemColors.ControlText;
        _toolTip.SetToolTip(_soundtrackFile, path);

        bool syncing = _syncingEffects;
        _syncingEffects = true;
        _soundtrackVolume.Value = (int)Math.Round((_soundtrack?.Level ?? _soundtrackLevel) * 100);
        int fileFrames = this._soundtrack is { } file ? Math.Max(1, RangeFrame(file.Duration)) : 1;
        this._soundtrackFrom.SetRange(0, fileFrames);
        this._soundtrackTo.SetRange(0, fileFrames);
        this._soundtrackFrom.Value = Math.Clamp(this._soundtrack is null ? 0 : RangeFrame(this._soundtrack.From), 0, fileFrames);
        this._soundtrackTo.Value = Math.Clamp(this._soundtrack is null ? fileFrames : RangeFrame(this._soundtrack.To), 0, fileFrames);
        this._soundtrackLoop.Checked = this._soundtrack?.Loops ?? true;
        _fadeDuration.Value = (int)Math.Round(_fade.Duration.TotalSeconds * 10);
        _fadeSquared.Checked = _fade.Curve == FadeCurve.Squared;
        _fadeLinear.Checked = _fade.Curve == FadeCurve.Linear;
        this._seamsDepth.Value = (int)Math.Round(this._seams.Depth * 100);
        this._cascadePause.Value = (int)Math.Round(this._cascade.Pause.TotalSeconds * 10);
        _syncingEffects = syncing;
        _soundtrackVolumeLabel.Text = VolumeText(_soundtrackVolume.Value);
        this._soundtrackFromField.Set(this._soundtrackFrom.Value, 0, this._soundtrackFrom.Maximum);
        this._soundtrackToField.Set(this._soundtrackTo.Value, 0, this._soundtrackTo.Maximum);
        foreach (var control in new Control[] { this._soundtrackFromLabel, this._soundtrackFrom, this._soundtrackFromField, this._soundtrackToLabel, this._soundtrackTo, this._soundtrackToField, this._soundtrackLoop })
        {
            // A part of nothing: the trim and the loop wait for a file.
            control.Enabled = this._soundtrack is not null;
        }

        _fadeDurationLabel.Text = FadeText(_fadeDuration.Value);
        this._seamsDepthLabel.Text = DepthText(this._seamsDepth.Value);
        this._cascadePauseLabel.Text = PauseText(this._cascadePause.Value);
    }

    /// <summary>The fade's checkbox: on or off, its settings kept.</summary>
    private void ToggleFade()
    {
        if (IsExporting)
        {
            return;
        }

        _fadeOn = !_fadeOn;
        ApplyFade();
    }

    /// <summary>
    /// An option of the fade changed: applied to its settings, turning it on from the settings it kept
    /// (RULES.md), unless the row is being synced.
    /// </summary>
    private void ChangeFade(Func<SoundFade, SoundFade> change)
    {
        if (_syncingEffects || IsExporting)
        {
            return;
        }

        _fade = change(_fade);
        _fadeOn = true;
        ApplyFade();
    }

    /// <summary>The fade as it stands, to the preview, then to the row and the output buttons.</summary>
    private void ApplyFade()
    {
        _preview.Fade = ActiveFade;
        UpdateButtons();
    }

    private static string FadeText(int tenths) => Texts.Format(Strings.MainLabelDuration, tenths / 10.0);

    /// <summary>The seams' checkbox: on or off, their settings kept.</summary>
    private void ToggleSeams()
    {
        if (this.IsExporting)
        {
            return;
        }

        this._seamsOn = !this._seamsOn;
        this.ApplySeams();
    }

    /// <summary>
    /// An option of the seams changed: applied to their settings, turning them on from the settings
    /// they kept (RULES.md), unless the row is being synced.
    /// </summary>
    private void ChangeSeams(Func<SeamFade, SeamFade> change)
    {
        if (this._syncingEffects || this.IsExporting)
        {
            return;
        }

        this._seams = change(this._seams);
        this._seamsOn = true;
        this.ApplySeams();
    }

    /// <summary>The seams as they stand, to the preview, then to the row and the output buttons.</summary>
    private void ApplySeams()
    {
        this._preview.Seams = this.ActiveSeams;
        this.UpdateButtons();
    }

    /// <summary>The seams' depth, from percent of the smallest cell's shorter side.</summary>
    private static string DepthText(int percent) => Texts.Format(Strings.MainLabelDepth, percent);

    /// <summary>The cascade's checkbox: on or off, its settings kept; either way the grid starts over.</summary>
    private void ToggleCascade()
    {
        if (this.IsExporting)
        {
            return;
        }

        this._cascadeOn = !this._cascadeOn;
        this.ApplyCascade();
    }

    /// <summary>
    /// An option of the cascade changed: applied to its settings, turning it on from the settings it
    /// kept (RULES.md), unless the row is being synced.
    /// </summary>
    private void ChangeCascade(Func<VideoCascade, VideoCascade> change)
    {
        if (this._syncingEffects || this.IsExporting)
        {
            return;
        }

        this._cascade = change(this._cascade);
        this._cascadeOn = true;
        this.ApplyCascade();
    }

    /// <summary>The cascade as it stands, to the preview — which starts the grid over —, then to the row and the output buttons.</summary>
    private void ApplyCascade()
    {
        this._preview.Cascade = this.ActiveCascade;
        this.UpdateButtons();
    }

    /// <summary>The cascade's pause, from tenths of a second.</summary>
    private static string PauseText(int tenths) => Texts.Format(Strings.MainLabelPause, tenths / 10.0);

    /// <summary>The borders' checkbox: on or off, their settings kept.</summary>
    private void ToggleBorders()
    {
        if (IsExporting)
        {
            return;
        }

        _bordersOn = !_bordersOn;
        ApplyBorders();
    }

    /// <summary>
    /// An option of the borders changed: applied to their settings, turning them on from the settings
    /// they kept (RULES.md), unless the row is being synced.
    /// </summary>
    private void ChangeBorders(Func<GridBorders, GridBorders> change)
    {
        if (_syncingEffects || IsExporting)
        {
            return;
        }

        _borders = change(_borders);
        _bordersOn = true;
        ApplyBorders();
    }

    /// <summary>
    /// The Borders' Color…: the color dialog, preselected on the current color; the one chosen turns the
    /// borders on like any of their options (RULES.md) and is remembered for the next start-up — a Reset,
    /// Clear all or an undo changes the color in force, never the one remembered.
    /// </summary>
    private void PickBorderColor() => this.PickColor(this.BordersRoute());

    /// <summary>
    /// A color chosen for the borders — in the dialog or with the eyedropper: turns them on like any of their
    /// options and is remembered for the next start-up.
    /// </summary>
    private void SetBorderColor(Color color)
    {
        this.ChangeBorders(borders => borders with { Color = color });
        try
        {
            AppSettings.SaveBorderColor(color);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedBorderColor, ex.Message), error: true);
        }
    }

    /// <summary>
    /// The ⚙ menu's Twitter corners by default: whether the borders' initial state has them, at the next
    /// start-up and after Clear all — the borders of the open grid left as they are. Remembered between sessions.
    /// </summary>
    private void ToggleTwitterCornersDefault()
    {
        bool enable = !_twitterCornersDefault.Checked;
        try
        {
            AppSettings.SaveTwitterCornersByDefault(enable);
            _roundedByDefault = enable;
            _twitterCornersDefault.Checked = enable;
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedTwitterCornersDefault, ex.Message), error: true);
        }

        // The initial state moved: Clear all may now have something to reset, or nothing.
        UpdateButtons();
    }

    /// <summary>What the ⚙ menu calls a video size: the side, and the name of that resolution.</summary>
    private static string VideoSizeLabel(int side) => side switch
    {
        1920 => "1920 px (Full HD)",
        2560 => "2560 px (QHD)",
        4096 => "4096 px (4K)",
        _ => $"{side} px",
    };

    /// <summary>
    /// The ⚙ menu's Video size: the longer side the next MP4 or GIF exports are clamped to, every
    /// canvas-sized buffer of the export shrinking with it. Remembered between sessions.
    /// </summary>
    private void SetVideoMaxSide(int side)
    {
        try
        {
            AppSettings.SaveVideoMaxSide(side);
            this.ShowStatus(Texts.Format(Strings.MainStatusVideoSize, VideoSizeLabel(side)));
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedVideoSize, ex.Message), error: true);
        }
    }

    /// <summary>A UI language named in its own language, whatever the one in force.</summary>
    private static string LanguageName(string language) => language == "fr" ? "Français" : "English";

    /// <summary>
    /// The ⚙ menu's Language / Langue: the language picked is saved, then a restart is offered, asked in that language —
    /// the texts are read once, at start-up. The language already saved does nothing.
    /// See workfiles/20261105-french-translation.md § UI Language Setting.
    /// </summary>
    private void SetLanguage(string language)
    {
        if (language == AppSettings.Language)
        {
            return;
        }

        try
        {
            AppSettings.SaveLanguage(language);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainLanguageNotSaved, ex.Message), error: true);
            return;
        }

        var culture = Texts.CultureOf(language);
        if (MessageBox.Show(
                this,
                Strings.ResourceManager.GetString(nameof(Strings.MainLanguageRestartAsk), culture),
                Strings.ResourceManager.GetString(nameof(Strings.MainLanguageRestartCaption), culture),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes)
        {
            this.RestartApp();
            return;
        }

        this.ShowStatus(Texts.Format(Strings.MainLanguageNextStart, LanguageName(language)));
    }

    /// <summary>
    /// The ⚙ menu's File explorer folder, also the explorer's own Choose folder button: the folder
    /// dialog, preselected on the current folder; the one chosen is indexed at once and remembered
    /// between sessions.
    /// </summary>
    private void PickExplorerFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = Strings.MainPickerExplorerFolderDescription,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        if (AppSettings.ExplorerFolder is { } current && Directory.Exists(current))
        {
            dialog.SelectedPath = current;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        // A secondary source never overlaps the base folder (workfiles/20261105-secondary-file-sources.md).
        if (this._explorer.SecondarySourceEntries.Select(source => source.Folder).FirstOrDefault(source => Explorer.SecondarySources.Overlap(source, Path.TrimEndingDirectorySeparator(Path.GetFullPath(dialog.SelectedPath)))) is { } overlapped)
        {
            MessageBox.Show(this, Texts.Format(Strings.SourcesBaseOverlaps, dialog.SelectedPath, overlapped), Strings.MainPickerExplorerFolderDescription, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            AppSettings.SaveExplorerFolder(dialog.SelectedPath);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerFolder, ex.Message), error: true);
        }

        _explorer.SetBaseFolder(dialog.SelectedPath);
    }

    /// <summary>
    /// The ⚙ menu's Secondary sources…: its window, every change saved and applied to the file explorer at once
    /// (workfiles/20261105-secondary-file-sources.md § Managing the Sources).
    /// </summary>
    /// <summary>
    /// The start-up cleanup of the indexes of sources no longer in the settings, started by <c>Program.Main</c> — the
    /// normal instance only, null otherwise (workfiles/20261109-secondary-source-index-deletion.md § Start-Up Cleanup of Orphans).
    /// </summary>
    public void OrphanIndexesAtStart(Task<int>? cleanup) => this._orphanIndexes = cleanup;

    /// <summary>Once the window shows, the status line says how many orphan indexes went — nothing when none did.</summary>
    private async Task ShowOrphanIndexesAsync()
    {
        if (this._orphanIndexes is not { } cleanup)
        {
            return;
        }

        this._orphanIndexes = null;
        int deleted = await cleanup;
        if (deleted > 0 && !this.IsDisposed)
        {
            this.ShowStatus(Texts.Format(Strings.SourcesOrphansDeleted, deleted));
        }
    }

    private void EditSecondarySources()
    {
        using var window = new SecondarySourcesWindow([.. this._explorer.SecondarySourceEntries.Select(source => source.Folder)], () => this._explorer.BaseFolder);
        window.SourcesChanged += (_, folders) =>
        {
            // The sources kept keep their colors; a new one takes the first free (workfiles/20261105-secondary-file-sources.md § Source Colors).
            var sources = SecondarySources.Colored(folders, this._explorer.SecondarySourceEntries, SourceColors.Palette.Length);
            try
            {
                AppSettings.SaveSecondarySources(sources);
            }
            catch (Exception ex) when (AppSettings.IsSaveError(ex))
            {
                this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedSecondarySources, ex.Message), error: true);
            }

            this._explorer.SecondarySourceEntries = sources;
        };
        window.ShowDialog(this);
    }

    /// <summary>The file explorer's panel was opened or collapsed by the user: remembered between sessions.</summary>
    private void SaveExplorerPanelOpen()
    {
        try
        {
            AppSettings.SaveExplorerPanelOpen(_explorer.Open);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerPanel, ex.Message), error: true);
        }
    }

    /// <summary>The file explorer's width was dragged by the user: remembered between sessions.</summary>
    private void SaveExplorerWidth()
    {
        try
        {
            AppSettings.SaveExplorerWidth(_explorer.OpenWidth);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerWidth, ex.Message), error: true);
        }
    }

    /// <summary>The ⚙ menu's Guides show from: applied from the next move of an image, remembered between sessions.</summary>
    private void SetGuideApproach(int percent)
    {
        this._preview.GuideApproach = percent;
        try
        {
            AppSettings.SaveGuideApproach(percent);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedGuideApproach, ex.Message), error: true);
        }
    }

    /// <summary>The ⚙ menu's Face grouping: the people grouped again at once, remembered between sessions.</summary>
    private void SetFaceGrouping(int level)
    {
        this._explorer.FaceGroupingLevel = level;
        try
        {
            AppSettings.SaveFaceGrouping(level);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedFaceGrouping, ex.Message), error: true);
        }
    }

    /// <summary>The ⚙ menu's Similar images: the list shown searched again at once, remembered between sessions.</summary>
    private void SetSimilarImages(int level)
    {
        this._explorer.SimilarImagesLevel = level;
        try
        {
            AppSettings.SaveSimilarImages(level);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedSimilarImages, ex.Message), error: true);
        }
    }

    /// <summary>The ⚙ menu's Gap bars from: applied from the next move of an image, remembered between sessions.</summary>
    private void SetGapBarsFromEdges(bool edges)
    {
        this._preview.GapBarsFromEdges = edges;
        try
        {
            AppSettings.SaveGapBarsFromEdges(edges);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedGapBars, ex.Message), error: true);
        }
    }

    /// <summary>
    /// The ⚙ menu's Thumbnail steps: a step below 100 % turned on or off, every tile climbing again at once, remembered
    /// between sessions. See workfiles/20261120-explorer-progressive-thumbnails.md § Steps.
    /// </summary>
    private void ToggleThumbnailStep(int percent)
    {
        var steps = AppSettings.ThumbnailStepPercents.ToList();
        if (!steps.Remove(percent))
        {
            steps.Add(percent);
        }

        this._explorer.SetThumbnailSteps(ThumbnailSteps.Normalize(steps), AppSettings.ThumbnailWorkers);
        try
        {
            AppSettings.SaveThumbnailStepPercents(steps);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedThumbnailSteps, ex.Message), error: true);
        }
    }

    /// <summary>The ⚙ menu's Thumbnail workers: how many of the tiles' pictures load at once, from the next one, remembered between sessions.</summary>
    private void SetThumbnailWorkers(int workers)
    {
        this._explorer.SetThumbnailSteps(AppSettings.ThumbnailStepPercents, workers);
        try
        {
            AppSettings.SaveThumbnailWorkers(workers);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedThumbnailWorkers, ex.Message), error: true);
        }
    }

    /// <summary>
    /// The ⚙ menu's Thumbnails pass: the file explorer's disk thumbnail cache filled in the background, or at display only;
    /// remembered between sessions (workfiles/20261120-explorer-faster-thumbnails.md § Filling).
    /// </summary>
    private void ToggleThumbnailsPass()
    {
        bool enable = !this._explorer.ThumbnailsPass;
        this._explorer.ThumbnailsPass = enable;
        this._thumbnailsPass.Checked = enable;
        try
        {
            AppSettings.SaveThumbnailsPass(enable);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedThumbnailsPass, ex.Message), error: true);
        }
    }

    /// <summary>
    /// The ⚙ menu's Forget thumbnails…: once confirmed — the size freed named —, the file explorer's disk thumbnail caches
    /// deleted, made again by the tiles and the Thumbnails pass (workfiles/20261120-explorer-faster-thumbnails.md § Forgetting).
    /// </summary>
    private void ForgetThumbnails()
    {
        if (MessageBox.Show(
                this,
                Texts.Format(Strings.MainForgetThumbnailsAsk, FileSizes.Text(this._explorer.ThumbnailCacheBytes)),
                Strings.MainForgetThumbnailsCaption,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK)
        {
            return;
        }

        this._explorer.ForgetThumbnails();
    }

    /// <summary>The ⚙ menu's File explorer pages per load: applied from the explorer's next load, remembered between sessions.</summary>
    private void SetExplorerPagesPerLoad(int pages)
    {
        _explorer.PagesPerLoad = pages;
        try
        {
            AppSettings.SaveExplorerPagesPerLoad(pages);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerPages, ex.Message), error: true);
        }
    }

    /// <summary>
    /// The ⚙ menu's Search file contents (OCR): the file explorer starts or stops extracting the files'
    /// content texts — those already extracted still searched — and the choice is remembered between sessions.
    /// </summary>
    private void ToggleExplorerContentSearch()
    {
        bool enable = !_explorer.ContentSearch;
        _explorer.ContentSearch = enable;
        this._explorerContentSearch.Checked = enable;
        try
        {
            AppSettings.SaveExplorerContentSearch(enable);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedContentSearch, ex.Message), error: true);
        }

        if (enable && !OcrEngineFiles.IsAvailable)
        {
            this.OfferOcrEngineDownload();
        }
    }

    /// <summary>
    /// The OCR engine missing as the content search is turned on: the Component updates window opened on its rows. The
    /// content search stays on — it reads the images with Windows OCR meanwhile. See
    /// workfiles/20261102-component-update-verification.md § Components Window.
    /// </summary>
    private void OfferOcrEngineDownload() =>
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.OcrModels, ComponentRegistry.OnnxRuntime, ComponentRegistry.SkiaSharp).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedOcrEngine));

    /// <summary>
    /// The ⚙ menu's Face analysis: the file explorer starts or stops looking for the faces — those already
    /// found kept — and the choice is remembered between sessions; turned on without its engine, its
    /// download is offered. See workfiles/20261027-face-detection.md § Privacy.
    /// </summary>
    private void ToggleFaceAnalysis()
    {
        bool enable = !this._explorer.FaceAnalysis;
        this._explorer.FaceAnalysis = enable;
        this._faceAnalysis.Checked = enable;
        try
        {
            AppSettings.SaveFaceAnalysis(enable);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedFaceAnalysis, ex.Message), error: true);
        }

        if (enable && !FaceEngineFiles.IsAvailable)
        {
            this.OfferFaceEngineDownload();
        }
    }

    /// <summary>
    /// The face engine missing — the face analysis turned on, the People view's invitation: the Component updates window
    /// opened on its rows, the face analysis turned off again (workfiles/20261102-component-update-verification.md
    /// § Components Window).
    /// </summary>
    private void OfferFaceEngineDownload()
    {
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.FaceDetection, ComponentRegistry.FaceRecognition, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedFaceEngine));
        if (this._explorer.FaceAnalysis && !FaceEngineFiles.IsAvailable)
        {
            this.ToggleFaceAnalysis();
        }
    }

    /// <summary>
    /// The ⚙ menu's Forget faces…: once confirmed, every face found and every decision on the people
    /// deleted, and the face analysis turned off — remembered. See workfiles/20261027-face-detection.md § Privacy.
    /// </summary>
    private void ForgetFaces()
    {
        if (MessageBox.Show(
                this,
                Strings.MainForgetFacesAsk,
                Strings.MainForgetFacesCaption,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK)
        {
            return;
        }

        if (this._explorer.FaceAnalysis)
        {
            this.ToggleFaceAnalysis();
        }

        this._explorer.ForgetFaces();
    }

    /// <summary>
    /// A right click on a cell holding an image: its context menu — Copy cell
    /// (workfiles/20261029-copy-single-cell.md), and Find similar images while the visual analysis can run
    /// (workfiles/20261027-image-content-analysis.md § Similar Images).
    /// </summary>
    private void ShowCellMenu(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
        {
            return;
        }

        // Over a layer taking the mouse, its own menu (workfiles/20261029-duplicate-layer.md § The Context Menu).
        if (this._preview.LayerForMenu(e.Location) is { } layer)
        {
            this.ShowLayerMenu(layer, this._preview, e.Location);
            return;
        }

        int cell = this._preview.CellAt(e.Location);
        if (cell < 0 || cell >= this._preview.Images.Count)
        {
            return;
        }

        this._cellMenuCell = cell;
        this._copyCell.Enabled = !this.IsExporting;
        var menuImage = this._preview.Images[cell];
        this._saveDownloadedCell.Visible = DownloadedContent.Holds(menuImage.FilePath);
        this._saveDownloadedCell.Enabled = !this.IsExporting && File.Exists(menuImage.FilePath);
        this._saveToDefaultCell.Visible = this._saveDownloadedCell.Visible;
        FileExplorerPanel.ShowSaveToDefault(this._saveToDefaultCell, File.Exists(menuImage.FilePath) ? menuImage.FilePath : null);
        this._saveToDefaultCell.Enabled &= !this.IsExporting;
        this._saveUpscaledCell.Visible = menuImage.Upscales;
        this._saveUpscaledCell.Enabled = !this.IsExporting && menuImage.Look.IsActive(ImageEffect.Upscale) && !menuImage.UpscalePending;
        this._findSimilarCell.Visible = this._explorer.CanFindSimilar;
        this._cellMenu.Tag = this._preview.Images[cell];
        this._cellMenu.Show(this._preview, e.Location);
    }

    /// <summary>The file explorer lists the images closest to a cell's: its file's, else its frame's.</summary>
    private void FindSimilar(SourceImage image)
    {
        string name = image.FilePath is { } path ? Path.GetFileName(path) : Strings.MainUpscaleNameCell;
        _ = this._explorer.FindSimilarAsync(image.Bitmap, name, image.FilePath);
    }

    /// <summary>
    /// The ⚙ menu's Visual analysis: the file explorer starts or stops looking at what the images show —
    /// what was found kept — and the choice is remembered between sessions; turned on, the user's tags file
    /// is created next to the exe when missing, and without its engine, its download is offered. See
    /// workfiles/20261027-image-content-analysis.md § Engine Offer.
    /// </summary>
    private void ToggleVisualAnalysis()
    {
        bool enable = !this._explorer.VisualAnalysis;
        this._explorer.VisualAnalysis = enable;
        this._visualAnalysis.Checked = enable;
        try
        {
            AppSettings.SaveVisualAnalysis(enable);
            if (enable)
            {
                VisionTags.CreateUserFile();
            }
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedVisualAnalysis, ex.Message), error: true);
        }

        if (enable && !VisionEngineFiles.IsAvailable)
        {
            this.OfferVisionEngineDownload();
        }
    }

    /// <summary>The ⚙ menu's Captions: as <see cref="ToggleVisualAnalysis"/>, for the captions and their engine.</summary>
    private void ToggleCaptions()
    {
        bool enable = !this._explorer.Captions;
        this._explorer.Captions = enable;
        this._captions.Checked = enable;
        try
        {
            AppSettings.SaveCaptions(enable);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedCaptions, ex.Message), error: true);
        }

        if (enable && !CaptionEngineFiles.IsAvailable)
        {
            this.OfferCaptionEngineDownload();
        }
    }

    /// <summary>
    /// The ⚙ menu's French search: the searches under 💡 translated from French into English, or no more — the choice
    /// remembered between sessions; turned on without the translation engine, its download is offered. See
    /// workfiles/20261117-french-explorer-search.md § Query Translation.
    /// </summary>
    private void ToggleFrenchSearch()
    {
        bool enable = !this._explorer.FrenchSearch;
        this._explorer.FrenchSearch = enable;
        this._frenchSearch.Checked = enable;
        try
        {
            AppSettings.SaveFrenchSearch(enable);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedFrenchSearch, ex.Message), error: true);
        }

        if (enable && !TranslationEngineFiles.IsAvailable)
        {
            this.OfferTranslationEngineDownload();
        }
    }

    /// <summary>As <see cref="OfferCaptionEngineDownload"/>, for the translation engine and the French search.</summary>
    private void OfferTranslationEngineDownload()
    {
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.TranslationModels, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedTranslationEngine));
        if (this._explorer.FrenchSearch && !TranslationEngineFiles.IsAvailable)
        {
            this.ToggleFrenchSearch();
        }
    }

    /// <summary>
    /// The vision engine missing as the visual analysis is turned on: the Component updates window opened on its rows, the
    /// visual analysis turned off again (workfiles/20261102-component-update-verification.md § Components Window).
    /// </summary>
    private void OfferVisionEngineDownload()
    {
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.VisionModels, ComponentRegistry.VisionTokenizer, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedVisionEngine));
        if (this._explorer.VisualAnalysis && !VisionEngineFiles.IsAvailable)
        {
            this.ToggleVisualAnalysis();
        }
    }

    /// <summary>As <see cref="OfferVisionEngineDownload"/>, for the caption engine and the captions.</summary>
    private void OfferCaptionEngineDownload()
    {
        this.ShowComponents(new ComponentNeed(
            ComponentRegistry.Of(ComponentRegistry.CaptionModels, ComponentRegistry.OnnxRuntime).Where(c => !c.IsInstalled).ToList(),
            Strings.MainNeedCaptionEngine));
        if (this._explorer.Captions && !CaptionEngineFiles.IsAvailable)
        {
            this.ToggleCaptions();
        }
    }

    /// <summary>
    /// The ⚙ menu's Forget visual analysis…: once confirmed, every embedding, tag and caption deleted, and
    /// the visual analysis and the captions turned off — remembered. See
    /// workfiles/20261027-image-content-analysis.md § Engine Offer.
    /// </summary>
    private void ForgetVisualAnalysis()
    {
        if (MessageBox.Show(
                this,
                Strings.MainForgetVisualAsk,
                Strings.MainForgetVisualCaption,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK)
        {
            return;
        }

        if (this._explorer.VisualAnalysis)
        {
            this.ToggleVisualAnalysis();
        }

        if (this._explorer.Captions)
        {
            this.ToggleCaptions();
        }

        this._explorer.ForgetVisualAnalysis();
    }

    /// <summary>The ⚙ menu's Arrow color…: the standard color dialog, the color chosen applied at once and remembered between sessions.</summary>
    private void PickOcrArrowColor()
    {
        if (this._colorDialog.Show(this, this._explorer.ArrowStyle.Color) is { } color)
        {
            this.SetOcrArrow(this._explorer.ArrowStyle with { Color = color });
        }
    }

    /// <summary>
    /// The ⚙ menu's OCR result style: the light bulb's arrow drawn so at once in the file explorer's tiles,
    /// the style remembered between sessions.
    /// </summary>
    private void SetOcrArrow(OcrArrowStyle style)
    {
        this._explorer.ArrowStyle = style;
        this.UpdateOcrArrowColorSwatch();
        try
        {
            AppSettings.SaveOcrArrow(style);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedOcrResultStyle, ex.Message), error: true);
        }
    }

    /// <summary>The file explorer's view was switched or another folder opened: both remembered between sessions.</summary>
    private void SaveExplorerFolderView()
    {
        try
        {
            AppSettings.SaveExplorerMode(this._explorer.Mode, _explorer.OpenFolder);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerFolderView, ex.Message), error: true);
        }
    }

    /// <summary>The file explorer's order of the files was changed by the user: remembered between sessions.</summary>
    private void SaveExplorerFileOrder()
    {
        try
        {
            AppSettings.SaveExplorerFileOrder(this._explorer.FileOrder);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerOrder, ex.Message), error: true);
        }
    }

    /// <summary>A file explorer groups button was clicked: the folder view's and the search's groups remembered between sessions.</summary>
    private void SaveExplorerGroups()
    {
        try
        {
            AppSettings.SaveExplorerGroups(this._explorer.FolderGroups, this._explorer.SearchGroups);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerGroups, ex.Message), error: true);
        }
    }

    /// <summary>A checkbox of the ⚙ menu's File explorer groups, for the group of <paramref name="id"/>.</summary>
    private ToolStripMenuItem GroupItem(string id, string title)
    {
        var item = new ToolStripMenuItem(title) { Tag = id, ToolTipText = GroupTip(id) };
        UiIcons.Set(item, GroupIcon(id));
        item.Click += (_, _) => this.TogglePattern(id);
        return item;
    }

    /// <summary>
    /// The ⚙ menu's File explorer groups: a name group turned on or off, the folder view made again, the
    /// choice remembered between sessions. See workfiles/20261103-file-explorer-groups.md.
    /// </summary>
    private void TogglePattern(string id)
    {
        var off = new HashSet<string>(this._explorer.PatternsOff, StringComparer.Ordinal);
        if (!off.Remove(id))
        {
            off.Add(id);
        }

        this._explorer.PatternsOff = off;
        this.SavePatternsOff();
    }

    /// <summary>The name groups turned off — from the ⚙ menu or the Series button — remembered between sessions.</summary>
    private void SavePatternsOff()
    {
        try
        {
            AppSettings.SaveExplorerPatternsOff(this._explorer.PatternsOff);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerGroups, ex.Message), error: true);
        }
    }

    private static UiIcon GroupIcon(string id) => id switch
    {
        NamePatterns.SeriesId => UiIcons.Series,
        "Camera" => UiIcons.Camera,
        "Screenshots" => UiIcons.Screenshots,
        "Messaging" => UiIcons.Messaging,
        "AI" => UiIcons.Ai,
        "GenericNames" => UiIcons.GenericNames,
        "Identifiers" => UiIcons.Identifiers,
        "ShortCodes" => UiIcons.ShortCodes,
        "DateStamps" => UiIcons.DateStamps,
        "Timestamps" => UiIcons.Timestamps,
        "Numbers" => UiIcons.Numbers,
        NamePatterns.DetectedSourcesId => UiIcons.DetectedSources,
        _ => UiIcons.Sources,
    };

    private static string GroupTip(string id) => id switch
    {
        NamePatterns.SeriesId => Strings.MainGroupTipSeries,
        "Camera" => Strings.MainGroupTipCamera,
        "Screenshots" => Strings.MainGroupTipScreenshots,
        "Messaging" => Strings.MainGroupTipMessaging,
        "AI" => Strings.MainGroupTipAi,
        "GenericNames" => Strings.MainGroupTipGenericNames,
        "Identifiers" => Strings.MainGroupTipIdentifiers,
        "ShortCodes" => Strings.MainGroupTipShortCodes,
        "DateStamps" => Strings.MainGroupTipDateStamps,
        "Timestamps" => Strings.MainGroupTipTimestamps,
        "Numbers" => Strings.MainGroupTipNumbers,
        NamePatterns.DetectedSourcesId => Strings.MainGroupTipDetectedSources,
        _ => Texts.Format(Strings.MainGroupTipSource, id),
    };

    /// <summary>The file explorer's view was switched by the user: remembered between sessions.</summary>
    private void SaveExplorerView()
    {
        try
        {
            AppSettings.SaveExplorerView(this._explorer.View);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerView, ex.Message), error: true);
        }
    }

    /// <summary>The file explorer's tile size was changed by the user: remembered between sessions.</summary>
    private void SaveExplorerTileSize()
    {
        try
        {
            AppSettings.SaveExplorerTileSize(_explorer.TileSize);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedExplorerTileSize, ex.Message), error: true);
        }
    }

    /// <summary>The splitter's bounds in device pixels: the explorer's narrowest, and the room the preview keeps.</summary>
    private void ApplyExplorerSplitterBounds()
    {
        _explorerSplitter.MinSize = LogicalToDeviceUnits(FileExplorerPanel.MinOpenWidth);
        _explorerSplitter.MinExtra = LogicalToDeviceUnits(320);
    }

    /// <summary>
    /// The window closes or hides: its normal size — the one before it was maximized or minimized — is
    /// remembered between sessions, in logical pixels, with the monitor it stands on, once it was opened
    /// in this session (a hidden start quit from the tray is not a use).
    /// </summary>
    private void SaveWindowPlacement()
    {
        if (!_opened || !this._savesWindowSize)
        {
            return;
        }

        // Maximized or minimized, the normal bounds minus the frame give the normal client size.
        var client = WindowState == FormWindowState.Normal ? ClientSize : RestoreBounds.Size - SizeFromClientSize(Size.Empty);

        // The monitor holding most of the window; minimized, Windows answers with its normal position's.
        string screen = Screen.FromControl(this).DeviceName;
        try
        {
            AppSettings.SaveWindowPlacement(new Size(DeviceToLogicalUnits(client.Width), DeviceToLogicalUnits(client.Height)), screen);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            ShowStatus(Texts.Format(Strings.MainStatusNotSavedWindowPlacement, ex.Message), error: true);
        }
    }

    /// <summary>The reverse of <see cref="Control.LogicalToDeviceUnits(int)"/>: device pixels to 96 DPI ones.</summary>
    private int DeviceToLogicalUnits(int value) => (int)Math.Round(value * 96.0 / DeviceDpi);

    /// <summary>The borders as they stand, to the preview, then to the row and the output buttons.</summary>
    private void ApplyBorders()
    {
        _preview.Borders = ActiveBorders;
        UpdateButtons();
    }

    /// <summary>
    /// Shows the borders' options, their kept settings while they are off; the inner lines and the outer
    /// frame disabled for the corner brackets.
    /// </summary>
    private void UpdateBorders()
    {
        bool syncing = _syncingEffects;
        _syncingEffects = true;
        _bordersStyle.SelectedIndex = (int)_borders.Pattern;
        _bordersThickness.Value = (int)Math.Round(_borders.Thickness * 1000);
        _bordersOpacity.Value = (int)Math.Round(_borders.Opacity * 100);
        this._bordersInnerLines.Checked = this._borders.InnerLines;
        _bordersOuterFrame.Checked = _borders.OuterFrame;
        _bordersRounded.Checked = _borders.Rounded;
        _syncingEffects = syncing;
        if (this._bordersSwatchColor != this._borders.Color)
        {
            this.UpdateBorderColorSwatch();
        }

        _bordersThicknessLabel.Text = ThicknessText(_bordersThickness.Value);
        _bordersOpacityLabel.Text = OpacityText(_bordersOpacity.Value);
        this._bordersInnerLines.Enabled = this._borders.IsLineStyle;
        _bordersOuterFrame.Enabled = _borders.IsLineStyle;

        // Outside the Twitter format the corners are not rounded, their setting kept. A disabled
        // checkbox shows no tooltip: its text says why.
        _bordersRounded.Enabled = TwitterCornersApply;
        _bordersRounded.Text = TwitterCornersApply ? Strings.MainBordersTwitterCorners : Strings.MainBordersTwitterCornersOnly;

        // Only the corner brackets lie over the images.
    }

    /// <summary>The borders' width, from thousandths of the grid's shorter side.</summary>
    private static string ThicknessText(int thousandths) => Texts.Format(Strings.MainLabelThickness, thousandths / 10.0);

    /// <summary>Why <paramref name="effect"/> does not apply to <paramref name="image"/>; <c>null</c> when it does.</summary>
    private static string? Unavailable(ImageEffect effect, SourceImage? image) => effect switch
    {
        ImageEffect.Frames when image is { IsAnimated: false } => Strings.MainUnavailableFrames,
        ImageEffect.Volume when image is { HasSound: false } => Strings.MainUnavailableVolume,
        ImageEffect.Cutout when image is { CutsOut: false } => Strings.MainUnavailableCutout,
        ImageEffect.Upscale when image is { Upscales: false } => Strings.MainUnavailableUpscale,
        ImageEffect.Upscale when image is not null && !UpscaleEffect.Fits(image.UpscaleSize, UpscaleEffect.Factors[0]) => Texts.Format(Strings.MainUnavailableUpscaleTooLarge, CanvasSizer.MaxLongSide),
        _ => null,
    };

    /// <summary>Shows a message that stays until the next one replaces it; errors in red.</summary>
    /// <summary>
    /// Writes the maximum zoom applied into the settings file when it does not hold it — missing, out
    /// of range or unreadable — so the file always shows it; a failed write says so, the value applied
    /// all the same.
    /// </summary>
    private void WriteMaxZoom()
    {
        if (AppSettings.HoldsMaxZoom)
        {
            return;
        }

        try
        {
            AppSettings.SaveMaxZoom(AppSettings.MaxZoom);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusMaxZoomNotWritten, AppSettings.FileName, ex.Message), error: true);
        }
    }

    /// <summary>
    /// Shows <paramref name="message"/> on the status line. <paramref name="savedFile"/>, the file a Save or a Copy
    /// has just written, shows the Open directory link on it; every other message hides the link, so it never
    /// outlives the message it belongs to (workfiles/20261105-open-directory-link.md).
    /// </summary>
    private void ShowStatus(string message, bool error = false, string? savedFile = null)
    {
        _status.ForeColor = error ? Color.Firebrick : SystemColors.ControlText;
        _status.Text = message;
        this._savedFile = error ? null : savedFile;
        if (this._savedFile is { } saved)
        {
            this._toolTip.SetToolTip(this._openFolderLink, saved);
        }

        this._openFolderLink.Visible = this._savedFile is not null;
    }

    /// <summary>The Open directory link's 📂 before its text, at <paramref name="size"/> device pixels (RULES.md § Icons).</summary>
    private void UpdateOpenFolderLinkIcon(int size)
    {
        var previous = this._openFolderLink.Image;
        this._openFolderLink.Image = UiIcons.OpenFolder.Copy(size);
        this._openFolderLink.Padding = new Padding(size + this.LogicalToDeviceUnits(4), 0, 0, 0);
        this._openFolderLink.MinimumSize = new Size(0, size);
        previous?.Dispose();
    }

    /// <summary>
    /// Opens Explorer on the folder of an image's file, the file selected. A file moved or deleted
    /// since it was loaded opens its folder, if still there, and says so.
    /// </summary>
    private void ShowInExplorer(string path)
    {
        bool exists = File.Exists(path);
        string? folder = Path.GetDirectoryName(path);
        string? arguments = exists ? $"/select,\"{path}\""
            : Directory.Exists(folder) ? $"\"{folder}\""
            : null;
        if (!exists)
        {
            ShowStatus(Texts.Format(Strings.MainStatusFileNotFound, path), error: true);
        }

        if (arguments is null)
        {
            return;
        }

        try
        {
            Process.Start("explorer.exe", arguments)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            ShowStatus(Texts.Format(Strings.MainStatusExplorerNotOpened, ex.Message), error: true);
        }
    }

    /// <summary>
    /// Caps the status text to the width its column leaves once the buttons around it are laid out,
    /// so that a long message wraps instead of pushing them out of the window.
    /// </summary>
    private void FitStatusWidth()
    {
        int width = _bottom.ClientSize.Width - _bottom.Padding.Horizontal
            - _clearButton.Width - _clearButton.Margin.Horizontal
            - _outputButtons.Width - _outputButtons.Margin.Horizontal
            - _statusLine.Margin.Horizontal - _status.Margin.Horizontal
            - (_cancelButton.Visible ? _cancelButton.Width + _cancelButton.Margin.Horizontal : 0)
            - (this._openFolderLink.Visible ? this._openFolderLink.Width + this._openFolderLink.Margin.Horizontal : 0);
        var maximum = new Size(Math.Max(1, width), 0);
        if (_status.MaximumSize != maximum)
        {
            _status.MaximumSize = maximum;
        }
    }

    private static string Files(int count) => Texts.Format(count == 1 ? Strings.MainFileOne : Strings.MainFileMany, count);
}
