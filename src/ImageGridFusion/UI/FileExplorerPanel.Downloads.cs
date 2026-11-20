using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The Downloads view: the URL zone's previous loads, kept by <see cref="DownloadHistory"/> between sessions, each tile
/// its stored thumbnail — the file dragged or added while it is still there, its URL put back into the URL zone once it
/// is gone. See workfiles/20261120-download-history.md.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    // Past this many thumbnails decoded, the cache starts over: a long history scrolled through stays light.
    private const int MaxDownloadFrames = 600;

    private readonly Dictionary<string, Image?> _downloadFrames = [];
    private readonly ToolStripMenuItem _removeDownload = new(Strings.ExplorerMenuRemoveDownload);
    private readonly ToolStripMenuItem _removeDownloadConfirm = new(Strings.ExplorerMenuRemoveDownloadConfirm);
    private DownloadHistory _downloads = DownloadHistory.Empty;
    private bool _downloadsView;
    private int _downloadLimit = AppSettings.DownloadHistoryLimit;

    /// <summary>The download history's limit in force, 0 for None — the ⚙ menu's; setting it trims nothing (see <see cref="TrimDownloads"/>).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int DownloadHistoryLimit
    {
        get => this._downloadLimit;
        set
        {
            if (value == this._downloadLimit)
            {
                return;
            }

            this._downloadLimit = value;
            this.FillModes();
            if (this._downloadsView && value <= 0)
            {
                this.Mode = ExplorerMode.Folders;
                this.FolderViewChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>How many entries the history holds.</summary>
    public int DownloadCount => this._downloads.Count;

    /// <summary>How many entries a limit of <paramref name="limit"/> would drop.</summary>
    public int DownloadExcess(int limit) => this._downloads.Excess(limit);

    /// <summary>The entries past <paramref name="limit"/> dropped — every one for 0 —, the view refreshed; throws an <see cref="AppSettings.IsSaveError"/> exception when the list cannot be written.</summary>
    public int TrimDownloads(int limit)
    {
        int dropped = this._downloads.Trim(limit);
        this.ForgetDownloadFrames();
        this.RefreshDownloadsIfShown();
        return dropped;
    }

    /// <summary>The Downloads view's controls and events, from the constructor.</summary>
    private void InitDownloads()
    {
        this._grid.DownloadFrame = this.DownloadFrameOf;
        this._grid.RowPressed += (_, row) =>
        {
            if (row.Download is { FileExists: false } entry)
            {
                this._urlZone.ShowUrl(entry.Url);
            }
        };
        this._urlZone.Loaded += (_, media) => this.RecordDownload(media);
        UiIcons.Set(this._removeDownload, UiIcons.RemoveDownload);
        UiIcons.Set(this._removeDownloadConfirm, UiIcons.RemoveDownload);
        this._removeDownload.DropDownItems.Add(this._removeDownloadConfirm);
        this._removeDownloadConfirm.Click += (_, _) => this.RemoveDownload(this._onlineMenuRow);
        this._menu.Items.Add(this._removeDownload);
    }

    /// <summary>The history read off the UI thread at start-up; an unreadable list set aside as <c>.bak</c>, the status line saying so.</summary>
    private async Task LoadDownloadsAsync()
    {
        string? backup = null;
        DownloadHistory history;
        try
        {
            history = await Task.Run(() => DownloadHistory.Load(DownloadHistory.DefaultFolder, DownloadHistory.InstanceWrites, out backup));
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerDownloadsNotRead, ex.Message), error: true);
            return;
        }

        if (this.IsDisposed)
        {
            return;
        }

        this._downloads = history;
        if (backup is not null)
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerDownloadsReset, backup), error: true);
        }

        this.RefreshDownloadsIfShown();
    }

    /// <summary>A load of the URL zone recorded as the newest entry; the thumbnail disposed once written.</summary>
    private void RecordDownload(UrlZone.LoadedMedia media)
    {
        using var thumbnail = media.Thumbnail;
        string path = media.Result.Path;
        long? size;
        try
        {
            size = new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            size = null;
        }

        var entry = new DownloadEntry(
            media.Url.AbsoluteUri,
            path,
            Path.GetFileNameWithoutExtension(path),
            DateTime.UtcNow,
            size,
            media.Dimensions,
            media.Duration,
            media.Result.Rating,
            media.Result.WithAccount,
            VideoFrames.IsVideoFile(path));
        try
        {
            this._downloads.Record(entry, thumbnail, this._downloadLimit);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerDownloadsNotSaved, ex.Message), error: true);
        }

        this.ForgetDownloadFrame(entry.Url);
        this.RefreshDownloadsIfShown();
    }

    /// <summary>The Downloads view's list: the entries matching the search box's words, the caption counting them.</summary>
    private void RefreshDownloadRows(bool keepPlace, string[] words)
    {
        this.ShowGroupTitle(null);
        this._invite.Visible = false;
        this._grid.Visible = true;
        this._similarClear.Visible = false;
        var entries = DownloadHistory.Filter(this._downloads.Entries, words);
        var rows = entries.Select(entry => new ExplorerRow(entry.Path, entry.Name, Size: entry.Size, Unavailable: !entry.FileExists, Download: entry)).ToList();
        this._caption.Text = words.Length == 0
            ? Texts.Format(Strings.ExplorerDownloadsCount, this._downloads.Count)
            : rows.Count switch
            {
                0 => Strings.ExplorerNoResult,
                1 => Strings.ExplorerResultOne,
                _ => Texts.Format(Strings.ExplorerResults, rows.Count),
            };
        this.ShowRows(rows, keepPlace, null);
    }

    private void RefreshDownloadsIfShown()
    {
        if (this._downloadsView)
        {
            this.RefreshRows(keepPlace: true);
        }
    }

    /// <summary>
    /// A download tile double-clicked or dragged: true when its file is still there, the ordinary routes taking it;
    /// gone, its URL put back into the URL zone and false (§ The Downloads View).
    /// </summary>
    private bool DownloadAvailable(ExplorerRow row)
    {
        if (row.Download is not { } entry || entry.FileExists)
        {
            return true;
        }

        this._urlZone.ShowUrl(entry.Url);
        this._grid.Invalidate();
        return false;
    }

    /// <summary>Remove from history ▸ Remove: the entry dropped, its thumbnail with it, its file left.</summary>
    private void RemoveDownload(ExplorerRow? row)
    {
        if (row?.Download is not { } entry)
        {
            return;
        }

        try
        {
            this._downloads.Remove(entry.Url);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerDownloadsNotSaved, ex.Message), error: true);
        }

        this.ForgetDownloadFrame(entry.Url);
        this.RefreshDownloadsIfShown();
    }

    /// <summary>A download tile's picture: its stored thumbnail, decoded once — without keeping its file open —, null without one.</summary>
    private Image? DownloadFrameOf(ExplorerRow row)
    {
        if (row.Download is not { } entry)
        {
            return null;
        }

        if (this._downloadFrames.TryGetValue(entry.Url, out var frame))
        {
            return frame;
        }

        if (this._downloadFrames.Count >= MaxDownloadFrames)
        {
            this.ForgetDownloadFrames();
        }

        frame = null;
        if (this._downloads.MemoryThumbnail(entry) is { } kept)
        {
            // A --new-instance's load of this session: its thumbnail never written.
            frame = new Bitmap(kept);
        }
        else if (this._downloads.ThumbnailPath(entry) is { } path)
        {
            try
            {
                using var stream = new MemoryStream(File.ReadAllBytes(path));
                using var image = Image.FromStream(stream);
                frame = new Bitmap(image);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
            {
                // A thumbnail missing or broken: the tile stays blank.
            }
        }

        this._downloadFrames[entry.Url] = frame;
        return frame;
    }

    private void ForgetDownloadFrame(string url)
    {
        if (this._downloadFrames.Remove(url, out var frame))
        {
            frame?.Dispose();
        }
    }

    private void ForgetDownloadFrames()
    {
        foreach (var frame in this._downloadFrames.Values)
        {
            frame?.Dispose();
        }

        this._downloadFrames.Clear();
    }
}
