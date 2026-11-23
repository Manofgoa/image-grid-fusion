using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.Web;

/// <summary>
/// The kind of media a downloaded content is, each with a default folder of its own kept in the settings
/// (workfiles/20261121-save-to-default-folder.md § The Kinds).
/// </summary>
internal enum DownloadKind
{
    /// <summary>A file of no kind below: no default folder, the item greyed.</summary>
    None,

    /// <summary>A video file.</summary>
    Video,

    /// <summary>A GIF delivered as a video: a video file directly in a GIPHY folder — a GIPHY GIF's MP4.</summary>
    GifVideo,

    /// <summary>A <c>.gif</c> file — a GIPHY sticker among them.</summary>
    AnimatedGif,

    /// <summary>A still image.</summary>
    Image,

    /// <summary>An audio file.</summary>
    Audio,
}

/// <summary>The kinds of the downloaded contents, and where a copy lands without overwriting anything.</summary>
internal static class DownloadKinds
{
    /// <summary>The kinds having a default folder, in the ⚙ submenu's order.</summary>
    public static readonly DownloadKind[] WithFolder =
        [DownloadKind.Video, DownloadKind.GifVideo, DownloadKind.AnimatedGif, DownloadKind.Image, DownloadKind.Audio];

    // SoundtrackFile's audio extensions, plus the Ogg and Opus files yt-dlp gives for an audio-only source.
    private static readonly string[] AudioExtensions = [.. SoundtrackFile.AudioExtensions, "ogg", "opus"];

    /// <summary>The kind of <paramref name="path"/>, the GIPHY folders telling a GIF video apart.</summary>
    public static DownloadKind Of(string path) =>
        Of(path, [GiphyFiles.Folder, GiphyFiles.FavoritesFolder]);

    /// <summary>
    /// The kind of <paramref name="path"/>: a video directly in one of <paramref name="gifVideoFolders"/> is a GIF video,
    /// tested first; then its extension, case-insensitive.
    /// </summary>
    public static DownloadKind Of(string path, IEnumerable<string> gifVideoFolders)
    {
        string extension = Path.GetExtension(path);
        if (VideoFrames.IsVideoFile(path))
        {
            return DownloadedContent.Holds(path, gifVideoFolders) ? DownloadKind.GifVideo : DownloadKind.Video;
        }

        if (extension.Equals(".gif", StringComparison.OrdinalIgnoreCase))
        {
            return DownloadKind.AnimatedGif;
        }

        if (ContentExtractor.KindOf(path) == ContentKind.Image)
        {
            return DownloadKind.Image;
        }

        return extension.Length > 1 && AudioExtensions.Contains(extension[1..], StringComparer.OrdinalIgnoreCase)
            ? DownloadKind.Audio
            : DownloadKind.None;
    }

    /// <summary>
    /// Where a copy of <paramref name="fileName"/> lands in <paramref name="folder"/> without overwriting anything: its
    /// own name while free, else <c>name (2).ext</c>, <c>name (3).ext</c>… — the first <paramref name="exists"/> refuses.
    /// </summary>
    public static string FreePath(string folder, string fileName, Func<string, bool> exists)
    {
        string path = Path.Combine(folder, fileName);
        string stem = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        for (int n = 2; exists(path); n++)
        {
            path = Path.Combine(folder, $"{stem} ({n}){extension}");
        }

        return path;
    }
}
