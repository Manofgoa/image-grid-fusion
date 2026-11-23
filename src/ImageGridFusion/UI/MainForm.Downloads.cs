using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The ⚙ menu's Download history submenu: how many of the URL zone's previous loads are kept — None, 100, 500, 1000 by
/// default, 10000 —, a lowered limit dropping the entries past it at once after a confirmation, and Clear history….
/// See workfiles/20261120-download-history.md § The Limit.
/// </summary>
internal sealed partial class MainForm
{
    private readonly ToolStripMenuItem _downloadHistoryMenu = new(Strings.MainSettingsDownloadHistory) { ToolTipText = Strings.MainSettingsDownloadHistoryTip };
    private readonly ToolStripMenuItem _clearDownloadsItem = new(Strings.MainSettingsClearDownloads);

    /// <summary>The submenu's entries, and the explorer given the limit saved.</summary>
    private void InitDownloadHistorySettings()
    {
        UiIcons.Set(this._downloadHistoryMenu, UiIcons.DownloadHistory);
        UiIcons.Set(this._clearDownloadsItem, UiIcons.ClearDownloads);
        foreach (int limit in DownloadHistory.Limits)
        {
            int choice = limit;
            var item = new ToolStripMenuItem(LimitText(choice)) { Tag = choice };
            item.Click += (_, _) => this.SetDownloadHistoryLimit(choice);
            this._downloadHistoryMenu.DropDownItems.Add(item);
        }

        this._clearDownloadsItem.Click += (_, _) => this.ClearDownloadHistory();
        this._downloadHistoryMenu.DropDownItems.AddRange([new ToolStripSeparator(), this._clearDownloadsItem]);
        this._explorer.DownloadHistoryLimit = AppSettings.DownloadHistoryLimit;
    }

    /// <summary>The submenu's limit ticked, Clear history… enabled while the history holds entries.</summary>
    private void SyncDownloadHistorySettings()
    {
        foreach (var item in this._downloadHistoryMenu.DropDownItems.OfType<ToolStripMenuItem>())
        {
            if (item.Tag is int limit)
            {
                item.Checked = limit == this._explorer.DownloadHistoryLimit;
            }
        }

        this._clearDownloadsItem.Enabled = this._explorer.DownloadCount > 0;
    }

    /// <summary>A limit as the submenu names it: None, or the count.</summary>
    private static string LimitText(int limit) => limit == 0 ? Strings.MainDownloadHistoryNone : Texts.Number(limit, "N0");

    /// <summary>
    /// A limit picked: the entries past it — every one for None — dropped at once after a confirmation saying how many,
    /// then the limit saved. Cancelled, nothing changes.
    /// </summary>
    private void SetDownloadHistoryLimit(int limit)
    {
        int excess = this._explorer.DownloadExcess(limit);
        if (excess > 0 && !this.ConfirmDropDownloads(excess))
        {
            return;
        }

        try
        {
            if (excess > 0)
            {
                this._explorer.TrimDownloads(limit);
            }

            this._explorer.DownloadHistoryLimit = limit;
            AppSettings.SaveDownloadHistoryLimit(limit);
            this.ShowStatus(Texts.Format(Strings.MainStatusDownloadHistory, LimitText(limit)));
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedDownloadHistory, ex.Message), error: true);
        }
    }

    /// <summary>Clear history…: every entry dropped after a confirmation, the limit kept.</summary>
    private void ClearDownloadHistory()
    {
        int count = this._explorer.DownloadCount;
        if (count == 0 || !this.ConfirmDropDownloads(count))
        {
            return;
        }

        try
        {
            this._explorer.TrimDownloads(0);
            this.ShowStatus(Strings.MainStatusDownloadsCleared);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedDownloadHistory, ex.Message), error: true);
        }
    }

    private bool ConfirmDropDownloads(int count) =>
        MessageBox.Show(
            this,
            Texts.Format(Strings.MainDownloadsDropAsk, count),
            Strings.MainSettingsDownloadHistory,
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.OK;
}
