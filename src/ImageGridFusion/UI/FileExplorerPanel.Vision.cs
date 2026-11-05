using System.ComponentModel;
using System.Runtime.CompilerServices;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The file explorer's image content analysis (workfiles/20261027-image-content-analysis.md): the ⚙
/// settings — Visual analysis, Captions — and their engines' downloads, the forgetting, the similarity
/// tier of the searches under 💡, and the similar images search — from a tile, a cell, or an image dropped
/// onto the search box.
/// </summary>
internal sealed partial class FileExplorerPanel
{
    /// <summary>
    /// Whether the images' embeddings and tags are computed — the ⚙ menu's Visual analysis, off by default:
    /// on, the Vision pass runs with the extraction, once its engine is there, and the searches under 💡 add
    /// the images closest to the query; turned off, it stops, what was found kept. Setting it raises nothing.
    /// See workfiles/20261027-image-content-analysis.md § Engine Offer.
    /// </summary>
    [DefaultValue(false)]
    public bool VisualAnalysis
    {
        get => this._visualAnalysis;
        set
        {
            if (value == this._visualAnalysis)
            {
                return;
            }

            this._visualAnalysis = value;
            if (!value)
            {
                this._similarTo = null;
            }

            this.RestartForSettings();
        }
    }

    /// <summary>
    /// Whether a caption is written for every image — the ⚙ menu's Captions, off by default: on, the
    /// Caption pass runs last with the extraction, once its engine is there; turned off, it stops, the
    /// captions written kept. Setting it raises nothing. See workfiles/20261027-image-content-analysis.md § Engine Offer.
    /// </summary>
    [DefaultValue(false)]
    public bool Captions
    {
        get => this._captions;
        set
        {
            if (value == this._captions)
            {
                return;
            }

            this._captions = value;
            this.RestartForSettings();
        }
    }

    /// <summary>Whether a similar images search can run: the visual analysis on, its engine there.</summary>
    public bool CanFindSimilar => this._visualAnalysis && VisionEngineFiles.IsAvailable;

    /// <summary>
    /// Forgets the visual analysis — <c>files.vision</c> and the concepts' cache deleted, the tags and the
    /// captions of the content texts emptied, the words read kept — the extraction going on without the
    /// Vision and Caption passes, which the caller turns off. The status line says what could not be
    /// deleted. See workfiles/20261027-image-content-analysis.md § Engine Offer.
    /// </summary>
    public void ForgetVisualAnalysis()
    {
        this.StopExtraction();
        this._vision?.Clear();
        this._similarTo = null;
        string? error = null;
        try
        {
            VisionIndex.Delete(VisionIndex.DefaultPath);
            VisionTags.DeleteCache();
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            error = ex.Message;
        }

        // The secondary sources' too: their images are among the similar images.
        error ??= this.ForgetSourceVision();

        if (this._contents is { } contents && contents.ForgetSeen())
        {
            TrySave(contents, IndexFiles.Main);
        }

        this.StartExtraction();
        this.RefreshRows(keepPlace: true);
        this.Report(error is null ? Strings.ExplorerVisionForgotten : Texts.Format(Strings.ExplorerVisionForgottenPartly, error), error is not null);
    }

    /// <summary>
    /// Lists the images closest to a file — its embedding the index's when it has one, else computed from
    /// its pixels — in the search view, the file first when indexed, the caption line saying so with a ×
    /// that gives the search back. See workfiles/20261027-image-content-analysis.md § Similar Images.
    /// </summary>
    public async Task FindSimilarAsync(string fullPath)
    {
        if (!this.CanFindSimilar)
        {
            return;
        }

        float[]? embedding = this.AnyEntryOf(fullPath) is { } found ? this.VisionAt(found.Source)?.EmbeddingOf(found.Entry.RelativePath) : null;
        embedding ??= await this.EmbedImageAsync(() =>
        {
            if (ContentExtractor.DecodePixels(fullPath) is not var (pixels, width, height))
            {
                return null;
            }

            return encoder => encoder.Embed(pixels, width, height);
        });
        this.ShowSimilar(embedding, Path.GetFileName(fullPath), fullPath);
    }

