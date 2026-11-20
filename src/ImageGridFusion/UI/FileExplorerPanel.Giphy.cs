using System.ComponentModel;
using System.Diagnostics;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The GIPHY views, GIFs and Stickers, the file explorer's first online library: their search — on Enter only, each
/// search one of the key's 100 calls an hour, entering a view calling nothing — their trending for an empty box,
/// their results fetched page by page, their thumbnails playing; a click downloads a result, which can then be
/// dragged, a double-click adds it; its heart keeps its file next to the exe as an ordinary favorite. See
/// workfiles/20261105-online-library-giphy.md, workfiles/20261105-giphy-gif-sticker-views.md.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    // How often the thumbnails in view are drawn again, in ms: their frames last 40 ms and more.
    private const int GiphyFrameInterval = 40;

    // A result's key, never a file: GIPHY's kind and id.
    private const string GiphyKeyPrefix = "giphy:";

    // GIPHY's attribution, required by its terms wherever its content shows: at the right end of the breadcrumb line.
    private readonly Label _giphyAttribution = new() { Text = Strings.GiphyAttribution, Dock = DockStyle.Right, AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Visible = false, Margin = Padding.Empty };
    private readonly LinkLabel _inviteLink = new() { Dock = DockStyle.Top, AutoSize = true, Visible = false, Text = Giphy.DeveloperSite.Host };
    private readonly System.Windows.Forms.Timer _giphyFrames = new() { Interval = GiphyFrameInterval };
    private OnlineThumbnails? _giphyThumbnails;

    private bool _giphyView;

    // Which GIPHY views the views drop-down offers — the ⚙ menu's GIPHY submenu.
    private (bool Gifs, bool Stickers) _giphyViewsShown = (true, true);

    // Whether the list shows a GIPHY list — false when the view opens, the previous view's list still there, and
    // while it invites to search.
    private bool _giphyListShown;
    private string? _giphyKey;
    private string _giphyRating = Giphy.DefaultRating;

    // The kind of the GIPHY view shown, or last shown.
    private GiphyKind _giphyKind = GiphyKind.Gifs;

    // The list shown: what it searched (null: the trending), whether GIPHY holds more after it, the call running —
    // a newer one cancelling it — and its version, so an older answer is dropped.
    private string? _giphyQuery;
    private bool _giphyHasMore;
    private CancellationTokenSource? _giphyCall;
    private int _giphyListVersion;

    // The trending of each kind, kept for the session: the empty box costs one call.
    private readonly Dictionary<GiphyKind, (List<ExplorerRow> Rows, bool HasMore)> _giphyTrending = [];

    // The last list of each view, kept for the session: entering the view shows it again, calling nothing.
    private readonly Dictionary<GiphyKind, (IReadOnlyList<ExplorerRow> Rows, bool HasMore, string? Query)> _giphyKept = [];

    // The results being downloaded, with how far they are, and those whose file is there, with its path.
    private readonly Dictionary<string, double> _giphyProgress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _giphyFetched = new(StringComparer.Ordinal);

    // The key's calls of the last hour, counted by the app, and the count the breadcrumb shows.
    private GiphyQuota _giphyQuota = new([]);
    private int _giphyUsedShown = -1;

    /// <summary>The GIPHY API key was asked for, from the GIPHY view's invitation.</summary>
    public event EventHandler? GiphyKeyRequested;

    /// <summary>A call was sent to GIPHY: <see cref="GiphyCalls"/> to remember.</summary>
    public event EventHandler? GiphyCallsChanged;

    /// <summary>
    /// When the app called GIPHY in the last hour, in Unix seconds — its quota, counted across sessions; set at
    /// start-up from the settings. Setting it raises nothing.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<long> GiphyCalls
    {
        get => this._giphyQuota.Calls;
        set => this._giphyQuota = new GiphyQuota(value);
    }

    /// <summary>
    /// The user's GIPHY API key; null for none — the GIPHY views then invite to set one, and Ctrl+F skips them.
    /// Setting it raises nothing and calls nothing: the lists kept are forgotten, a GIPHY view shown invites to search.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? GiphyApiKey
    {
        get => this._giphyKey;
        set
        {
            if (value == this._giphyKey)
            {
                return;
            }

            this._giphyKey = value;
            this.ForgetGiphyLists();
            if (this._giphyView)
            {
                this.RefreshRows();
            }
        }
    }

    /// <summary>
    /// The content rating every GIPHY request carries. Setting it raises nothing and calls nothing: the lists kept are
    /// forgotten, a GIPHY view shown invites to search.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string GiphyRating
    {
        get => this._giphyRating;
        set
        {
            if (value == this._giphyRating)
            {
                return;
            }

            this._giphyRating = value;
            this.ForgetGiphyLists();
            if (this._giphyView)
            {
                this.RefreshRows();
            }
        }
    }

    /// <summary>
    /// Which GIPHY views the views drop-down offers, and Ctrl+F cycles — the ⚙ menu's GIPHY submenu; the view shown
    /// hidden, the folder view shows, <see cref="FolderViewChanged"/> raised. Setting it raises nothing else.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (bool Gifs, bool Stickers) GiphyViewsShown
    {
        get => this._giphyViewsShown;
        set
        {
            if (value == this._giphyViewsShown)
            {
                return;
            }

            this._giphyViewsShown = value;
            if (!this.IsOffered(this.Mode))
            {
                this.ChangeMode(ExplorerMode.Folders);
            }

            this.FillModes();
        }
    }

    /// <summary>The lists kept for both GIPHY views forgotten — another key, another rating — the call running dropped.</summary>
    private void ForgetGiphyLists()
    {
        this.DropGiphyCall();
        this._giphyTrending.Clear();
        this._giphyKept.Clear();
        this._giphyListShown = false;
        this.ForgetGiphyPlaces();
    }

    /// <summary>The GIPHY call running cancelled, its answer — even one arriving before the cancel lands — dropped.</summary>
    private void DropGiphyCall()
    {
        this._giphyCall?.Cancel();
        this._giphyListVersion++;
    }

    /// <summary>The GIPHY views' controls and their events, from the constructor.</summary>
    private void InitGiphy()
    {
        this._giphyThumbnails = new OnlineThumbnails(this);
        this._giphyThumbnails.Loaded += _ => this._grid.InvalidateOnline();
        this._grid.OnlineFrame = row => row.Online is { } item ? this._giphyThumbnails.Frame(row.Key, item.Preview, item.Still) : null;
        this._grid.Fetched = this.FetchedOf;
        this._grid.RowPressed += (_, row) =>
        {
            if (row.Online is not null)
            {
                _ = this.FetchGiphyAsync(row);
            }
        };
        this._giphyFrames.Tick += (_, _) => this.PlayGiphyFrames();
        this._toolTip.SetToolTip(this._giphyAttribution, Strings.ExplorerTipGiphyAttribution);
        this._giphyAttribution.Font = new Font(this.Font, FontStyle.Bold);
        this._inviteLink.LinkClicked += (_, _) => OpenDeveloperSite();
    }

    /// <summary>Whether a path stands for a GIPHY result rather than a file.</summary>
    private static bool IsGiphyKey(string path) => path.StartsWith(GiphyKeyPrefix, StringComparison.Ordinal);

    /// <summary>
    /// A GIPHY view's list, calling nothing (workfiles/20261105-giphy-gif-sticker-views.md § No Call Without a
    /// Search): the invitation to set a key without one; the view just entered, its last list kept for the session,
    /// else the invitation to search; then the list shown, until Enter or the Trending button asks for another —
    /// emptying the box asks for nothing.
    /// </summary>
    private void RefreshGiphyRows(bool keepPlace)
    {
        this.ShowGroupTitle(null);
        this._similarClear.Visible = false;
        if (this._giphyKey is not null && !this._giphyListShown && this._giphyKept.TryGetValue(this._giphyKind, out var kept))
        {
            this.ShowGiphyRows(kept.Rows, kept.HasMore, kept.Query, keepPlace: false);
            return;
        }

        bool inviting = this._giphyKey is null || !this._giphyListShown;
        this.SetInvite(this._giphyKey is null ? InviteAction.GiphyKey : InviteAction.GiphyTrending);
        if (inviting)
        {
            // The empty list first: showing a list hides the invitation.
            this.ShowGiphyRows([], hasMore: false, query: null, keepPlace);
            this._giphyListShown = false;
            this.ShowGiphyTrail();
        }

        this._invite.Visible = inviting;
        this._grid.Visible = !inviting;
        if (inviting)
        {
            return;
        }

        if (keepPlace)
        {
            this.ShowLoaded(Math.Max(this._loaded, this.FirstLoad()), keepPlace: true);
        }

        this.ShowGiphyTrail();
    }

    /// <summary>
    /// The breadcrumb's GIPHY, ↑ or the invitation's Trending button: the box emptied, the trending shown — a call
    /// unless kept for the session.
    /// </summary>
    private void ShowGiphyTrending()
    {
        if (this._search.TextLength > 0)
        {
            this._search.Text = "";
        }

        if (this._giphyQuery is not null || !this._giphyListShown)
        {
            this.SearchGiphy(null);
        }
    }

    /// <summary>
    /// Enter in the GIPHY view's box: its text searched — the trending for an empty one, kept for the session —
    /// unless that search shows already.
    /// </summary>
    private void SearchGiphy(string? query)
    {
        query = query?.Trim() is { Length: > 0 } text ? text : null;
        if (this._giphyKey is not { } key)
        {
            this.RefreshRows();
            return;
        }

        if (query is null && this._giphyTrending.TryGetValue(this._giphyKind, out var trending))
        {
            this.DropGiphyCall();
            this._giphyKept[this._giphyKind] = (trending.Rows, trending.HasMore, null);
            this.ShowGiphyRows(trending.Rows, trending.HasMore, query: null, keepPlace: false);
            return;
        }

        _ = this.FetchGiphyPageAsync(key, query, append: false);
    }

    /// <summary>
    /// A page of results asked of GIPHY — the first of a new search, or the next of the list shown — its rows shown
    /// once it answers, unless a newer call took its place; a refusal said on the status line.
    /// </summary>
    private async Task FetchGiphyPageAsync(string key, string? query, bool append)
    {
        this._giphyCall?.Cancel();
        var call = new CancellationTokenSource();
        this._giphyCall = call;
        int version = ++this._giphyListVersion;
        var kind = this._giphyKind;
        int offset = append ? this._list.Count : 0;
        if (!append)
        {
            this._giphyQuery = query;
            this.ShowGiphyRows([], hasMore: false, query, keepPlace: false);
        }

        this._breadcrumb.SetPath(this.GiphySegments(query), Strings.ExplorerGiphySearching);
        this._giphyQuota.Add(GiphyQuota.Now);
        this.GiphyCallsChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            var page = await Giphy.FetchAsync(key, kind, query, offset, this._giphyRating, call.Token);
            if (version != this._giphyListVersion || this.IsDisposed || !this._giphyView || kind != this._giphyKind)
            {
                return;
            }

            var rows = append ? new List<ExplorerRow>(this._list) : [];
            var shown = new HashSet<string>(rows.Select(row => row.Key), StringComparer.Ordinal);
            int added = 0;
            foreach (var item in page.Items)
            {
                var row = this.GiphyRow(item);
                if (shown.Add(row.Key))
                {
                    rows.Add(row);
                    added++;
                }
            }

            if (query is null)
            {
                this._giphyTrending[kind] = (rows, page.HasMore);
            }

            this._giphyKept[kind] = (rows, page.HasMore, query);

            this.ShowGiphyRows(rows, page.HasMore, query, keepPlace: append, append ? this._loaded + this.LoadSize() : null);

            // What the call brought, said each time (workfiles/20261105-online-library-giphy.md § Quota).
            this.ShowTransient(Texts.Format(kind == GiphyKind.Stickers ? Strings.ExplorerGiphyLoadedStickers : Strings.ExplorerGiphyLoadedGifs, added, rows.Count));
        }
        catch (Exception ex) when (ex is UrlLoadException or OperationCanceledException)
        {
            if (version != this._giphyListVersion || this.IsDisposed || call.IsCancellationRequested)
            {
                return;
            }

            // A refused next page ends the list as it is: Enter asks again.
            this._giphyHasMore = false;
            this.ShowLoaded(this._loaded, keepPlace: true);
            this.ShowGiphyTrail();
            this.ShowTransient(ex.Message, error: true);
        }
        finally
        {
            if (this._giphyCall == call)
            {
                this._giphyCall = null;
            }

            call.Dispose();
        }
    }

    /// <summary>The rows of a GIPHY list shown, the thumbnails of the previous one forgotten unless it grew.</summary>
    private void ShowGiphyRows(IReadOnlyList<ExplorerRow> rows, bool hasMore, string? query, bool keepPlace, int? count = null)
    {
        if (!keepPlace)
        {
            this._giphyThumbnails?.Clear();
        }

        this._giphyQuery = query;
        this._giphyHasMore = hasMore;
        this._giphyListShown = true;
        if (this._giphyKey is not null)
        {
            this._invite.Visible = false;
            this._grid.Visible = true;
        }

        this._list = rows;
        this.ShowLoaded(count ?? (keepPlace ? Math.Max(this._loaded, this.FirstLoad()) : this.FirstLoad()), keepPlace);
        this.ShowGiphyTrail();
    }

    /// <summary>A GIPHY result as a tile: its key standing for no file, its title its name; already fetched when its file is there.</summary>
    private ExplorerRow GiphyRow(GiphyItem item)
    {
        var row = new ExplorerRow($"{GiphyKeyPrefix}{item.Kind.ToString().ToLowerInvariant()}:{item.Id}", item.Title, Online: item);
        if (!this._giphyFetched.ContainsKey(row.Key) && File.Exists(GiphyFiles.DownloadPath(item)))
        {
            this._giphyFetched[row.Key] = GiphyFiles.DownloadPath(item);
        }

        return row;
    }

    /// <summary>
    /// The breadcrumb of a GIPHY view: the view, the search, what the list holds — or the text typed, waiting for
    /// Enter — then the key's calls of the last hour; while it invites to search, the view and the calls only.
    /// </summary>
    private void ShowGiphyTrail()
    {
        string typed = this._search.Text.Trim();
        this._giphyUsedShown = this._giphyQuota.Used(GiphyQuota.Now);
        if (this._giphyKey is not null && !this._giphyListShown)
        {
            this._breadcrumb.SetPath([ModeText(this.Mode)], (typed.Length > 0 ? Strings.ExplorerGiphyPressEnter : "")
                + Texts.Format(Strings.ExplorerGiphyCalls, this._giphyUsedShown, GiphyQuota.HourlyCalls));
            return;
        }

        string trailing = this._giphyKey is null ? ""
            : (typed.Length > 0 && typed != this._giphyQuery ? Strings.ExplorerGiphyPressEnter
                : Texts.Format(this._giphyKind == GiphyKind.Stickers ? Strings.ExplorerGiphyStickersCount : Strings.ExplorerGiphyGifsCount, this._list.Count)
                    + (this._giphyHasMore ? "+" : ""))
              + Texts.Format(Strings.ExplorerGiphyCalls, this._giphyUsedShown, GiphyQuota.HourlyCalls);
        this._breadcrumb.SetPath(this.GiphySegments(this._giphyQuery), trailing);
    }

    private string[] GiphySegments(string? query) => [ModeText(this.Mode), query ?? Strings.ExplorerGiphyTrending];

    /// <summary>The Loading… slot of the GIPHY view came into view: the tiles fetched shown, else the next page asked for.</summary>
    private void LoadMoreGiphy()
    {
        if (this._loaded < this._list.Count)
        {
            this.ShowLoaded(this._loaded + this.LoadSize(), keepPlace: true);
        }
        else if (this._giphyHasMore && this._giphyCall is null && this._giphyKey is { } key)
        {
            _ = this.FetchGiphyPageAsync(key, this._giphyQuery, append: true);
        }
    }

    /// <summary>A result's state for its tile: downloading, how far; fetched, 1; else nothing.</summary>
    private double? FetchedOf(ExplorerRow row) =>
        this._giphyProgress.TryGetValue(row.Key, out double progress) ? progress
        : this._giphyFetched.TryGetValue(row.Key, out string? path) && File.Exists(path) ? 1
        : null;

    /// <summary>
    /// A result downloaded into the temp folder — once: a click on it, a drag from it or a double-click while it
    /// downloads waits for the same download — its gauge on its tile; returns its file, null when it failed.
    /// </summary>
    private async Task<string?> FetchGiphyAsync(ExplorerRow row)
    {
        if (row.Online is not { } item)
        {
            return null;
        }

        if (this._giphyFetched.TryGetValue(row.Key, out string? done) && File.Exists(done))
        {
            return done;
        }

        if (this._giphyProgress.ContainsKey(row.Key))
        {
            while (this._giphyProgress.ContainsKey(row.Key) && !this.IsDisposed)
            {
                await Task.Delay(100);
            }

            return this._giphyFetched.GetValueOrDefault(row.Key);
        }

        return await this.DownloadGiphyAsync(row, item, GiphyFiles.DownloadPath(item));
    }

    /// <summary>A result's file written at <paramref name="path"/>, its tile's gauge following; null on failure, said on the status line.</summary>
    private async Task<string?> DownloadGiphyAsync(ExplorerRow row, GiphyItem item, string path)
    {
        this._giphyProgress[row.Key] = 0;
        this._grid.InvalidateRow(row);
        var progress = new Progress<UrlLoadStep>(step =>
        {
            if (step is DownloadingStep { Total: > 0 } downloading && this._giphyProgress.ContainsKey(row.Key))
            {
                this._giphyProgress[row.Key] = Math.Min(0.99, (double)downloading.Received / downloading.Total.Value);
                this._grid.InvalidateRow(row);
            }
        });
        try
        {
            string file = await GiphyFiles.FetchAsync(item, path, progress, CancellationToken.None);
            if (path == GiphyFiles.DownloadPath(item))
            {
                this._giphyFetched[row.Key] = file;
            }

            return file;
        }
        catch (Exception ex) when (ex is UrlLoadException or IOException or UnauthorizedAccessException)
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerGiphyDownloadFailed, item.Title, ex.Message), error: true);
            return null;
        }
        finally
        {
            this._giphyProgress.Remove(row.Key);
            this._grid.InvalidateRow(row);
        }
    }

    /// <summary>A result's tile dragged: its file once fetched, as a file tile's; before, the drag only starts the download.</summary>
    private void StartGiphyDrag(ExplorerRow row)
    {
        if (!this._giphyFetched.TryGetValue(row.Key, out string? path) || !File.Exists(path))
        {
            _ = this.FetchGiphyAsync(row);
            return;
        }

        this._draggingOwnTile = true;
        try
        {
            this._grid.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy);
        }
        finally
        {
            this._draggingOwnTile = false;
        }
    }

    /// <summary>A result double-clicked: downloaded if needed, then added as a file tile is.</summary>
    private async Task ActivateGiphyAsync(ExplorerRow row)
    {
        if (await this.FetchGiphyAsync(row) is { } path)
        {
            this.FileActivated?.Invoke(this, path);
        }
    }

    /// <summary>The favorite a result's heart stands for: its file next to the exe.</summary>
    private bool IsFavoritePath(string path) =>
        IsGiphyKey(path)
            ? this._list.FirstOrDefault(row => row.FullPath == path)?.Online is { } item && this._favorites.Contains(GiphyFiles.FavoritePath(item))
            : this._favorites.Contains(path);

    /// <summary>
    /// A result's heart: hearted, its file kept in <see cref="GiphyFiles.FavoritesFolder"/> — downloaded, or copied
    /// from the temp folder — and made an ordinary favorite; un-hearted, the favorite dropped, its file recycled once
    /// nothing holds it, as a pasted favorite's.
    /// </summary>
    private async Task ToggleGiphyFavoriteAsync(ExplorerRow row, GiphyItem item)
    {
        string path = GiphyFiles.FavoritePath(item);
        if (!this._favorites.Contains(path))
        {
            if (this._giphyProgress.ContainsKey(row.Key) || await this.DownloadGiphyAsync(row, item, path) is null)
            {
                return;
            }
        }

        bool added = true;
        try
        {
            added = this._favorites.Toggle(path);
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerFavoritesNotSaved, ex.Message), error: true);
        }

        this.RecycleUnheld(path, added);
        this._grid.InvalidateRow(row);
    }

    /// <summary>A file the app made for a favorite — pasted, or kept from GIPHY — sent to the Recycle Bin once no favorite holds it.</summary>
    private void RecycleUnheld(string path, bool added)
    {
        if (added || (!PastedFavorites.Holds(path) && !GiphyFiles.HoldsFavorite(path)) || this._favorites.Uses(path))
        {
            return;
        }

        try
        {
            PastedFavorites.Recycle(path);
            this.ShowTransient(Texts.Format(Strings.ExplorerRecycled, Path.GetFileName(path)));
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerRecycleFailed, Path.GetFileName(path), ex.Message), error: true);
        }
    }

    /// <summary>The thumbnails in view drawn again while the GIPHY view shows a list and the window can be seen.</summary>
    private void PlayGiphyFrames()
    {
        // A call older than an hour freed: the count shown follows.
        if (this._giphyView && this._giphyKey is not null && this._giphyCall is null && this._giphyUsedShown >= 0
            && this._giphyQuota.Used(GiphyQuota.Now) != this._giphyUsedShown)
        {
            this.ShowGiphyTrail();
        }

        if (this._giphyView && this._open && this._grid.Visible && this._giphyThumbnails?.Any == true && this.FindForm() is { WindowState: not FormWindowState.Minimized, Visible: true })
        {
            this._grid.InvalidateOnline();
        }
    }

    /// <summary>What a GIPHY view changes around the grid: its attribution shown, the search criteria, the sort and the groups buttons hidden.</summary>
    private void ApplyGiphyView()
    {
        bool giphy = this._giphyView;
        this._byName.Visible = !giphy;
        this._byContent.Visible = !giphy;
        this._sort.Visible = !giphy;
        this._folderGroupsButton.Visible = !giphy;
        this._seriesButton.Visible = !giphy;
        this._searchGroupsButton.Visible = !giphy;
        this._giphyAttribution.Visible = giphy;
        this._giphyFrames.Enabled = giphy;
        if (!giphy)
        {
            this._giphyCall?.Cancel();
            this._giphyThumbnails?.Clear();
        }
    }

    /// <summary>GIPHY's developer dashboard, where a key is made, in the default browser.</summary>
    private static void OpenDeveloperSite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Giphy.DeveloperSite.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser: the address shows in the link itself.
        }
    }
}
