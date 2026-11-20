namespace ImageGridFusion.Explorer;

/// <summary>
/// The places the file explorer showed, walked back and forward like a browser's: a list and a cursor on the place
/// shown. A move pushes the new place and drops what Forward could reach; Back and Forward move the cursor. The
/// current place is updated in place while it shows (a search typed, the tile selected when it is left). At most
/// <see cref="Capacity"/> places, the oldest dropped first; never persisted. See
/// workfiles/20261120-explorer-back-navigation.md § History.
/// </summary>
/// <typeparam name="T">A place: an immutable value.</typeparam>
/// <param name="samePlace">Whether two places are one — a push of the current one adds no step, it updates it.</param>
internal sealed class ExplorerHistory<T>(Func<T, T, bool> samePlace, int capacity = ExplorerHistory.DefaultCapacity)
    where T : class
{
    private readonly List<T> _places = [];
    private int _cursor = -1;

    /// <summary>The most places kept.</summary>
    public int Capacity { get; } = capacity;

    /// <summary>The places kept.</summary>
    public int Count => this._places.Count;

    /// <summary>The place shown; null before the first push.</summary>
    public T? Current => this._cursor >= 0 ? this._places[this._cursor] : null;

    /// <summary>Whether Back leads anywhere.</summary>
    public bool CanGoBack => this._cursor > 0;

    /// <summary>Whether Forward leads anywhere.</summary>
    public bool CanGoForward => this._cursor >= 0 && this._cursor < this._places.Count - 1;

    /// <summary>
    /// A move to <paramref name="place"/>: the current place updated when it is the same one, else the place added
    /// after it, the places Forward could reach dropped, the oldest one dropped past the capacity.
    /// </summary>
    public void Push(T place)
    {
        if (this.Current is { } current && samePlace(current, place))
        {
            this._places[this._cursor] = place;
            return;
        }

        this._places.RemoveRange(this._cursor + 1, this._places.Count - this._cursor - 1);
        this._places.Add(place);
        this._cursor = this._places.Count - 1;
        if (this._places.Count > this.Capacity)
        {
            this._places.RemoveAt(0);
            this._cursor--;
        }
    }

    /// <summary>The current place replaced by <paramref name="place"/>, adding no step; nothing before the first push.</summary>
    public void Replace(T place)
    {
        if (this._cursor >= 0)
        {
            this._places[this._cursor] = place;
        }
    }

    /// <summary>Every place kept mapped through <paramref name="map"/> — what they hold forgotten, say.</summary>
    public void Map(Func<T, T> map)
    {
        for (int i = 0; i < this._places.Count; i++)
        {
            this._places[i] = map(this._places[i]);
        }
    }

    /// <summary>The place before the current one, now current; null when there is none.</summary>
    public T? Back()
    {
        if (!this.CanGoBack)
        {
            return null;
        }

        this._cursor--;
        return this._places[this._cursor];
    }

    /// <summary>The place after the current one, now current; null when there is none.</summary>
    public T? Forward()
    {
        if (!this.CanGoForward)
        {
            return null;
        }

        this._cursor++;
        return this._places[this._cursor];
    }
}

/// <summary>What every <see cref="ExplorerHistory{T}"/> shares.</summary>
internal static class ExplorerHistory
{
    /// <summary>The places kept by default (workfiles/20261120-explorer-back-navigation.md, Q&amp;A 12).</summary>
    public const int DefaultCapacity = 50;
}
