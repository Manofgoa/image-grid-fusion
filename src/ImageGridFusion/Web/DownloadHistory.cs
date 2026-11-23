using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ImageGridFusion.Explorer;
using ImageGridFusion.Resources;
using ImageGridFusion.UI;

namespace ImageGridFusion.Web;

/// <summary>
/// One media the URL zone loaded: its URL, the file it was downloaded to — gone once the temp folder is emptied —, what
/// the zone's caption and origin line said of it, and the name of its thumbnail's file in the history's folder. See
/// workfiles/20261120-download-history.md § An Entry.
/// </summary>
internal sealed record DownloadEntry(
    string Url,
    string Path,
    string Name,
    DateTime Date,
    long? Size = null,
    Size? Dimensions = null,
    TimeSpan? Duration = null,
    ContentRating? Rating = null,
    bool WithAccount = false,
    bool Video = false,
    string? Thumbnail = null)
{
    /// <summary>Whether its downloaded file is still on the disk.</summary>
    public bool FileExists => File.Exists(this.Path);

    /// <summary>The tile's tooltip: the URL, the caption's details, the origin line's, the date — each when known.</summary>
    public string Tip
    {
        get
        {
            var lines = new List<string> { this.Url, this.Size is { } bytes ? $"{this.Name}{UrlCaption.Separator}{UrlCaption.Details(bytes, this.Dimensions, this.Duration)}" : this.Name };
            if (UrlCaption.Origin(this.Rating, this.WithAccount) is { Count: > 0 } origin)
            {
                lines.Add(string.Join(UrlCaption.Separator, origin.Select(part => part.Tip)));
            }

            lines.Add(Texts.Format(Strings.ExplorerDownloadDate, this.Date.ToLocalTime()));
            if (!this.FileExists)
            {
                lines.Add(Strings.ExplorerDownloadGoneTip);
            }

            return string.Join('\n', lines);
        }
    }
}

/// <summary>
/// The URL zone's previous loads, the newest first, one entry per URL, kept between sessions in the <c>index\</c> folder
/// next to the exe — the list in <see cref="FileName"/>, each thumbnail in <see cref="FolderName"/> — whatever becomes of
/// the downloaded files. At most <see cref="AppSettings.DownloadHistoryLimit"/> entries. A history that does not
/// <see cref="Writes"/> — a <c>--new-instance</c>'s — records nothing and writes nothing to the disk. Used on the UI
/// thread once loaded. See workfiles/20261120-download-history.md.
/// </summary>
internal sealed class DownloadHistory
{
    public const string FileName = "download-history.json";
    public const string FolderName = "download-history";

    /// <summary>The thumbnail's longer side, in pixels.</summary>
    public const int ThumbnailSide = 256;

    /// <summary>The limits the ⚙ menu offers; 0 is None.</summary>
    public static readonly int[] Limits = [0, 100, 500, 1000, 10000];

    public const int DefaultLimit = 1000;

    /// <summary>A saved limit read: one of <see cref="Limits"/>, else <see cref="DefaultLimit"/>.</summary>
    public static int LimitOf(int? saved) => saved is int value && Limits.Contains(value) ? value : DefaultLimit;

    private const int Version = 1;
    private const int JpegQuality = 85;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly List<DownloadEntry> _entries;

    // A --new-instance's loads of its session: their thumbnails, never written (Record).
    private readonly Dictionary<string, Bitmap> _memoryThumbnails = [];

    private DownloadHistory(string folder, bool writes, List<DownloadEntry> entries)
    {
        this.Folder = folder;
        this.Writes = writes;
        this._entries = entries;
    }

    /// <summary>Whether the normal instance's history: false for a <c>--new-instance</c>, set in <c>Program.Main</c>.</summary>
    public static bool InstanceWrites { get; set; } = true;

    /// <summary>The <c>index\</c> folder next to the exe.</summary>
    public static string DefaultFolder => System.IO.Path.Combine(AppContext.BaseDirectory, FileIndex.FolderName);

    /// <summary>The folder holding <see cref="FileName"/> and <see cref="FolderName"/>.</summary>
    public string Folder { get; }

    /// <summary>Whether it records and writes: false, it reads the list only.</summary>
    public bool Writes { get; }

    /// <summary>The entries, the newest first.</summary>
    public IReadOnlyList<DownloadEntry> Entries => this._entries;

    public int Count => this._entries.Count;

    private string ListPath => System.IO.Path.Combine(this.Folder, FileName);

    private string ThumbnailFolder => System.IO.Path.Combine(this.Folder, FolderName);

    /// <summary>An empty history, kept nowhere: before the real one is loaded.</summary>
    public static DownloadHistory Empty => new("", writes: false, []);

