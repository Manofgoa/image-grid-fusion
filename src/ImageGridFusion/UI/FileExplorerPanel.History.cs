using ImageGridFusion.Explorer;

namespace ImageGridFusion.UI;

/// <summary>
/// The file explorer's history of places, walked back and forward like a browser's — the mouse's Back / Forward
/// buttons and Alt+← / Alt+→ anywhere in the window, Backspace on the tiles, the breadcrumb's ← / →. Every list goes
/// through <see cref="ShowLoaded"/>, which records the place it shows: a new route moving the explorer is covered by
/// itself. See workfiles/20261120-explorer-back-navigation.md.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    private readonly ExplorerHistory<ExplorerPlace> _history = new(ExplorerPlace.Same);

    // The place Back or Forward is showing, until its list shows: recorded in place of the history's, its
    // selection and scroll then put back.
    private ExplorerPlace? _restoring;

    // A record of the place shown is posted (several lists in one go make one step), and the place left was given
    // its selection and scroll for this burst already.
    private bool _placePosted;
    private bool _leftPlaceKept;

    /// <summary>Whether Back leads anywhere.</summary>
    public bool CanGoBack => this._history.CanGoBack;

    /// <summary>Whether Forward leads anywhere.</summary>
    public bool CanGoForward => this._history.CanGoForward;

    /// <summary>The place shown before, as it was left; nothing while the explorer is collapsed. True when it moved.</summary>
    public bool GoBack() => this.Walk(back: true);

    /// <summary>The place Back left, as it was; nothing while the explorer is collapsed. True when it moved.</summary>
    public bool GoForward() => this.Walk(back: false);

    private bool Walk(bool back)
    {
        if (!this._open || this.IsDisposed)
        {
            return false;
        }

        // A move whose record is still posted is a step of its own before it is left.
        if (this._placePosted)
        {
            this.RecordPlace();
        }

        if (back ? !this._history.CanGoBack : !this._history.CanGoForward)
        {
            return false;
        }

        if (this._restoring is null)
        {
            this.KeepLeftPlace(force: true);
        }

        var place = back ? this._history.Back()! : this._history.Forward()!;
        this.ShowPlace(place);
        this.ShowHistoryButtons();
        return true;
    }

    /// <summary>
    /// The place a list is about to replace given its selected tile, its tiles loaded and its scroll — once per burst
    /// of lists, never while Back or Forward show another one (the list shown is not the history's current place then).
    /// </summary>
    private void KeepLeftPlace(bool force = false)
    {
        if (this._restoring is not null || (this._leftPlaceKept && !force) || this._history.Current is not { } current)
        {
            return;
        }

        this._leftPlaceKept = true;
        this._history.Replace(current with
        {
            Selected = this._grid.SelectedRow?.Key,
            Loaded = this._loaded,
            Scroll = this._grid.ScrollTop,
        });
    }

    /// <summary>The place shown recorded once the lists of this go are shown — the moves inside one route make one step.</summary>
    private void PostPlace()
    {
        if (this._placePosted || !this.IsHandleCreated || this.IsDisposed)
        {
            return;
        }

        this._placePosted = true;
        this.BeginInvoke(() =>
        {
            if (this._placePosted && !this.IsDisposed)
            {
                this.RecordPlace();
            }
        });
    }

    /// <summary>
    /// The place shown pushed — the current one updated when it is the same — or, after Back or Forward, written in
    /// place of the one they went to, its selection and scroll put back.
    /// </summary>
    private void RecordPlace()
    {
        this._placePosted = false;
        this._leftPlaceKept = false;
        var place = this.CurrentPlace();
        if (this._restoring is { } target)
        {
            this._restoring = null;
            this._history.Replace(place with { Selected = target.Selected, Loaded = target.Loaded, Scroll = target.Scroll });
            this.PutBack(target);
        }
        else
        {
            this._history.Push(place);
        }

        this.ShowHistoryButtons();
    }

    /// <summary>What the explorer shows, as a place — each view's own state only.</summary>
    private ExplorerPlace CurrentPlace()
    {
        var mode = this.Mode;
        bool folders = mode == ExplorerMode.Folders;
        return new ExplorerPlace(
            mode,
            folders ? this._openSource?.Folder : null,
            folders ? this._openFolder : "",
            mode == ExplorerMode.People ? this._openGroup : null,
            this._search.Text,
            mode == ExplorerMode.Favorites ? this._similarTo : null,
            this._giphyView && this._giphyListShown ? new GiphyPlace(this._giphyQuery, this._list, this._giphyHasMore) : null);
    }

    /// <summary>
    /// A place of the history shown again through the routes the user's moves take: its view, its source and folder,
    /// its group, its similar images, its GIPHY list — kept with it, no call —, the text of its search box. A source
    /// removed meanwhile gives the base folder; a folder gone, its nearest parent, as ever.
    /// </summary>
    private void ShowPlace(ExplorerPlace place)
    {
        this._restoring = place;
        this._placePosted = false;
        this._leftPlaceKept = false;
        this.EndViewCycle();
        var mode = this.IsOffered(place.Mode) ? place.Mode : ExplorerMode.Folders;
        if (mode != this.Mode)
        {
            this.SetMode(mode);
        }

        switch (mode)
        {
            case ExplorerMode.Folders:
                var source = place.Source is null ? null
                    : this._sources.FirstOrDefault(root => string.Equals(root.Folder, place.Source, StringComparison.OrdinalIgnoreCase));
                this.SetOpenSource(source);
                this._openFolder = place.Source is not null && source is null ? "" : place.Folder;
                break;
            case ExplorerMode.People:
                if (place.Group != this._openGroup)
                {
                    this.OpenGroup(place.Group);
                }

                break;
            case ExplorerMode.Favorites:
                this._similarTo = place.Similar;
                break;
        }

        this.SetSearchText(place.Search);
        if (this._giphyView && place.Giphy is { Rows.Count: > 0 } list)
        {
            this._giphyKept[this._giphyKind] = (list.Rows, list.HasMore, list.Query);
            this.ShowGiphyRows(list.Rows, list.HasMore, list.Query, keepPlace: false);
        }
        else
        {
            if (this._giphyView)
            {
                // A list left before its answer, or forgotten with a new key or rating: the view's invitation.
                this._giphyListShown = false;
            }

            this.RefreshRows();
        }

        this.FolderViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The search box's text set without the side effects of typing — the similar images kept.</summary>
    private void SetSearchText(string text)
    {
        if (this._search.Text == text)
        {
            return;
        }

        this._clearingSearch = true;
        try
        {
            this._search.Text = text;
            this._search.SelectionStart = text.Length;
        }
        finally
        {
            this._clearingSearch = false;
        }
    }

    /// <summary>A place shown again as it was left: as many tiles loaded, its tile selected, its scroll.</summary>
    private void PutBack(ExplorerPlace place)
    {
        if (place.Loaded > this._loaded && this._list.Count > this._loaded)
        {
            this.ShowLoaded(place.Loaded, keepPlace: true);
        }

        if (place.Selected is { } selected)
        {
            this._grid.SelectKey(selected);
        }

        this._grid.ScrollTop = place.Scroll;
    }

    /// <summary>The breadcrumb's ← / → enabled as the history stands.</summary>
    private void ShowHistoryButtons() => this._breadcrumb.SetHistory(this._history.CanGoBack, this._history.CanGoForward);

    /// <summary>The GIPHY lists kept in the history forgotten — another key, another rating: their places invite to search.</summary>
    private void ForgetGiphyPlaces() =>
        this._history.Map(place => place.Giphy is { } list ? place with { Giphy = list with { Rows = [] } } : place);

    /// <summary>
    /// A place the explorer showed: its view and that view's own state, the search box's text — and, once left, the
    /// tile selected, the tiles loaded and the scroll.
    /// </summary>
    private sealed record ExplorerPlace(
        ExplorerMode Mode,
        string? Source,
        string Folder,
        string? Group,
        string Search,
        SimilarSource? Similar,
        GiphyPlace? Giphy)
    {
        public string? Selected { get; init; }

        public int Loaded { get; init; }

        public int Scroll { get; init; }

        /// <summary>
        /// Whether two places are one: the view and its state — the search box's text aside, a search typed updating
        /// its place (Q&amp;A 5) — a GIPHY list by its query.
        /// </summary>
        public static bool Same(ExplorerPlace a, ExplorerPlace b) =>
            a.Mode == b.Mode
            && string.Equals(a.Source, b.Source, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase)
            && a.Group == b.Group
            && ReferenceEquals(a.Similar, b.Similar)
            && (a.Giphy is null) == (b.Giphy is null)
            && a.Giphy?.Query == b.Giphy?.Query;
    }

    /// <summary>A GIPHY list kept with its place, so Back shows it again calling nothing: its query (null: the trending), its rows.</summary>
    private sealed record GiphyPlace(string? Query, IReadOnlyList<ExplorerRow> Rows, bool HasMore);
}
