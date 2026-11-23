using System.Drawing.Drawing2D;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The URL zone, the file explorer's last row (see workfiles/20261009-url-content.md § URL Zone): a URL
/// typed or pasted, Load — or Enter — fetches the media behind it into the temp folder, a loader then
/// the media's thumbnail showing in the preview at the left, which is dragged into a cell like a tile.
/// A title naming the sources, then one compact row: the preview, then the field and its button over a
/// caption saying where the load stands — the ready media's name, size, dimensions and duration (see
/// workfiles/20261107-content-download-improvements.md). Neither persisted nor in the undo history.
/// </summary>
internal sealed class UrlZone : Panel
{
    /// <summary>The zone's height in logical pixels: the separator's band, the title and the preview.</summary>
    public const int LogicalHeight = SeparatorBand + TitleHeight + PreviewSide;

    // In logical pixels: the preview's side, the band above the row holding the separator line, the
    // title's line, the gap between the preview and the field.
    private const int PreviewSide = 56;
    private const int SeparatorBand = 7;
    private const int TitleHeight = 20;
    private const int PreviewGap = 6;

    private static string Placeholder => Strings.CompUrlPlaceholder;
    private static string EmptyCaption => Strings.CompUrlEmptyCaption;
    private static string ResolvingCaption => Strings.CompUrlResolving;
    private static string InstallLink => Strings.CompUrlInstallLink;
    private static string CompanionsLink => Strings.CompUrlCompanionsLink;
    private static string MergingCaption => Strings.CompUrlMerging;
    private static string GoneCaption => Strings.CompUrlGone;
    private static string ReadyTooltip => Strings.CompUrlReadyTooltip;

    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty };
    private readonly UrlPreview _preview = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _fieldRow = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = Padding.Empty };
    private readonly TextBox _url = new() { PlaceholderText = Placeholder, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 3, 0) };
    private readonly Button _load = new() { Text = Strings.CompUrlLoad, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right, Enabled = false, Margin = Padding.Empty };
    // Anchored on its four sides, never docked: a docked label takes back its first size at each new text
    // (Label.AdjustSize), leaving its cell's width — the ready media's name then cut down to "…"
    // (workfiles/20261114-x-account-login.md Iteration 6).
    private readonly LinkLabel _caption = new()
    {
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = Padding.Empty,
    };

    // Under the caption, what is known of the ready media's origin (workfiles/20261114-x-account-login.md § URL Zone Caption).
    private readonly UrlOriginLine _origin = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty };
    private readonly UrlTitle _title = new() { Dock = DockStyle.Top, Margin = Padding.Empty };
    private readonly ToolTip _toolTip = new();

    // The ready media's caption, fitted again when the zone's width changes: its name, the text made of it,
    // and the length of the link at its start (0 for none).
    private string? _captionName;
    private Func<string, string>? _captionOf;
    private int _captionLink;

    // A file tile's menu on the ready media (see workfiles/20261014-url-zone-context-menu.md).
    private readonly ContextMenuStrip _menu = new();

    // Save to <folder>, after Save…: its label read again at each opening (workfiles/20261121-save-to-default-folder.md).
    private readonly ToolStripMenuItem _saveToDefault = new(Strings.ExplorerMenuSaveToDefault);

    // The load running — a newer one cancels it; the downloaded media once ready; the URL an install
    // offer was made for, loaded again once installed, and what it offers; where the preview was
    // pressed, for its drag.
    private CancellationTokenSource? _loading;
    private string? _path;
    private Uri? _installFor;
    private InstallOffer _offer;
    private Point? _pressedAt;

    public UrlZone()
    {
        this._layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PreviewSide + PreviewGap));
        this._layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        this._layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        this._layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        this._layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        this._fieldRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        this._fieldRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        this._fieldRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        this._fieldRow.Controls.Add(this._url, 0, 0);
        this._fieldRow.Controls.Add(this._load, 1, 0);
        this._layout.Controls.Add(this._preview, 0, 0);
        this._layout.SetRowSpan(this._preview, 3);
        this._layout.Controls.Add(this._fieldRow, 1, 0);
        this._layout.Controls.Add(this._caption, 1, 1);
        this._layout.Controls.Add(this._origin, 1, 2);

        // Docked in reverse order: the title, added last, takes the top first, the layout the rest.
        this.Controls.Add(this._layout);
        this.Controls.Add(this._title);

        this._toolTip.SetToolTip(this._load, Strings.CompUrlLoadTip);
        this._toolTip.SetToolTip(this._title, Strings.CompUrlTitleTip);
        this._caption.SizeChanged += (_, _) => this.FitCaption();
        this._url.TextChanged += (_, _) => this._load.Enabled = this._url.Text.Trim().Length > 0;
        this._url.KeyDown += OnUrlKeyDown;
        this._load.Click += async (_, _) => await this.LoadAsync();
        this._caption.LinkClicked += async (_, _) => await (this._offer switch
        {
            InstallOffer.Companions => this.OfferCompanionsAsync(),
            InstallOffer.SignIn => this.OfferSignInAsync(),
            _ => this.OfferInstallAsync(),
        });
        this._preview.MouseDown += OnPreviewMouseDown;
        this._preview.MouseMove += OnPreviewMouseMove;
        this._preview.MouseUp += (_, _) => this._pressedAt = null;
        this._saveToDefault.Click += (_, _) => this.RequestFileAction(FileAction.SaveToDefault);
        UiIcons.Set(this._saveToDefault, UiIcons.SaveToDefault);
        this._menu.Items.AddRange([
            this.MenuItem(FileExplorerPanel.CopyText, FileAction.Copy, UiIcons.Copy),
            this.MenuItem(FileExplorerPanel.CopyPngText, FileAction.CopyPng, UiIcons.Png),
            this.MenuItem(FileExplorerPanel.CopyFullPathText, FileAction.CopyFullPath, UiIcons.CopyPath),
            new ToolStripSeparator(),
            this.MenuItem(FileExplorerPanel.OpenFileLocationText, FileAction.OpenFileLocation, UiIcons.OpenFolder),
            this.MenuItem(FileExplorerPanel.SaveText, FileAction.Save, UiIcons.Save),
            this._saveToDefault,
        ]);
        UiIcons.Attach(this._menu);
        this._menu.Opening += (_, e) =>
        {
            e.Cancel = this._preview.State != PreviewState.Ready;
            FileExplorerPanel.ShowSaveToDefault(this._saveToDefault, this._path is { } path && File.Exists(path) ? path : null);
        };
        this._preview.ContextMenuStrip = this._menu;

        this.ApplyMetrics();
        this.ShowEmpty();
    }

    /// <summary>The ready media was dragged past the threshold: its file, to be dragged like a tile's.</summary>
    public event EventHandler<string>? DragRequested;

    /// <summary>An entry of the ready media's menu was chosen: its file, still there, and the entry.</summary>
    public event EventHandler<(string Path, FileAction Action)>? FileActionRequested;

    /// <summary>The entries of the ready media's menu, a file tile's.</summary>
    public enum FileAction
    {
        Copy,
        CopyPng,
        CopyFullPath,
        OpenFileLocation,

        /// <summary>Its file copied where the user chooses (workfiles/20261107-save-downloaded-content.md).</summary>
        Save,

        /// <summary>Its file copied into its kind's default folder (workfiles/20261121-save-to-default-folder.md).</summary>
        SaveToDefault,
    }

    /// <summary>
    /// A load succeeded: its URL, its result, its facts and its thumbnail at <see cref="DownloadHistory.ThumbnailSide"/>
    /// — for the download history, which owns the thumbnail (workfiles/20261120-download-history.md § An Entry).
    /// </summary>
    public event EventHandler<LoadedMedia>? Loaded;

    /// <summary>What <see cref="Loaded"/> gives: the thumbnail, null when none could be made, to be disposed by the handler.</summary>
    public sealed record LoadedMedia(Uri Url, UrlLoadResult Result, Size? Dimensions, TimeSpan? Duration, Bitmap? Thumbnail);

    /// <summary>
    /// A previous load whose file is gone (the Downloads view): its URL put back into the field and focused, any load
    /// running cancelled, the caption inviting to click Load — nothing downloaded by itself
    /// (workfiles/20261120-download-history.md § The Downloads View).
    /// </summary>
    public void ShowUrl(string url)
    {
        this.CancelLoad();
        this._path = null;
        this._installFor = null;
        this._url.Text = url;
        this._preview.Display(PreviewState.Empty, null, video: false);
        this._toolTip.SetToolTip(this._preview, null);
        this.SetCaption(Strings.CompUrlLoadAgain, error: false);
        this._url.Focus();
        this._url.SelectAll();
    }

    /// <summary>The URL field has the focus: the keys editing text are its own.</summary>
    public bool IsEditingText => this._url.Focused;

    /// <summary>Ctrl+L: the URL field focused, its text selected, as a browser's address bar.</summary>
    public void FocusField()
    {
        this._url.Focus();
        this._url.SelectAll();
    }

    /// <summary>yt-dlp or its companions missing: the Component updates window to open on them, what they are for said.</summary>
    public event EventHandler<ComponentNeed>? ComponentsRequested;

    /// <summary>
    /// The companions' offer — the zone's link: the Component updates window opened on Deno and ffmpeg, which install
    /// there (workfiles/20261102-component-update-verification.md § Components Window). Load the URL again once they are.
    /// </summary>
    public Task OfferCompanionsAsync()
    {
        this.ComponentsRequested?.Invoke(this, new ComponentNeed(
            Components.ComponentRegistry.Of(Components.ComponentRegistry.Deno, Components.ComponentRegistry.Ffmpeg).Where(c => !c.IsInstalled).ToList(),
            Strings.CompUrlCompanionsNeed));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The sign-in offer's link was clicked: the X sign-in window to open, modal — its handler saying whether an account
    /// is signed in once it closes (workfiles/20261114-x-account-login.md § Resolution Chain).
    /// </summary>
    public event EventHandler<XSignInRequest>? SignInRequested;

    /// <summary>
    /// The sign-in offer — the zone's link on an X post shown to signed-in accounts only: the sign-in window, then the
    /// URL loaded again once an account is signed in.
    /// </summary>
    private Task OfferSignInAsync()
    {
        var request = new XSignInRequest();
        this.SignInRequested?.Invoke(this, request);
        return request.SignedIn && this._installFor is { } url
            ? this.RunAsync(url, ResolvingCaption, (target, progress, token) => UrlResolver.LoadAsync(target!, progress, token))
            : Task.CompletedTask;
    }

    /// <summary>The preview's column and the separator's band, in device units.</summary>
    private void ApplyMetrics()
    {
        this._layout.ColumnStyles[0].Width = this.LogicalToDeviceUnits(PreviewSide + PreviewGap);
        this._preview.Margin = new Padding(0, 0, this.LogicalToDeviceUnits(PreviewGap), 0);
        this.Padding = new Padding(0, this.LogicalToDeviceUnits(SeparatorBand), 0, 0);
        this._title.Height = this.LogicalToDeviceUnits(TitleHeight);
        this._origin.Height = this._origin.LineHeight;
        UiIcons.SetImage(this._load, UiIcons.Download, this.LogicalToDeviceUnits(UiIcons.LogicalSize));
        this.Invalidate();
    }

    private async void OnUrlKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (this._load.Enabled)
            {
                await this.LoadAsync();
            }
        }
    }

    private Task LoadAsync()
    {
        if (UrlResolver.Parse(this._url.Text) is not { } url)
        {
            this.CancelLoad();
            this.ShowFailed(Strings.CompUrlNotAddress);
            return Task.CompletedTask;
        }

        return this.RunAsync(url, ResolvingCaption, (target, progress, token) => UrlResolver.LoadAsync(target!, progress, token));
    }

    /// <summary>
    /// The install offer's link: the Component updates window opened on yt-dlp and its companions missing, which install
    /// there. Load the URL again once they are.
    /// </summary>
    private Task OfferInstallAsync()
    {
        this.ComponentsRequested?.Invoke(this, new ComponentNeed(
            Components.ComponentRegistry.Of(Components.ComponentRegistry.YtDlp, Components.ComponentRegistry.Deno, Components.ComponentRegistry.Ffmpeg).Where(c => !c.IsInstalled).ToList(),
            Strings.CompUrlYtDlpNeed));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Runs one load — cancelling the one before — showing its steps, then its thumbnail or why it failed.
    /// Only the latest load touches the zone.
    /// </summary>
    private async Task RunAsync(Uri? url, string caption, Func<Uri?, IProgress<UrlLoadStep>, CancellationToken, Task<UrlLoadResult>> load)
    {
        this.CancelLoad();
        var cts = new CancellationTokenSource();
        this._loading = cts;
        this._path = null;
        this._installFor = null;
        this.ShowBusy(caption);
        int side = this.LogicalToDeviceUnits(PreviewSide);

        // yt-dlp loaded it without a companion: the file may be smaller than the site offers.
        bool withoutCompanions = false;
        var progress = new Progress<UrlLoadStep>(step =>
        {
            if (this._loading == cts)
            {
                withoutCompanions |= step is YtDlpStep { CompanionsMissing: true };
                this.OnStep(step, cts);
            }
        });
        try
        {
            var result = await Task.Run(() => load(url, progress, cts.Token), cts.Token);
            var (thumbnail, facts, kept) = await Task.Run(() => Inspect(result.Path, side, DownloadHistory.ThumbnailSide));
            if (this._loading != cts)
            {
                thumbnail?.Dispose();
                kept?.Dispose();
                return;
            }

            if (url is not null && this.Loaded is { } loaded)
            {
                loaded(this, new LoadedMedia(url, result, facts.Size, facts.Duration, kept));
            }
            else
            {
                kept?.Dispose();
            }

            var origin = UrlCaption.Origin(result.Rating, result.WithAccount);
            this.ShowReady(result.Path, thumbnail, facts, origin);
            if (withoutCompanions && url is not null && YtDlpCompanions.Missing.Count > 0)
            {
                this.ShowCompanionsHint(url, result.Path, facts, origin);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // A newer load took over, or the zone closed.
        }
        catch (XPostRefusedException e) when (this._loading == cts && url is not null)
        {
            this.ShowSignInOffer(url, e);
        }
        catch (YtDlpMissingException) when (this._loading == cts && url is not null)
        {
            this.ShowInstallOffer(url);
        }
        catch (YtDlpCompanionsMissingException e) when (this._loading == cts && url is not null)
        {
            this.ShowCompanionsOffer(url, e.Message);
        }
        catch (UrlLoadException e) when (this._loading == cts)
        {
            this.ShowFailed(e.Message);
        }
        catch (Exception e) when (this._loading == cts && e is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException)
        {
            this.ShowFailed(e.Message);
        }
        finally
        {
            if (this._loading == cts)
            {
                this._loading = null;
            }

            cts.Dispose();
        }
    }

    private void CancelLoad()
    {
        this._loading?.Cancel();
        this._loading = null;
    }

    private void OnStep(UrlLoadStep step, CancellationTokenSource cts)
    {
        switch (step)
        {
            case ResolvingStep:
                this.SetCaption(ResolvingCaption, error: false);
                break;
            case MergingStep:
                this.SetCaption(MergingCaption, error: false);
                break;
            case PosterStep poster:
                _ = this.ShowPosterAsync(poster.Url, cts);
                break;
            case DownloadingStep downloading:
                this.SetCaption(DownloadCaption(downloading), error: false);
                break;
        }
    }

    private static string DownloadCaption(DownloadingStep step) =>
        step.Percent is { } percent ? Texts.Format(Strings.CompUrlDownloadingPercent, Texts.Number(percent, "0"))
        : step.Total is > 0 and { } total ? Texts.Format(Strings.CompUrlDownloadingPercent, Texts.Number(100.0 * step.Received / total, "0"))
        : Texts.Format(Strings.CompUrlDownloadingSize, UrlCaption.Megabytes(step.Received));

    /// <summary>The poster, under the loader while the media downloads; a poster that cannot be read is no matter.</summary>
    private async Task ShowPosterAsync(Uri url, CancellationTokenSource cts)
    {
        int side = this.LogicalToDeviceUnits(PreviewSide);
        Bitmap? poster = null;
        try
        {
            byte[] bytes = await Downloader.Client.GetByteArrayAsync(url, cts.Token);
            poster = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                using var image = Image.FromStream(stream);
                return Fit(image, side);
            });
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ArgumentException or ObjectDisposedException)
        {
            return;
        }

        if (poster is null)
        {
            return;
        }

        if (this._loading == cts && this._preview.State == PreviewState.Busy)
        {
            this._preview.SetImage(poster);
        }
        else
        {
            poster.Dispose();
        }
    }

    /// <summary>
    /// The preview's thumbnail — Windows' own, else the frame the app shows, fitted to the preview — and what the caption
    /// tells of the media: its dimensions as the app loads it and, for a content that plays frame by frame (a video, an
    /// animated GIF), its duration; each null when it cannot be read. Off the UI thread.
    /// </summary>
    private static (Bitmap? Thumbnail, MediaFacts Facts, Bitmap? Kept) Inspect(string path, int side, int keptSide)
    {
        Bitmap? thumbnail = null;
        Bitmap? kept = null;
        var facts = new MediaFacts(null, null);
        try
        {
            using var source = ImageLoader.TryLoadFile(path);
            if (source is not null)
            {
                facts = new MediaFacts(source.Bitmap.Size, source.Pages is { HasFrames: true, LoopDuration: var length } && length > TimeSpan.Zero ? length : null);
            }

            using var shell = ShellThumbnail.TryLoad(path, Math.Max(side, keptSide));
            Image? picture = shell ?? (Image?)source?.Bitmap;
            thumbnail = picture is null ? null : Fit(picture, side);
            kept = picture is null ? null : Fit(picture, keptSide);
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException or IOException or System.Runtime.InteropServices.ExternalException)
        {
            // No thumbnail, or no facts: the caption leaves out what is unknown.
        }

        return (thumbnail, facts, kept);
    }

    /// <summary><paramref name="image"/> scaled to fit a square of <paramref name="side"/>, its ratio kept.</summary>
    private static Bitmap Fit(Image image, int side)
    {
        double scale = Math.Min((double)side / image.Width, (double)side / image.Height);
        var size = new Size(Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
        var fitted = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(fitted);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(image, new Rectangle(Point.Empty, size));
        return fitted;
    }

    private void ShowEmpty()
    {
        this._preview.Display(PreviewState.Empty, null, video: false);
        this._toolTip.SetToolTip(this._preview, null);
        this.SetCaption(EmptyCaption, error: false, dim: true);
    }

    private void ShowBusy(string caption)
    {
        this._preview.Display(PreviewState.Busy, null, video: false);
        this._toolTip.SetToolTip(this._preview, null);
        this.SetCaption(caption, error: false);
    }

    private void ShowReady(string path, Bitmap? thumbnail, MediaFacts facts, IReadOnlyList<OriginPart> origin)
    {
        this._path = path;
        this._preview.Display(PreviewState.Ready, thumbnail, VideoFrames.IsVideoFile(path));
        this._toolTip.SetToolTip(this._preview, ReadyTooltip);
        string details = Details(path, facts);
        this.SetFittedCaption(path, name => $"{name}{UrlCaption.Separator}{details}", link: 0);
        this._origin.SetParts(origin);
    }

    /// <summary>The size, the dimensions and the duration of the ready media, as the caption shows them after its name.</summary>
    private static string Details(string path, MediaFacts facts) => UrlCaption.Details(new FileInfo(path).Length, facts.Size, facts.Duration);

    private void ShowFailed(string message)
    {
        this._path = null;
        this._preview.Display(PreviewState.Failed, null, video: false);
        this._toolTip.SetToolTip(this._preview, message);
        this.SetCaption(message, error: true);
    }

    /// <summary>The site needs yt-dlp, missing: the caption's link offers to install it, then loads this URL again.</summary>
    private void ShowInstallOffer(Uri url)
    {
        this.ShowFailed(Texts.Format(Strings.CompUrlInstallOffer, InstallLink, Strings.CompUrlSiteNeedsYtDlp));
        this._installFor = url;
        this._offer = InstallOffer.YtDlp;
        this._caption.Links.Add(0, InstallLink.Length);
    }

    /// <summary>yt-dlp failed without a companion: the caption's link offers to install them, then loads this URL again.</summary>
    private void ShowCompanionsOffer(Uri url, string reason)
    {
        this.ShowFailed($"{CompanionsLink} {reason}");
        this._installFor = url;
        this._offer = InstallOffer.Companions;
        this._caption.Links.Add(0, CompanionsLink.Length);
    }

    /// <summary>
    /// The media is ready, loaded by yt-dlp without a companion: the caption's link offers to install
    /// them for a larger format, then loads this URL again; its file stays draggable meanwhile.
    /// </summary>
    private void ShowCompanionsHint(Uri url, string path, MediaFacts facts, IReadOnlyList<OriginPart> origin)
    {
        string details = Details(path, facts);
        this.SetFittedCaption(path, name => Texts.Format(Strings.CompUrlCompanionsHint, CompanionsLink, name, details), CompanionsLink.Length);
        this._origin.SetParts(origin);
        this._installFor = url;
        this._offer = InstallOffer.Companions;
    }

    /// <summary>
    /// An X post shown to signed-in accounts only: the caption's link offers to sign in to X — again, when the account
    /// signed in could not read it — then loads this URL again.
    /// </summary>
    private void ShowSignInOffer(Uri url, XPostRefusedException refusal)
    {
        string link = refusal.SignedIn ? Strings.CompUrlSignInAgainLink : Strings.CompUrlSignInLink;
        this.ShowFailed($"{link} {refusal.Message}");
        this._installFor = url;
        this._offer = InstallOffer.SignIn;
        this._caption.Links.Add(0, link.Length);
    }

    /// <summary>The caption's text, no link in it, its whole text in its tooltip; the origin's line hidden, a ready media setting it again.</summary>
    private void SetCaption(string text, bool error, bool dim = false)
    {
        this._origin.SetParts([]);
        this._captionName = null;
        this._captionOf = null;
        this._caption.Text = text;
        this._caption.Links.Clear();
        this._caption.ForeColor = error ? Color.Firebrick : dim ? SystemColors.GrayText : SystemColors.ControlText;
        this._toolTip.SetToolTip(this._caption, text);
    }

    /// <summary>
    /// A ready media's caption: <paramref name="compose"/> given its file's name without its extension, the name cut
    /// to fit the zone's width — again whenever it changes — the details never; a link of <paramref name="link"/>
    /// characters at its start. The tooltip holds the whole text with the file's full name.
    /// </summary>
    private void SetFittedCaption(string path, Func<string, string> compose, int link)
    {
        this.SetCaption(compose(Path.GetFileName(path)), error: false);
        this._captionName = Path.GetFileNameWithoutExtension(path);
        this._captionOf = compose;
        this._captionLink = link;
        this.FitCaption();
    }

    private void FitCaption()
    {
        if (this._captionName is not { } name || this._captionOf is not { } compose)
        {
            return;
        }

        var font = this._caption.Font;
        int available = this._caption.ClientSize.Width - this._caption.Padding.Horizontal - this.LogicalToDeviceUnits(4);
        string text = UrlCaption.Fit(name, compose, t => TextRenderer.MeasureText(t, font, Size.Empty, TextFormatFlags.NoPadding).Width, available);
        if (text != this._caption.Text || this._caption.Links.Count != (this._captionLink > 0 ? 1 : 0))
        {
            this._caption.Text = text;
            this._caption.Links.Clear();
            if (this._captionLink > 0)
            {
                this._caption.Links.Add(0, this._captionLink);
            }
        }
    }

    private ToolStripMenuItem MenuItem(string text, FileAction action, UiIcon icon)
    {
        var item = new ToolStripMenuItem(text, null, (_, _) => this.RequestFileAction(action));
        UiIcons.Set(item, icon);
        return item;
    }

    /// <summary>A menu entry on the downloaded file, gone from the temp folder: nothing done, the zone saying so.</summary>
    private void RequestFileAction(FileAction action)
    {
        if (this._path is { } path && File.Exists(path))
        {
            this.FileActionRequested?.Invoke(this, (path, action));
        }
        else
        {
            this.ShowFailed(GoneCaption);
        }
    }

    private void OnPreviewMouseDown(object? sender, MouseEventArgs e) =>
        this._pressedAt = e.Button == MouseButtons.Left && this._preview.State == PreviewState.Ready ? e.Location : null;

    private void OnPreviewMouseMove(object? sender, MouseEventArgs e)
    {
        if (this._pressedAt is not { } start || e.Button != MouseButtons.Left)
        {
            return;
        }

        var threshold = SystemInformation.DragSize;
        if (Math.Abs(e.X - start.X) < threshold.Width && Math.Abs(e.Y - start.Y) < threshold.Height)
        {
            return;
        }

        this._pressedAt = null;
        if (this._path is { } path && File.Exists(path))
        {
            this.DragRequested?.Invoke(this, path);
        }
        else
        {
            this.ShowFailed(GoneCaption);
        }
    }

    /// <summary>What the caption tells of a ready media besides its file: its dimensions and its duration, null when unknown.</summary>
    private readonly record struct MediaFacts(Size? Size, TimeSpan? Duration);

    /// <summary>What the caption's link offers: to install yt-dlp or its companions, or to sign in to X.</summary>
    private enum InstallOffer
    {
        YtDlp,
        Companions,
        SignIn,
    }

    private enum PreviewState
    {
        Empty,
        Busy,
        Ready,
        Failed,
    }

    /// <summary>
    /// The zone's title: <b>Content download</b> in bold, then the sources in parentheses in the grey of a hint — the
    /// sources cut with … first when the zone is narrow, then the bold part.
    /// </summary>
    private sealed class UrlTitle : Control
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        private Font? _bold;

        public UrlTitle()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            this._bold?.Dispose();
            this._bold = null;
            base.OnFontChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var back = new SolidBrush(this.BackColor))
            {
                g.FillRectangle(back, this.ClientRectangle);
            }

            this._bold ??= new Font(this.Font, FontStyle.Bold);
            string title = Strings.CompUrlTitle;
            int titleWidth = TextRenderer.MeasureText(g, title, this._bold, Size.Empty, TextFormatFlags.NoPadding).Width;
            var titleBox = new Rectangle(0, 0, Math.Min(titleWidth, this.Width), this.Height);
            TextRenderer.DrawText(g, title, this._bold, titleBox, this.ForeColor, Flags);

            int gap = TextRenderer.MeasureText(g, " ", this.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            var sourcesBox = new Rectangle(titleBox.Right + gap, 0, this.Width - titleBox.Right - gap, this.Height);
            if (sourcesBox.Width > 0)
            {
                TextRenderer.DrawText(g, Strings.CompUrlTitleSources, this.Font, sourcesBox, SystemColors.GrayText, Flags);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this._bold?.Dispose();
                this._bold = null;
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// The zone's preview: a dim 🔗 while empty, a loader over the poster while busy, the media's
    /// thumbnail — a ▶ badge on a video — once ready, a dim ⚠ after a failure.
    /// </summary>
    private sealed class UrlPreview : Control
    {
        private const int SpinnerInterval = 50;
        private const int SpinnerStep = 30;

        private readonly System.Windows.Forms.Timer _spinner = new() { Interval = SpinnerInterval };
        private Bitmap? _image;
        private bool _video;
        private int _angle;

        public UrlPreview()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this._spinner.Tick += (_, _) =>
            {
                this._angle = (this._angle + SpinnerStep) % 360;
                this.Invalidate();
            };
        }

        public PreviewState State { get; private set; }

        public void Display(PreviewState state, Bitmap? image, bool video)
        {
            this.State = state;
            this._video = video;
            this.SetImage(image);
            this._spinner.Enabled = state == PreviewState.Busy;
            this.Cursor = state == PreviewState.Ready ? Cursors.SizeAll : Cursors.Default;
        }

        /// <summary>Takes <paramref name="image"/>, disposing the one shown before.</summary>
        public void SetImage(Bitmap? image)
        {
            if (!ReferenceEquals(image, this._image))
            {
                this._image?.Dispose();
                this._image = image;
            }

            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var box = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            Checkerboard.Fill(g, this.ClientRectangle);
            if (this._image is not null)
            {
                var at = new Point((this.Width - this._image.Width) / 2, (this.Height - this._image.Height) / 2);
                g.DrawImage(this._image, new Rectangle(at, this._image.Size));
            }

            switch (this.State)
            {
                case PreviewState.Empty:
                    this.PaintGlyph(g, "🔗");
                    break;
                case PreviewState.Failed:
                    this.PaintGlyph(g, "⚠");
                    break;
                case PreviewState.Busy:
                    this.PaintSpinner(g);
                    break;
                case PreviewState.Ready when this._video:
                    this.PaintPlayBadge(g);
                    break;
            }

            using var border = new Pen(SystemColors.ControlDark);
            g.DrawRectangle(border, box);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this._spinner.Dispose();
                this._image?.Dispose();
                this._image = null;
            }

            base.Dispose(disposing);
        }

        private void PaintGlyph(Graphics g, string glyph)
        {
            using var font = new Font("Segoe UI Symbol", this.Font.SizeInPoints + 6f);
            TextRenderer.DrawText(g, glyph, font, this.ClientRectangle, SystemColors.GrayText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        /// <summary>The loader: the poster faded, an arc turning over it.</summary>
        private void PaintSpinner(Graphics g)
        {
            if (this._image is not null)
            {
                using var veil = new SolidBrush(Color.FromArgb(150, SystemColors.Window));
                g.FillRectangle(veil, this.ClientRectangle);
            }

            int diameter = Math.Min(this.Width, this.Height) / 2;
            var ring = new Rectangle((this.Width - diameter) / 2, (this.Height - diameter) / 2, diameter, diameter);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(SystemColors.Highlight, Math.Max(2, diameter / 8)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, ring, this._angle, 270);
        }

        /// <summary>The ▶ badge in the bottom-left corner: a dark disc, a white triangle.</summary>
        private void PaintPlayBadge(Graphics g)
        {
            int diameter = Math.Max(12, Math.Min(this.Width, this.Height) / 3);
            int inset = Math.Max(2, diameter / 6);
            var disc = new Rectangle(inset, this.Height - inset - diameter, diameter, diameter);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var back = new SolidBrush(Color.FromArgb(180, Color.Black));
            g.FillEllipse(back, disc);
            float r = diameter / 4f;
            float cx = disc.X + diameter / 2f + r / 4f;
            float cy = disc.Y + diameter / 2f;
            using var triangle = new SolidBrush(Color.White);
            g.FillPolygon(triangle, [new PointF(cx - r, cy - r), new PointF(cx - r, cy + r), new PointF(cx + r, cy)]);
        }
    }
}
