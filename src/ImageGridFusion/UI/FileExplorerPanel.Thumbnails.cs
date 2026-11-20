using System.ComponentModel;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The file explorer's disk thumbnail cache (workfiles/20261120-explorer-faster-thumbnails.md): the ⚙ setting of the
/// Thumbnails pass filling it, and its forgetting.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    /// <summary>
    /// Whether the Thumbnails pass fills the disk thumbnail cache — the ⚙ menu's Thumbnails pass, on by default: on, it
    /// runs first with the extraction; turned off, it stops, the thumbnails made kept and the tiles still filling the
    /// cache as they show. Setting it raises nothing.
    /// </summary>
    [DefaultValue(true)]
    public bool ThumbnailsPass
    {
        get => this._thumbnailsPass;
        set
        {
            if (value == this._thumbnailsPass)
            {
                return;
            }

            this._thumbnailsPass = value;
            this.RestartForSettings();
        }
    }

    /// <summary>What the disk thumbnail caches take on the disk: the base folder's and every secondary source's.</summary>
    public long ThumbnailCacheBytes => this.ThumbnailIndexFolders().Sum(ThumbnailStore.BytesIn);

    /// <summary>
    /// Forgets the disk thumbnail caches — every index's <c>thumbnail-cache</c> folder deleted — the extraction stopped
    /// meanwhile, then started again so the Thumbnails pass makes them again; the tiles' pictures shown kept. The status
    /// line says what was freed, or what could not be deleted.
    /// </summary>
    public void ForgetThumbnails()
    {
        this.StopExtraction();
        var (freed, error) = ThumbnailStores.Forget(this.ThumbnailIndexFolders());
        this.StartExtraction();
        this.Report(error is null ? Texts.Format(Strings.ExplorerThumbnailsForgotten, FileSizes.Text(freed)) : Texts.Format(Strings.ExplorerThumbnailsForgottenPartly, error), error is not null);
    }

    private IEnumerable<string> ThumbnailIndexFolders() =>
        new[] { IndexFiles.Main.Folder }.Concat(this._sources.Select(source => source.Files.Folder));
}
