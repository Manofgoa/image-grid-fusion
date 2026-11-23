using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// Save… on a downloaded content — the URL zone's media, a GIPHY result, a cell holding one — its file copied where the
/// user chooses, and the folder every save dialog of the app opens on. See workfiles/20261107-save-downloaded-content.md.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    internal static string SaveText => Strings.ExplorerMenuSave;

    // A GIPHY result's menu: Save… alone, greyed until the result is downloaded (§ GIPHY Tiles).
    private readonly ToolStripMenuItem _saveDownloaded = new(SaveText);

    // Beside Save…, wherever it shows: the copy into the kind's default folder (workfiles/20261121-save-to-default-folder.md).
    private readonly ToolStripMenuItem _saveToDefault = new(Strings.ExplorerMenuSaveToDefault);
    private ExplorerRow? _onlineMenuRow;

    /// <summary>
    /// The folder the folder view browses, whatever view is shown: the open folder under the base folder, or under
    /// the secondary source open; null without a base folder.
    /// </summary>
    public string? BrowsedFolder =>
        (this._openSource?.Folder ?? this._baseFolder) is { } root ? Path.Combine(root, this._openFolder) : null;

    /// <summary>Where every save dialog of the app opens: <see cref="BrowsedFolder"/>, or its nearest parent still there.</summary>
    public string SaveFolder => DownloadedContent.InitialFolder(this.BrowsedFolder);

    /// <summary>
    /// The Save As dialog on <see cref="SaveFolder"/>, <paramref name="path"/>'s name proposed, then a plain copy of the file
    /// where the user chose, added to the index when it lands under the base folder or a source; the status line says
    /// where it went. Returns the file written, null when cancelled or failed.
    /// </summary>
    public async Task<string?> SaveDownloadedAsync(string path)
    {
        if (!File.Exists(path))
        {
            this.Report(Texts.Format(Strings.ExplorerStatusSaveFailed, Path.GetFileName(path)), error: true);
            return null;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = DownloadedContent.Filter(path),
            DefaultExt = Path.GetExtension(path),
            FileName = Path.GetFileName(path),
            InitialDirectory = this.SaveFolder,
        };
        if (dialog.ShowDialog(this.FindForm()) != DialogResult.OK)
        {
            return null;
        }

        return await this.CopySavedAsync(path, dialog.FileName);
    }

    /// <summary>
    /// Save to &lt;folder&gt;: <paramref name="path"/> copied into its kind's default folder under its own name — a numbered
    /// one when the name is taken, nothing overwritten —, the folder asked first by a folder picker when none is kept or
    /// the one kept is gone; then everything Save… does afterwards. Returns the file written, null when cancelled, failed,
    /// or of no kind (workfiles/20261121-save-to-default-folder.md).
    /// </summary>
    public async Task<string?> SaveToDefaultFolderAsync(string path)
    {
        if (!File.Exists(path))
        {
            this.Report(Texts.Format(Strings.ExplorerStatusSaveFailed, Path.GetFileName(path)), error: true);
            return null;
        }

        var kind = DownloadKinds.Of(path);
        if (kind == DownloadKind.None)
        {
            return null;
        }

        string? folder = AppSettings.DownloadFolder(kind);
        if (folder is null || !Directory.Exists(folder))
        {
            folder = this.PickDownloadFolder(kind);
            if (folder is null)
            {
                return null;
            }
        }

        return await this.CopySavedAsync(path, DownloadKinds.FreePath(folder, Path.GetFileName(path), File.Exists));
    }

    /// <summary>
    /// The folder picker for <paramref name="kind"/>'s default folder, opened on the one kept — else where every save
    /// dialog opens —; the folder chosen kept in the settings. Null when cancelled.
    /// </summary>
    public string? PickDownloadFolder(DownloadKind kind)
    {
        string? current = AppSettings.DownloadFolder(kind);
        using var dialog = new FolderBrowserDialog
        {
            Description = Texts.Format(Strings.ExplorerPickDownloadFolder, DownloadKindName(kind)),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = current is not null && Directory.Exists(current) ? current : this.SaveFolder,
        };
        if (dialog.ShowDialog(this.FindForm()) != DialogResult.OK || string.IsNullOrEmpty(dialog.SelectedPath))
        {
            return null;
        }

        string folder = dialog.SelectedPath;
        try
        {
            AppSettings.SaveDownloadFolder(kind, folder);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            // The folder still serves this save; it is asked again next time.
            this.Report(Texts.Format(Strings.ExplorerStatusDownloadFolderNotSaved, ex.Message), error: true);
        }

        return folder;
    }

    /// <summary>A kind's name, as the ⚙ submenu and the folder picker show it.</summary>
    public static string DownloadKindName(DownloadKind kind) => kind switch
    {
        DownloadKind.Video => Strings.DownloadKindVideo,
        DownloadKind.GifVideo => Strings.DownloadKindGifVideo,
        DownloadKind.AnimatedGif => Strings.DownloadKindAnimatedGif,
        DownloadKind.Image => Strings.DownloadKindImage,
        DownloadKind.Audio => Strings.DownloadKindAudio,
        _ => string.Empty,
    };

    /// <summary>
    /// A Save to &lt;folder&gt; entry as it shows for <paramref name="path"/> — null while the content is not downloaded:
    /// its label naming the kind's folder once kept, Save to default folder… while a picker would open, greyed with its
    /// reason for a file of no kind. Every place offering the entry shows it through here.
    /// </summary>
    public static void ShowSaveToDefault(ToolStripMenuItem item, string? path)
    {
        var kind = path is null ? DownloadKind.None : DownloadKinds.Of(path);
        string? folder = kind == DownloadKind.None ? null : AppSettings.DownloadFolder(kind);
        if (folder is not null && Directory.Exists(folder))
        {
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            item.Text = Texts.Format(Strings.ExplorerMenuSaveTo, name.Length > 0 ? name : folder);
            item.ToolTipText = Texts.Format(Strings.ExplorerTipSaveTo, folder);
        }
        else
        {
            item.Text = Strings.ExplorerMenuSaveToDefault;
            item.ToolTipText = kind == DownloadKind.None
                ? (path is null ? null : Strings.ExplorerTipSaveToDefaultNoKind)
                : Texts.Format(Strings.ExplorerTipSaveToDefaultPick, DownloadKindName(kind));
        }

        item.Enabled = kind != DownloadKind.None;
    }

    /// <summary>
    /// <paramref name="path"/> copied to <paramref name="target"/>, then added to the index when it lands under the base
    /// folder or a source, the status line saying where it went: what Save… and Save to &lt;folder&gt; share. Returns
    /// the file written, null when the copy failed.
    /// </summary>
    private async Task<string?> CopySavedAsync(string path, string target)
    {
        try
        {
            if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            {
                await Task.Run(() => File.Copy(path, target, overwrite: true));
            }
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            this.Report(Texts.Format(Strings.ExplorerStatusSaveFailed, ex.Message), error: true);
            return null;
        }

        this.AddSavedToIndex(target);
        this.Report(Texts.Format(Strings.ExplorerStatusSaved, Path.GetFileName(target), Path.GetDirectoryName(target)), error: false);
        return target;
    }

    /// <summary>
    /// A file just saved, recorded at once in the index it belongs to — the base folder's or a secondary source's —
    /// with no rescan, the list shown again; its content passes run with the next ones. Nothing outside them all.
    /// </summary>
    private void AddSavedToIndex(string path)
    {
        if (this.Locate(path) is not { } located || this.IndexAt(located.Source) is not { } index || !index.Add(path))
        {
            return;
        }

        if (located.Source is { } source)
        {
            source.SetIndex(index);
        }
        else
        {
            this._tree = null;
            this._entriesByPath = null;
        }

        // A file overwritten has another content: its texts go, read again by the next passes.
        this.ContentsAt(located.Source)?.Remove(located.Relative);
        try
        {
            index.Save((located.Source?.Files ?? IndexFiles.Main).Index);
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            this.Report(Texts.Format(Strings.ExplorerStatusSaveFailed, ex.Message), error: true);
        }

        this.RefreshRows(keepPlace: true);
    }

    /// <summary>A GIPHY result's file once downloaded — or hearted —, still there; null before.</summary>
    private string? GiphyFileOf(ExplorerRow row)
    {
        if (row.Online is not { } item)
        {
            return null;
        }

        if (this._giphyFetched.TryGetValue(row.Key, out string? fetched) && File.Exists(fetched))
        {
            return fetched;
        }

        string favorite = GiphyFiles.FavoritePath(item);
        return File.Exists(favorite) ? favorite : null;
    }

    /// <summary>The tile menu's Save… entry, wired once (§ GIPHY Tiles).</summary>
    private void InitSaveDownloaded()
    {
        this._menu.Items.Add(this._saveDownloaded);
        this._menu.Items.Add(this._saveToDefault);
        UiIcons.Set(this._saveDownloaded, UiIcons.Save);
        UiIcons.Set(this._saveToDefault, UiIcons.SaveToDefault);
        this._saveDownloaded.Click += async (_, _) =>
        {
            if (this._onlineMenuRow is { } row && this.DownloadedFileOf(row) is { } file)
            {
                await this.SaveDownloadedAsync(file);
            }
        };
        this._saveToDefault.Click += async (_, _) =>
        {
            if (this._onlineMenuRow is { } row && this.DownloadedFileOf(row) is { } file)
            {
                await this.SaveToDefaultFolderAsync(file);
            }
        };
    }

    /// <summary>The file of a previous download or a GIPHY result, still there; null before it is downloaded or once gone.</summary>
    private string? DownloadedFileOf(ExplorerRow row) =>
        row.Download is { } entry ? (entry.FileExists ? entry.Path : null) : this.GiphyFileOf(row);

    /// <summary>
    /// The tile menu opening on <paramref name="row"/>: on a GIPHY result, Save… alone — greyed, saying why, until it is
    /// downloaded —, every other entry hidden; on any other tile, Save… hidden. Called last by the menu's Opening.
    /// </summary>
    private void ShowSaveDownloaded(ExplorerRow? row)
    {
        bool online = row?.Online is not null;
        bool download = row?.Download is not null;
        this._onlineMenuRow = online || download ? row : null;
        this._removeDownload.Visible = download;
        if (download)
        {
            // A previous download: Save… and Remove from history; its file's own entries while it is still there.
            bool there = row!.Download!.FileExists;
            if (!there)
            {
                foreach (ToolStripItem item in this._menu.Items)
                {
                    item.Visible = item == this._saveDownloaded || item == this._saveToDefault || item == this._removeDownload;
                }
            }

            this._saveDownloaded.Visible = true;
            this._saveDownloaded.Enabled = there;
            this._saveDownloaded.ToolTipText = there ? null : Strings.ExplorerDownloadGoneTip;
            this.ShowSaveToDefault(row, there ? null : Strings.ExplorerDownloadGoneTip);
            return;
        }

        if (!online)
        {
            this._saveDownloaded.Visible = false;
            this._saveToDefault.Visible = false;
            return;
        }

        foreach (ToolStripItem item in this._menu.Items)
        {
            item.Visible = item == this._saveDownloaded || item == this._saveToDefault;
        }

        bool downloaded = this.GiphyFileOf(row!) is not null;
        this._saveDownloaded.Enabled = downloaded;
        this._saveDownloaded.ToolTipText = downloaded ? null : Strings.ExplorerTipSaveNotDownloaded;
        this.ShowSaveToDefault(row!, downloaded ? null : Strings.ExplorerTipSaveNotDownloaded);
    }

    /// <summary>The tile menu's Save to &lt;folder&gt; beside Save… for <paramref name="row"/>: greyed with <paramref name="missing"/> while it has no file.</summary>
    private void ShowSaveToDefault(ExplorerRow row, string? missing)
    {
        this._saveToDefault.Visible = true;
        ShowSaveToDefault(this._saveToDefault, this.DownloadedFileOf(row));
        if (missing is not null)
        {
            this._saveToDefault.ToolTipText = missing;
        }
    }
}
