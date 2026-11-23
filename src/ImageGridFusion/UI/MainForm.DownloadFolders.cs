using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The ⚙ menu's Online services › Download folders submenu: one entry per kind of downloaded content, its default folder
/// after its name, to choose it again or forget it — the next Save to &lt;folder&gt; of that kind then asking for it.
/// See workfiles/20261121-save-to-default-folder.md § The ⚙ Submenu.
/// </summary>
internal sealed partial class MainForm
{
    private readonly ToolStripMenuItem _downloadFoldersMenu = new(Strings.MainSettingsDownloadFolders) { ToolTipText = Strings.MainSettingsDownloadFoldersTip };

    /// <summary>The submenu's entries, each refreshed as it opens.</summary>
    private void InitDownloadFolderSettings()
    {
        UiIcons.Set(this._downloadFoldersMenu, UiIcons.SaveToDefault);
        foreach (var kind in DownloadKinds.WithFolder)
        {
            var entry = new ToolStripMenuItem { Tag = kind };
            var choose = new ToolStripMenuItem(Strings.MainDownloadFolderChoose);
            var forget = new ToolStripMenuItem(Strings.MainDownloadFolderForget);
            UiIcons.Set(entry, KindIcon(kind));
            UiIcons.Set(choose, UiIcons.ChooseDownloadFolder);
            UiIcons.Set(forget, UiIcons.ForgetDownloadFolder);
            choose.Click += (_, _) => this.ChooseDownloadFolder(kind);
            forget.Click += (_, _) => this.ForgetDownloadFolder(kind);
            entry.DropDownItems.AddRange([choose, forget]);
            entry.DropDownOpening += (_, _) => forget.Enabled = AppSettings.DownloadFolder(kind) is not null;
            this._downloadFoldersMenu.DropDownItems.Add(entry);
        }

        this._downloadFoldersMenu.DropDownOpening += (_, _) => this.SyncDownloadFolderSettings();
        this.SyncDownloadFolderSettings();
    }

    /// <summary>Each entry's label: the kind's name, then its folder, or Not set.</summary>
    private void SyncDownloadFolderSettings()
    {
        foreach (var entry in this._downloadFoldersMenu.DropDownItems.OfType<ToolStripMenuItem>())
        {
            if (entry.Tag is DownloadKind kind)
            {
                entry.Text = Texts.Format(
                    Strings.MainDownloadFolderEntry,
                    FileExplorerPanel.DownloadKindName(kind),
                    AppSettings.DownloadFolder(kind) ?? Strings.MainDownloadFolderNotSet);
            }
        }
    }

    /// <summary>The kind's entry icon: the video's and the GIF's shared with the app, the others their own.</summary>
    private static UiIcon KindIcon(DownloadKind kind) => kind switch
    {
        DownloadKind.Video => UiIcons.Video,
        DownloadKind.GifVideo => UiIcons.KindGifVideo,
        DownloadKind.AnimatedGif => UiIcons.Gif,
        DownloadKind.Image => UiIcons.KindImage,
        _ => UiIcons.KindAudio,
    };

    /// <summary>Choose folder…: the folder picker, the folder chosen kept, the status line saying so.</summary>
    private void ChooseDownloadFolder(DownloadKind kind)
    {
        if (this._explorer.PickDownloadFolder(kind) is { } folder)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusDownloadFolder, FileExplorerPanel.DownloadKindName(kind), folder));
        }
    }

    /// <summary>Forget folder: the kind's folder removed from the settings, the next save of that kind asking again.</summary>
    private void ForgetDownloadFolder(DownloadKind kind)
    {
        try
        {
            AppSettings.SaveDownloadFolder(kind, null);
            this.ShowStatus(Texts.Format(Strings.MainStatusDownloadFolderForgotten, FileExplorerPanel.DownloadKindName(kind)));
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.ExplorerStatusDownloadFolderNotSaved, ex.Message), error: true);
        }
    }
}