    /// <summary>Lists the images closest to a cell's image — its file's embedding when indexed, else its frame's, computed on the spot.</summary>
    public async Task FindSimilarAsync(Image frame, string name, string? fullPath)
    {
        if (!this.CanFindSimilar)
        {
            return;
        }

        float[]? embedding = fullPath is not null && this.AnyEntryOf(fullPath) is { } found ? this.VisionAt(found.Source)?.EmbeddingOf(found.Entry.RelativePath) : null;
        if (embedding is null)
        {
            var copy = new Bitmap(frame);
            embedding = await this.EmbedImageAsync(() => encoder =>
            {
                using (copy)
                {
                    return encoder.Embed(copy);
                }
            });
        }

        this.ShowSimilar(embedding, name, fullPath);
    }

    /// <summary>Whether a screen point is over the search box: a cell released there by its ✥ handle looks for similar images.</summary>
    public bool SearchBoxContainsScreenPoint(Point screenPoint) =>
        this._open && this._search.Visible && this._search.RectangleToScreen(this._search.ClientRectangle).Contains(screenPoint);

    /// <summary>The settings changed: the extraction started again with them, the bars and the search shown following.</summary>
    private void RestartForSettings()
    {
        this.StopExtraction();
        this.StartExtraction();
        this.LayoutBars();
        this.ApplyBarTips();
        this.ApplyMetrics();
        this.RefreshRows(keepPlace: true);
    }