    /// <summary>
    /// The history kept in <paramref name="folder"/>: empty when its list is missing; when unreadable, the list renamed
    /// to <c>.bak</c> — replacing an older one — and an empty history written in its place, its <c>.bak</c>'s name in
    /// <paramref name="backup"/> (../CLAUDE.md § Config Files). A history that does not <paramref name="writes"/> renames
    /// and writes nothing: its list unreadable, it is empty.
    /// </summary>
    public static DownloadHistory Load(string folder, bool writes, out string? backup)
    {
        backup = null;
        string path = System.IO.Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            return new DownloadHistory(folder, writes, []);
        }

        try
        {
            return new DownloadHistory(folder, writes, Parse(File.ReadAllText(path)));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or InvalidCastException or ArgumentException or KeyNotFoundException)
        {
            var history = new DownloadHistory(folder, writes, []);
            if (writes)
            {
                string bak = path + ".bak";
                File.Move(path, bak, overwrite: true);
                history.Save();
                backup = System.IO.Path.GetFileName(bak);
            }

            return history;
        }
    }

    /// <summary>
    /// A load recorded as the newest entry — the entry of its URL already there replaced, its thumbnail with it — then
    /// the oldest dropped past <paramref name="limit"/>, the list written. Nothing with a limit of 0 (None). A history
    /// that does not <see cref="Writes"/> — a <c>--new-instance</c>'s — keeps the entry in memory, a copy of its
    /// thumbnail in <see cref="MemoryThumbnail"/>, and writes nothing (workfiles/20261120-download-history.md Iteration 5).
    /// </summary>
    public void Record(DownloadEntry entry, Bitmap? thumbnail, int limit)
    {
        if (limit <= 0)
        {
            return;
        }

        if (this._entries.FindIndex(e => e.Url == entry.Url) is var at and >= 0)
        {
            this.DeleteThumbnail(this._entries[at]);
            this._entries.RemoveAt(at);
        }

        if (this.Writes)
        {
            this._entries.Insert(0, entry with { Thumbnail = thumbnail is null ? null : this.WriteThumbnail(entry.Url, thumbnail) });
        }
        else
        {
            this._entries.Insert(0, entry with { Thumbnail = null });
            if (thumbnail is not null)
            {
                this._memoryThumbnails[entry.Url] = new Bitmap(thumbnail);
            }
        }

        this.DropPast(limit);
        this.Save();
    }

    /// <summary>The thumbnail a history that does not <see cref="Writes"/> keeps in memory for a load of its session, null otherwise.</summary>
    public Image? MemoryThumbnail(DownloadEntry entry) => this._memoryThumbnails.GetValueOrDefault(entry.Url);

    /// <summary>How many entries a limit of <paramref name="limit"/> drops.</summary>
    public int Excess(int limit) => Math.Max(0, this._entries.Count - Math.Max(0, limit));

    /// <summary>The entries past <paramref name="limit"/> dropped, their thumbnails with them, the list written; how many went.</summary>
    public int Trim(int limit)
    {
        int dropped = this.DropPast(limit);
        if (dropped > 0)
        {
            this.Save();
        }

        return dropped;
    }

    /// <summary>The entry of <paramref name="url"/> dropped, its thumbnail with it; whether there was one. The downloaded file is left.</summary>
    public bool Remove(string url)
    {
        int at = this._entries.FindIndex(e => e.Url == url);
        if (at < 0)
        {
            return false;
        }

        this.DeleteThumbnail(this._entries[at]);
        this._entries.RemoveAt(at);
        this.Save();
        return true;
    }

    /// <summary>Every entry dropped, the thumbnails with them; how many went.</summary>
    public int Clear() => this.Trim(0);

    /// <summary>The full path of an entry's thumbnail, null without one.</summary>
    public string? ThumbnailPath(DownloadEntry entry) =>
        entry.Thumbnail is { } name && this.Folder.Length > 0 ? System.IO.Path.Combine(this.ThumbnailFolder, name) : null;

    /// <summary>
    /// The entries matching every word of <paramref name="words"/> (<see cref="FileSearch.Words"/>) in their name or URL,
    /// folded as the search folds them: those holding more words whole first, then more at a word's start
    /// (<see cref="FileSearch.LevelOf"/>), the newest first within a level. No word: every entry.
    /// </summary>
    public static IReadOnlyList<DownloadEntry> Filter(IReadOnlyList<DownloadEntry> entries, string[] words)
    {
        if (words.Length == 0)
        {
            return entries;
        }

        var found = new List<(DownloadEntry Entry, int Whole, int Start, int Order)>();
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            string text = FileSearch.Fold(entry.Name + " " + entry.Url);
            int whole = 0;
            int start = 0;
            bool all = true;
            foreach (string word in words)
            {
                switch (FileSearch.LevelOf(text, word))
                {
                    case null:
                        all = false;
                        break;
                    case WordLevel.Whole:
                        whole++;
                        break;
                    case WordLevel.Start:
                        start++;
                        break;
                }

                if (!all)
                {
                    break;
                }
            }

            if (all)
            {
                found.Add((entry, whole, start, i));
            }
        }

        return [.. found.OrderByDescending(f => f.Whole).ThenByDescending(f => f.Start).ThenBy(f => f.Order).Select(f => f.Entry)];
    }

    private int DropPast(int limit)
    {
        int keep = Math.Max(0, limit);
        int dropped = 0;
        while (this._entries.Count > keep)
        {
            this.DeleteThumbnail(this._entries[^1]);
            this._entries.RemoveAt(this._entries.Count - 1);
            dropped++;
        }

        return dropped;
    }

    private void Save()
    {
        if (!this.Writes || this.Folder.Length == 0)
        {
            return;
        }

        var list = new JsonArray();
        foreach (var entry in this._entries)
        {
            list.Add(ToJson(entry));
        }

        var file = new JsonObject { ["version"] = Version, ["entries"] = list };
        Directory.CreateDirectory(this.Folder);
        string temp = this.ListPath + ".tmp";
        File.WriteAllText(temp, file.ToJsonString(WriteOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, this.ListPath, overwrite: true);
    }

    /// <summary>The thumbnail written under the URL's tag: a JPEG, or a PNG when it holds transparency; its file's name, null when it could not be written.</summary>
    private string? WriteThumbnail(string url, Bitmap thumbnail)
    {
        try
        {
            Directory.CreateDirectory(this.ThumbnailFolder);
            bool alpha = HasTransparency(thumbnail);
            string name = TagOf(url) + (alpha ? ".png" : ".jpg");
            string path = System.IO.Path.Combine(this.ThumbnailFolder, name);
            if (alpha)
            {
                thumbnail.Save(path, ImageFormat.Png);
            }
            else
            {
                var jpeg = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
                using var parameters = new EncoderParameters(1);
                parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)JpegQuality);
                thumbnail.Save(path, jpeg, parameters);
            }

            return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    private void DeleteThumbnail(DownloadEntry entry)
    {
        if (this._memoryThumbnails.Remove(entry.Url, out var kept))
        {
            kept.Dispose();
        }

        if (!this.Writes || this.ThumbnailPath(entry) is not { } path)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use: an orphan thumbnail, harmless.
        }
    }

    /// <summary>A short, stable tag of a URL: its thumbnail's name.</summary>
    internal static string TagOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? UrlDownloads.Tag(uri) : UrlDownloads.Tag(new Uri("about:" + Uri.EscapeDataString(url)));

    private static bool HasTransparency(Bitmap bitmap)
    {
        if (!Image.IsAlphaPixelFormat(bitmap.PixelFormat))
        {
            return false;
        }

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).A < 255)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<DownloadEntry> Parse(string json)
    {
        var root = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("Empty download history.");
        var list = root["entries"]?.AsArray() ?? throw new FormatException("No entries.");
        var entries = new List<DownloadEntry>(list.Count);
        foreach (var node in list)
        {
            var item = node?.AsObject() ?? throw new FormatException("A null entry.");
            string url = (string?)item["url"] ?? throw new FormatException("An entry without URL.");
            if (entries.Exists(e => e.Url == url))
            {
                continue;
            }

            int? width = (int?)item["width"];
            int? height = (int?)item["height"];
            double? duration = (double?)item["duration"];
            int? rating = (int?)item["rating"];
            entries.Add(new DownloadEntry(
                url,
                (string?)item["path"] ?? "",
                (string?)item["name"] ?? "",
                DateTime.Parse((string?)item["date"] ?? throw new FormatException("An entry without date."), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                (long?)item["size"],
                width is int w && height is int h ? new Size(w, h) : null,
                duration is double seconds ? TimeSpan.FromSeconds(seconds) : null,
                rating is int age and > 0 ? new ContentRating(age) : null,
                (bool?)item["account"] ?? false,
                (bool?)item["video"] ?? false,
                (string?)item["thumbnail"]));
        }

        return entries;
    }

    private static JsonObject ToJson(DownloadEntry entry)
    {
        var item = new JsonObject
        {
            ["url"] = entry.Url,
            ["path"] = entry.Path,
            ["name"] = entry.Name,
            ["date"] = entry.Date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        };
        if (entry.Size is { } size)
        {
            item["size"] = size;
        }

        if (entry.Dimensions is { } dimensions)
        {
            item["width"] = dimensions.Width;
            item["height"] = dimensions.Height;
        }

        if (entry.Duration is { } duration)
        {
            item["duration"] = duration.TotalSeconds;
        }

        if (entry.Rating is { } rating)
        {
            item["rating"] = rating.Age;
        }

        if (entry.WithAccount)
        {
            item["account"] = true;
        }

        if (entry.Video)
        {
            item["video"] = true;
        }

        if (entry.Thumbnail is { } thumbnail)
        {
            item["thumbnail"] = thumbnail;
        }

        return item;
    }
}
