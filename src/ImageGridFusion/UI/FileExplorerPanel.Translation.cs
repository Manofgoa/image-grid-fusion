using System.ComponentModel;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The file explorer's French search (workfiles/20261117-french-explorer-search.md): a search under 💡 translated from
/// French into English by the translation engine, off the UI thread, its English words looked for in the captions and
/// the texts read as a second query, the translation shown on the caption line.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    // The queries' translations for the session, the engine released with the text model's timer.
    private readonly QueryTranslator _translator = new(() => new OpusMtTranslator(), TextEncoderIdleMs);
    private bool _frenchSearch;
    private string? _translationPending;

    /// <summary>
    /// Whether a search under 💡 is also translated from French into English — the ⚙ menu's French search, off by
    /// default: on, once the translation engine is there, the files its translation finds join the search's. Setting it
    /// runs the search shown again and raises nothing. See workfiles/20261117-french-explorer-search.md § Query Translation.
    /// </summary>
    [DefaultValue(false)]
    public bool FrenchSearch
    {
        get => this._frenchSearch;
        set
        {
            if (value == this._frenchSearch)
            {
                return;
            }

            this._frenchSearch = value;
            if (!value)
            {
                this._translator.Release(force: true);
            }

            this.RefreshContentResults();
        }
    }

    /// <summary>The query the translation reads: the text typed, lowercased, its accents kept — the model reads them — its blanks collapsed.</summary>
    private string TranslationQuery => string.Join(' ', this._search.Text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The English words of the search's translation, folded — null while the French search is off or cannot run,
    /// for <c>*</c>, while the translation is computed — asked for then — or when it adds nothing
    /// (<see cref="FileSearch.TranslatedWords"/>).
    /// </summary>
    private string[]? TranslatedWords(string[] words)
    {
        if (!this._frenchSearch || words.Length == 0 || FileSearch.IsEverything(this._search.Text) || !TranslationEngineFiles.IsAvailable)
        {
            return null;
        }

        string query = this.TranslationQuery;
        if (this._translator.Cached(query) is not { } translation)
        {
            this.RequestTranslation(query);
            return null;
        }

        return FileSearch.TranslatedWords(translation, words);
    }

    /// <summary>Every form the search's translation is looked for under, for the Details view's highlights; none while it is not known.</summary>
    private IEnumerable<string> TranslatedForms(string[] words) =>
        this.KnownTranslatedWords(words) is { } english ? english.SelectMany(FileSearch.FormsOf) : [];

    /// <summary>The English words of the search's translation when it is known already — never asked for.</summary>
    private string[]? KnownTranslatedWords(string[] words) =>
        this._frenchSearch && words.Length > 0 && this._translator.Cached(this.TranslationQuery) is { } translation
            ? FileSearch.TranslatedWords(translation, words)
            : null;

    /// <summary>Whether a tile's content word comes from the search's translation, not from the words typed: the tags are not read for it.</summary>
    private bool IsTranslatedWord(string word)
    {
        string[] words = FileSearch.Words(this._search.Text);
        return !words.Contains(word) && this.TranslatedForms(words).Contains(word);
    }

    /// <summary>
    /// The caption line's count, the search's translation after it — <c>3 results · vin → wine</c> — while it adds
    /// something, its tooltip saying what was looked for; the count alone otherwise.
    /// </summary>
    private string WithTranslationShown(string count, string[] words)
    {
        if (!this._byContent.Checked || this.KnownTranslatedWords(words) is null || this._translator.Cached(this.TranslationQuery) is not { } translation)
        {
            this._toolTip.SetToolTip(this._caption, null);
            return count;
        }

        this._toolTip.SetToolTip(this._caption, Texts.Format(Strings.ExplorerTranslationTip, translation));
        return Texts.Format(Strings.ExplorerTranslation, count, this._search.Text.Trim(), translation);
    }

    /// <summary>
    /// The query's translation computed off the UI thread once the typing pauses, the search shown run again with it —
    /// unless the query changed meanwhile. A failure is said once.
    /// </summary>
    private async void RequestTranslation(string query)
    {
        if (this._translationPending == query)
        {
            return;
        }

        this._translationPending = query;
        await Task.Delay(QueryDelayMs);
        if (this._translationPending != query || this.IsDisposed)
        {
            return;
        }

        try
        {
            await Task.Run(() => this._translator.Translate(query));
            if (this._translationPending != query || this.IsDisposed)
            {
                return;
            }

            this.RefreshContentResults();
        }
        catch (Exception ex) when (ex is Microsoft.ML.OnnxRuntime.OnnxRuntimeException or OutOfMemoryException or IOException or DllNotFoundException or ArgumentException or System.Text.Json.JsonException)
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerTranslationFailed, ex.Message), error: true);
        }
        finally
        {
            if (this._translationPending == query)
            {
                this._translationPending = null;
            }
        }
    }
}