    /// <summary>
    /// An image's embedding computed off the UI thread — the vision model loaded for it, then released —
    /// from what <paramref name="prepare"/> gives, read on that thread: null when the image cannot be read,
    /// which the status line says.
    /// </summary>
    private async Task<float[]?> EmbedImageAsync(Func<Func<VisionEncoder, float[]>?> prepare)
    {
        this.ShowStatus(Strings.ExplorerLookingAtImage);
        try
        {
            var embedding = await Task.Run(() =>
            {
                if (prepare() is not { } embed)
                {
                    return null;
                }

                using var encoder = new VisionEncoder();
                return embed(encoder);
            });
            this.ShowSummary();
            if (embedding is null)
            {
                this.ShowTransient(Strings.ExplorerImageUnreadable, error: true);
            }

            return embedding;
        }
        catch (Exception ex) when (ex is Microsoft.ML.OnnxRuntime.OnnxRuntimeException or OutOfMemoryException or ArgumentException or IOException or System.Runtime.InteropServices.ExternalException or DllNotFoundException)
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerVisionImageFailed, ex.Message), error: true);
            return null;
        }
    }

    /// <summary>The similar images of <paramref name="embedding"/> shown in the search view, the search box emptied.</summary>
    private void ShowSimilar(float[]? embedding, string name, string? fullPath)
    {
        if (embedding is null || this.IsDisposed)
        {
            return;
        }

        this.SetOpen(true);
        this.Mode = ExplorerMode.Favorites;
        this._clearingSearch = true;
        try
        {
            this._search.Text = "";
        }
        finally
        {
            this._clearingSearch = false;
        }

        this._similarTo = new SimilarSource(name, embedding, fullPath);
        this.RefreshRows();
    }

    private void ClearSimilar()
    {
        this._similarTo = null;
        this.RefreshRows();
        this._search.Focus();
    }

    /// <summary>An image dropped onto the search box: its file — from the Explorer, a tile — or the bitmap it carries; nothing else.</summary>
    private void DropOnSearch(IDataObject? data)
    {
        switch (SimilarDropOf(data))
        {
            case string path:
                _ = this.FindSimilarAsync(path);
                break;
            case Image image:
                _ = this.FindSimilarAsync(image, Strings.ExplorerDroppedImage, null);
                break;
        }
    }

    /// <summary>What a drop onto the search box would look for: the first image or PDF dropped, or a bitmap; null for anything else.</summary>
    private static object? SimilarDropOf(IDataObject? data)
    {
        if (data?.GetData(DataFormats.FileDrop) is string[] paths)
        {
            return paths.FirstOrDefault(p => ContentExtractor.KindOf(p) is ContentKind.Image or ContentKind.Pdf);
        }

        return data?.GetDataPresent(DataFormats.Bitmap) == true ? data.GetData(DataFormats.Bitmap) as Image : null;
    }

    /// <summary>
    /// How far an image found by its similarity must stand out of the others — a level of
    /// <see cref="VisionSimilarity.Cutoffs"/>, the ⚙ menu's Similar images: set, the list shown is searched
    /// again. Setting it raises nothing. See workfiles/20261029-similar-images-accuracy.md § Strictness Setting.
    /// </summary>
    [DefaultValue(VisionSimilarity.DefaultLevel)]
    public int SimilarImagesLevel
    {
        get => this._similarImages;
        set
        {
            if (value == this._similarImages)
            {
                return;
            }

            this._similarImages = value;
            this.RefreshRows(keepPlace: true);
        }
    }

    /// <summary>
    /// The rows of a similar images search: the images of the base folder's index and of every secondary source's
    /// analysed — read together, one spread over them all (workfiles/20261105-secondary-file-sources.md § Similar
    /// Images Across the Sources) — standing out of the others by the level's cutoff, the source itself left out,
    /// the farthest first, each with its closeness.
    /// </summary>
    private IEnumerable<ExplorerRow> SimilarRows(SimilarSource source)
    {
        var roots = new List<(FileIndex Index, VisionIndex Vision)>();
        if (this._index is { } index && this._vision is { } vision)
        {
            roots.Add((index, vision));
        }

        roots.AddRange(this._sources.Where(s => s.Index is not null && s.Vision is not null).Select(s => (s.Index!, s.Vision!)));
        if (roots.Count == 0)
        {
            return [];
        }

        var rootOf = new Dictionary<IndexEntry, (FileIndex Index, VisionIndex Vision)>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots)
        {
            foreach (var entry in root.Index.Entries)
            {
                rootOf[entry] = root;
            }
        }

        IndexEntry[] entries = [.. rootOf.Keys];
        var itself = source.FullPath is { } path && this.AnyEntryOf(path) is { } found ? new HashSet<IndexEntry>(ReferenceEqualityComparer.Instance) { found.Entry } : null;
        return FileSearch.SearchSimilar(entries, e => rootOf[e].Vision.EmbeddingOf(e.RelativePath), source.Embedding, SimilarCount, 0, VisionSimilarity.CutoffOf(this._similarImages), itself)
            .Select(match => new ExplorerRow(rootOf[match.Entry].Index.FullPath(match.Entry), match.Entry.Name, Size: match.Entry.Size, Closeness: Closeness(match)));
    }

    /// <summary>The closeness a match is shown with; null for one not found by its similarity.</summary>
    private static float? Closeness(SearchMatch match) => match.Standing is { } standing ? VisionSimilarity.Closeness(standing) : null;

    /// <summary>
    /// The files a search found, followed by the similarity tier: the images standing out for the query — read
    /// against their own spread over the vocabulary's concepts — by the level's cutoff, the farthest first,
    /// those found already left out — once the query's embedding is known, computed meanwhile; none while
    /// the visual analysis is off. The query is the text typed, its accents kept: the model reads them.
    /// </summary>
    private IReadOnlyList<SearchMatch> WithSimilar(IReadOnlyList<SearchMatch> found, IReadOnlyList<IndexEntry> entries, string[] words, VisionIndex? embeddings)
    {
        if (!this.CanFindSimilar || embeddings is not { } vision || vision.Count == 0)
        {
            return found;
        }

        string query = string.Join(' ', this._search.Text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (this._queryEmbedding is not { } known || known.Query != query || this._concepts is not { } concepts)
        {
            this.RequestQueryEmbedding(query);
            return found;
        }

        var excluded = found.Select(match => match.Entry).ToHashSet();
        float cutoff = VisionSimilarity.CutoffOf(this._similarImages);
        return [.. found, .. FileSearch.SearchSimilar(entries, e => vision.EmbeddingOf(e.RelativePath), known.Embedding, SimilarCount, words.Length, cutoff, excluded, (_, embedding) => this.SpreadOf(embedding, concepts))];
    }

    /// <summary>An image's spread over the vocabulary's concepts, kept with its embedding — computed again for a new one.</summary>
    private VisionSimilarity.Spread SpreadOf(float[] embedding, IReadOnlyList<float[]> concepts) =>
        this._spreads.GetValue(embedding, e => new StrongBox<VisionSimilarity.Spread>(VisionSimilarity.SpreadOf(e, concepts))).Value;

    /// <summary>
    /// The vocabulary's concepts embedded — from their cache, else by the text model — and every image's
    /// spread over them, so a search reads them at once. Off the UI thread, once per session; a new
    /// image's spread is computed when a search first meets it.
    /// </summary>
    private void PrepareConcepts()
    {
        if (this._concepts is not { } concepts)
        {
            var tags = VisionTags.Load();
            if (!tags.Embedded)
            {
                tags.Embed(this.EmbedText, CancellationToken.None);
            }

            this._concepts = concepts = tags.ConceptEmbeddings;
        }

        if (this._vision is { } vision)
        {
            foreach (var (_, _, embedding) in vision.WithEmbeddings())
            {
                this.SpreadOf(embedding, concepts);
            }
        }
    }

    /// <summary>
    /// The query's embedding computed off the UI thread once the typing pauses, the search shown run again
    /// with it — unless the query changed meanwhile. A failure is said once.
    /// </summary>
    private async void RequestQueryEmbedding(string query)
    {
        if (this._queryPending == query)
        {
            return;
        }

        this._queryPending = query;
        await Task.Delay(QueryDelayMs);
        if (this._queryPending != query || this.IsDisposed)
        {
            return;
        }

        try
        {
            var embedding = await Task.Run(() =>
            {
                var embedded = this.EmbedText(query);
                this.PrepareConcepts();
                return embedded;
            });
            if (this._queryPending != query || this.IsDisposed)
            {
                return;
            }

            this._queryEmbedding = (query, embedding);
            this.RefreshContentResults();
        }
        catch (Exception ex) when (ex is Microsoft.ML.OnnxRuntime.OnnxRuntimeException or OutOfMemoryException or IOException or DllNotFoundException or ArgumentException)
        {
            this.ShowTransient(Texts.Format(Strings.ExplorerVisionSearchFailed, ex.Message), error: true);
        }
        finally
        {
            if (this._queryPending == query)
            {
                this._queryPending = null;
            }
        }
    }

    /// <summary>
    /// What the index holds of a file, for its tile's tooltip: its caption, its tags, the beginning of the
    /// text read in it — Windows OCR's, else RapidOCR's — and the people its faces belong to; null for a
    /// file outside the base folder. See workfiles/20261027-image-content-analysis.md § Tile Tooltip.
    /// </summary>
    private TileIndex? IndexedContentOf(ExplorerRow row)
    {
        // The base folder's file, or a secondary source's (workfiles/20261105-secondary-file-sources.md).
        if (this.Locate(row.FullPath) is not { } at)
        {
            return null;
        }

        string relative = at.Relative;
        var contents = this.ContentsAt(at.Source);
        string? text = contents?.TextOf(relative, ContentSlot.Windows) ?? contents?.TextOf(relative, ContentSlot.Rapid);

        // A cloud placeholder as it stands now — one read of its attributes, never of its content — its analysis
        // waiting until the Windows pass has read it (workfiles/20261105-cloud-placeholders.md § Tiles and Tooltip).
        string? cloud = null;
        if (CloudFiles.IsPlaceholder(row.FullPath))
        {
            bool read = this.AnyEntryOf(row.FullPath) is { } found && contents is not null && contents.IsCurrent(found.Entry, ContentPass.Windows);
            cloud = read ? Strings.ExplorerTipCloud : Strings.ExplorerTipCloudWaiting;
        }

        return new TileIndex(
            contents?.TextOf(relative, ContentSlot.Caption),
            contents?.TextOf(relative, ContentSlot.Tags),
            text is null ? null : $"« {Cut(text, TipTextLength)} »",
            this.PeopleOf(row.FullPath, relative, this.FacesAt(at.Source)),
            cloud);

        static string Cut(string text, int length)
        {
            if (text.Length <= length)
            {
                return text;
            }

            int space = text.LastIndexOf(' ', length);
            return text[..(space > length / 2 ? space : length)] + "…";
        }
    }

    /// <summary>
    /// The people a file's faces belong to: the named ones A→Z — a face of an unnamed group merged into a
    /// named person by that person's name — then the faces of no named person counted; the hidden people
    /// left out; null for a file without a face.
    /// </summary>
    private string? PeopleOf(string fullPath, string relative, FaceIndex? store)
    {
        if (store is not { } faces)
        {
            return null;
        }

        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        int unnamed = 0;
        foreach (var face in faces.FacesOf(relative))
        {
            if (this._snapshot.OwnerOf.TryGetValue(FaceKeys.Of(fullPath, face.Bounds), out var group))
            {
                var top = group.Parent ?? group;
                if (group.Hidden || top.Hidden)
                {
                    continue;
                }

                string name = group.Name.Length > 0 ? group.Name : top.Name;
                if (name.Length > 0)
                {
                    names.Add(name);
                    continue;
                }
            }

            unnamed++;
        }

        string named = string.Join(", ", names);
        return (names.Count, unnamed) switch
        {
            (0, 0) => null,
            (0, 1) => Strings.ExplorerUnnamedFaceOne,
            (0, _) => Texts.Format(Strings.ExplorerUnnamedFaces, unnamed),
            (_, 0) => named,
            _ => Texts.Format(Strings.ExplorerNamedAndUnnamed, named, unnamed),
        };
    }

    /// <summary>A text's embedding by the text model — loaded when first needed, one call at a time. From any thread.</summary>
    private float[] EmbedText(string text)
    {
        lock (this._textEncoderLock)
        {
            this._textEncoder ??= new TextEncoder();
            Interlocked.Exchange(ref this._textEncoderUsedAt, Environment.TickCount64);
            return this._textEncoder.Embed(text);
        }
    }

    /// <summary>The text model released once unused for a while — or at once, <paramref name="force"/>: about 300 MB given back.</summary>
    private void ReleaseTextEncoder(bool force = false)
    {
        lock (this._textEncoderLock)
        {
            if (this._textEncoder is { } encoder && (force || Environment.TickCount64 - Interlocked.Read(ref this._textEncoderUsedAt) >= TextEncoderIdleMs))
            {
                encoder.Dispose();
                this._textEncoder = null;
            }
        }
    }
}

/// <summary>What a similar images search started from: its name for the caption line, its embedding, its file when it has one.</summary>
internal sealed record SimilarSource(string Name, float[] Embedding, string? FullPath);

/// <summary>Which passes the extraction runs: the OCR ones, the faces, the Vision pass, the captions — each its ⚙ setting.</summary>
internal readonly record struct ExtractionSettings(bool Ocr, bool Faces, bool Vision, bool Captions);
