namespace ImageGridFusion.Explorer;

/// <summary>
/// The files a pass reads — its queue and its bar's total: the scanned files of its kinds, every one for the
/// Windows pass, the images and PDFs for the others. A cloud placeholder (<see cref="IndexEntry.Cloud"/>) is
/// kept only once the pass has read it — a file freed after its analysis, counted as done —, never read
/// otherwise, so its slots stay not done until it is downloaded. See
/// workfiles/20261105-cloud-placeholders.md § Passes.
/// </summary>
internal static class PassFiles
{
    /// <param name="entries">The index's entries.</param>
    /// <param name="imagesOnly">Whether the pass reads the images and PDFs only.</param>
    /// <param name="done">Whether the pass has read the file at its stamp.</param>
    public static IndexEntry[] Of(IEnumerable<IndexEntry> entries, bool imagesOnly, Func<IndexEntry, bool> done) =>
        entries.Where(e => e.Stamp is not null
            && (!imagesOnly || ContentExtractor.KindOf(e.RelativePath) is ContentKind.Image or ContentKind.Pdf)
            && (!e.Cloud || done(e))).ToArray();

    /// <summary>How many of <paramref name="entries"/> are cloud placeholders, for the summary line.</summary>
    public static int CloudCount(IEnumerable<IndexEntry> entries) => entries.Count(e => e.Cloud);
}
