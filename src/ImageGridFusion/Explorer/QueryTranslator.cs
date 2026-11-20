using System.Text;

namespace ImageGridFusion.Explorer;

/// <summary>A model turning a French text into English: Opus-MT (<see cref="OpusMtTranslator"/>), or a fake in the tests.</summary>
internal interface ITranslationEngine : IDisposable
{
    /// <summary>The English of <paramref name="text"/>.</summary>
    string Translate(string text);
}

/// <summary>
/// The search queries' French → English translation for the session (workfiles/20261117-french-explorer-search.md
/// § Query Translation): a query translated once — kept by its text, so retyping or paging calls the model once —
/// the engine loaded when first needed, one call at a time, and released once unused for a while. Thread-safe.
/// </summary>
internal sealed class QueryTranslator : IDisposable
{
    private readonly Func<ITranslationEngine> _create;
    private readonly long _idleMs;
    private readonly object _lock = new();
    private readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
    private ITranslationEngine? _engine;
    private long _usedAt;

    /// <param name="create">Loads the engine; throws when it cannot.</param>
    /// <param name="idleMs">How long the engine stays loaded unused.</param>
    public QueryTranslator(Func<ITranslationEngine> create, long idleMs)
    {
        this._create = create;
        this._idleMs = idleMs;
    }

    /// <summary>Whether the engine is loaded.</summary>
    public bool IsLoaded
    {
        get
        {
            lock (this._lock)
            {
                return this._engine is not null;
            }
        }
    }

    /// <summary>The translation of <paramref name="query"/> when it is known already; null otherwise.</summary>
    public string? Cached(string query)
    {
        lock (this._lock)
        {
            return this._cache.TryGetValue(query, out string? translation) ? translation : null;
        }
    }

    /// <summary>The translation of <paramref name="query"/> — the one kept, else the engine's, loaded for it. Off the UI thread; throws as the engine does.</summary>
    public string Translate(string query)
    {
        lock (this._lock)
        {
            if (this._cache.TryGetValue(query, out string? known))
            {
                return known;
            }

            this._engine ??= this._create();
            this._usedAt = Environment.TickCount64;
            string translation = this._engine.Translate(query);
            this._cache[query] = translation;
            return translation;
        }
    }

    /// <summary>The engine released once unused for a while — or at once, <paramref name="force"/>; the translations kept.</summary>
    public void Release(bool force = false)
    {
        lock (this._lock)
        {
            if (this._engine is { } engine && (force || Environment.TickCount64 - this._usedAt >= this._idleMs))
            {
                engine.Dispose();
                this._engine = null;
            }
        }
    }

    public void Dispose() => this.Release(force: true);
}

/// <summary>
/// The greedy decoding of a translation: from <c>start</c>, the most likely next token at each step — <c>banned</c>
/// never — until <c>eos</c> or <c>maxTokens</c> tokens; the tokens generated returned without the start and the EOS.
/// The way <see cref="Captioner"/> decodes Florence-2. See workfiles/20261117-french-explorer-search.md § Translation Engine.
/// </summary>
internal static class GreedyDecoder
{
    /// <param name="nextLogits">The logits of the token after the tokens given, one per token of the vocabulary.</param>
    public static long[] Decode(Func<long[], float[]> nextLogits, long start, long eos, long banned, int maxTokens)
    {
        var generated = new List<long> { start };
        for (int step = 0; step < maxTokens; step++)
        {
            float[] logits = nextLogits([.. generated]);
            long best = eos;
            float score = float.NegativeInfinity;
            for (int id = 0; id < logits.Length; id++)
            {
                if (id != banned && logits[id] > score)
                {
                    score = logits[id];
                    best = id;
                }
            }

            if (best == eos)
            {
                break;
            }

            generated.Add(best);
        }

        return [.. generated.Skip(1)];
    }
}

/// <summary>
/// Opus-MT's vocabulary (<c>vocab.json</c>), shared by its source and its target: a SentencePiece piece's id — the
/// unknown token's for a piece it lacks — and the text of generated ids, the special tokens left out and the pieces'
/// <c>▁</c> made spaces again, as MarianTokenizer decodes them.
/// </summary>
internal sealed class MarianVocabulary
{
    public const string Unknown = "<unk>";

    private readonly Dictionary<string, long> _ids;
    private readonly string?[] _pieces;
    private readonly long _unknown;

    public MarianVocabulary(IReadOnlyDictionary<string, int> vocabulary)
    {
        this._ids = vocabulary.ToDictionary(pair => pair.Key, pair => (long)pair.Value, StringComparer.Ordinal);
        this._pieces = new string?[vocabulary.Values.DefaultIfEmpty(0).Max() + 1];
        foreach (var (piece, id) in vocabulary)
        {
            this._pieces[id] = piece;
        }

        this._unknown = this._ids.TryGetValue(Unknown, out long unknown) ? unknown : 0;
    }

    /// <summary>The id of a piece; the unknown token's when the vocabulary lacks it.</summary>
    public long IdOf(string piece) => this._ids.TryGetValue(piece, out long id) ? id : this._unknown;

    /// <summary>The text of <paramref name="ids"/>: their pieces joined, special tokens — <c>&lt;…&gt;</c> — and ids out of the vocabulary left out.</summary>
    public string Text(IEnumerable<long> ids)
    {
        var text = new StringBuilder();
        foreach (long id in ids)
        {
            if (id >= 0 && id < this._pieces.Length && this._pieces[id] is { } piece && !(piece.StartsWith('<') && piece.EndsWith('>')))
            {
                text.Append(piece);
            }
        }

        return text.Replace('▁', ' ').ToString().Trim();
    }
}
