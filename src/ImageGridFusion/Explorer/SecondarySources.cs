using System.Security.Cryptography;
using System.Text;

namespace ImageGridFusion.Explorer;

/// <summary>
/// Where an index keeps its files: the base folder's in the indexing folder itself, each secondary
/// source's in a folder of its own below it (<see cref="SecondarySources.IndexFolderOf"/>) — the four
/// files of an index, each read and written at its path here. See workfiles/20261105-secondary-file-sources.md
/// § The Source's Index.
/// </summary>
internal sealed record IndexFiles(string Folder)
{
    /// <summary>The base folder's: the indexing folder next to the exe.</summary>
    public static IndexFiles Main => new(FileIndex.Folder);

    /// <summary>A secondary source's: its own folder below the indexing folder.</summary>
    public static IndexFiles Of(string sourceFolder) => new(SecondarySources.IndexFolderOf(sourceFolder));

    public string Index => Path.Combine(this.Folder, FileIndex.FileName);

    public string Content => Path.Combine(this.Folder, ContentIndex.FileName);

    public string Faces => Path.Combine(this.Folder, FaceIndex.FileName);

    public string Vision => Path.Combine(this.Folder, VisionIndex.FileName);
}

/// <summary>
/// A secondary source as the settings keep it: its folder, as a full path, and its color — an index into the
/// palette (<c>UI/SourceColors</c>), given when it is added and kept until it is removed.
/// </summary>
internal sealed record SecondarySource(string Folder, int Color);

/// <summary>
/// The secondary sources: folders on disk, anywhere, shown as folders of the base folder's root in the
/// folder view, each indexed apart — never overlapping the base folder nor one another, so a file belongs
/// to one index only. See workfiles/20261105-secondary-file-sources.md.
/// </summary>
internal static class SecondarySources
{
    /// <summary>The folder of the indexing folder holding one folder per source (RULES.md's kebab-case folder names).</summary>
    public const string FolderName = "secondary-sources";

    /// <summary>The folder holding every source's index folder.</summary>
    public static string Folder => Path.Combine(FileIndex.Folder, FolderName);

    /// <summary>A source's index folder: a short hash of its full path, case ignored, so a rename of the source is a new one.</summary>
    public static string IndexFolderOf(string sourceFolder) => Path.Combine(Folder, IdOf(sourceFolder));

    /// <summary>The id of a source: the first 16 hex digits of the SHA-256 of its normalized path, in lower case.</summary>
    public static string IdOf(string sourceFolder)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(FileIndex.NormalizeFolder(sourceFolder).ToLowerInvariant()));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or lies below it, both normalized, case ignored.</summary>
    public static bool Holds(string folder, string path)
    {
        string root = Path.TrimEndingDirectorySeparator(folder);
        return path.Length >= root.Length
            && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && (path.Length == root.Length || path[root.Length] is '\\' or '/' || root.EndsWith('\\'));
    }

    /// <summary>Whether two folders overlap: one of them is the other, or holds it.</summary>
    public static bool Overlap(string a, string b) => Holds(a, b) || Holds(b, a);

    /// <summary>
    /// Why <paramref name="candidate"/> cannot be added as a source — it is the base folder or overlaps it,
    /// or overlaps a source already listed — as the reason to say; null when it can.
    /// </summary>
    public static string? Refusal(string candidate, string? baseFolder, IEnumerable<string> sources)
    {
        string folder = FileIndex.NormalizeFolder(candidate);
        if (baseFolder is not null)
        {
            string root = FileIndex.NormalizeFolder(baseFolder);
            if (string.Equals(folder, root, StringComparison.OrdinalIgnoreCase))
            {
                return Resources.Strings.SourcesRefusedBase;
            }

            if (Holds(root, folder))
            {
                return Resources.Strings.SourcesRefusedInsideBase;
            }

            if (Holds(folder, root))
            {
                return Resources.Strings.SourcesRefusedHoldsBase;
            }
        }

        foreach (string source in sources)
        {
            string other = FileIndex.NormalizeFolder(source);
            if (string.Equals(folder, other, StringComparison.OrdinalIgnoreCase))
            {
                return Resources.Strings.SourcesRefusedListed;
            }

            if (Overlap(folder, other))
            {
                return Resources.Texts.Format(Resources.Strings.SourcesRefusedOverlaps, other);
            }
        }

        return null;
    }

    /// <summary>
    /// <paramref name="folders"/> with their colors, indexes into a palette of <paramref name="colors"/>: each folder
    /// already in <paramref name="before"/> keeps its own, so removing a source never recolors the others; a new one
    /// takes the palette's first color no source holds, else the one the fewest hold. See
    /// workfiles/20261105-secondary-file-sources.md § Source Colors.
    /// </summary>
    public static IReadOnlyList<SecondarySource> Colored(IEnumerable<string> folders, IEnumerable<SecondarySource> before, int colors)
    {
        var kept = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in before)
        {
            kept.TryAdd(source.Folder, source.Color);
        }

        string[] wanted = [.. folders];
        int[] held = new int[Math.Max(1, colors)];
        foreach (string folder in wanted)
        {
            if (kept.TryGetValue(folder, out int color) && color >= 0 && color < held.Length)
            {
                held[color]++;
            }
        }

        var result = new List<SecondarySource>(wanted.Length);
        foreach (string folder in wanted)
        {
            if (!kept.TryGetValue(folder, out int color) || color < 0 || color >= held.Length)
            {
                color = Array.IndexOf(held, held.Min());
                held[color]++;
                kept[folder] = color;
            }

            result.Add(new SecondarySource(folder, color));
        }

        return result;
    }

    /// <summary>How many times a deletion is tried before its failure is given back (<see cref="DeleteFolder"/>).</summary>
    public const int DeleteAttempts = 5;

    /// <summary>The wait between two attempts: a file held a moment — an antivirus, the Search indexer — let go meanwhile.</summary>
    public static readonly TimeSpan DeleteRetryDelay = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Deletes a source's index folder — its four files — once it is removed; the source's folder on disk
    /// is never touched. Tried again a few times on a file held, then throws like the deletion does — the
    /// next start deletes it then (<see cref="CleanOrphans(IEnumerable{string})"/>); nothing to delete is no failure.
    /// See workfiles/20261109-secondary-source-index-deletion.md § Deletion at Removal.
    /// </summary>
    public static void DeleteIndex(string sourceFolder) => DeleteFolder(IndexFolderOf(sourceFolder));

    /// <summary>
    /// Deletes <paramref name="folder"/> and everything in it, tried <see cref="DeleteAttempts"/> times
    /// <see cref="DeleteRetryDelay"/> apart while a file is held; the last failure thrown. Blocks: called off the UI thread.
    /// </summary>
    public static void DeleteFolder(string folder)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < DeleteAttempts)
            {
                Thread.Sleep(DeleteRetryDelay);
            }
        }
    }

    /// <summary>The room a source's index takes on disk, in bytes: its files' lengths added up; 0 when it has none.</summary>
    public static long IndexSize(string sourceFolder) => FolderSize(IndexFolderOf(sourceFolder));

    /// <summary>The lengths of the files in <paramref name="folder"/> and below it added up; 0 when it does not exist or cannot be read.</summary>
    public static long FolderSize(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length)
                : 0;
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            return 0;
        }
    }

    /// <summary>Whether <paramref name="name"/> is shaped like a source's id (<see cref="IdOf"/>): 16 lowercase hex digits.</summary>
    public static bool IsId(string name) => name.Length == 16 && name.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>
    /// The folders of <paramref name="folderNames"/> — the names found in <see cref="Folder"/> — holding the index of
    /// no source of <paramref name="sourceFolders"/>: shaped like an id, and the id of none of them. Anything else is
    /// left alone. See workfiles/20261109-secondary-source-index-deletion.md § Start-Up Cleanup of Orphans.
    /// </summary>
    public static IReadOnlyList<string> Orphans(IEnumerable<string> folderNames, IEnumerable<string> sourceFolders)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string source in sourceFolders)
        {
            try
            {
                ids.Add(IdOf(source));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // A path the explorer refuses has no index either.
            }
        }

        return [.. folderNames.Where(name => IsId(name) && !ids.Contains(name))];
    }

    /// <summary>
    /// The indexes of the sources no longer in the settings deleted — a removal whose deletion failed or was cut short by
    /// the exit, a source taken out of the settings by hand: by the normal instance only, at start-up. Gives how many
    /// went; one that cannot be deleted is left for the next start.
    /// </summary>
    public static int CleanOrphans(IEnumerable<string> sourceFolders) => CleanOrphans(Folder, sourceFolders);

    /// <summary><see cref="CleanOrphans(IEnumerable{string})"/> in <paramref name="root"/>, the folder holding the sources' index folders.</summary>
    public static int CleanOrphans(string root, IEnumerable<string> sourceFolders)
    {
        string[] names;
        try
        {
            if (!Directory.Exists(root))
            {
                return 0;
            }

            names = [.. Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()];
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex))
        {
            return 0;
        }

        int deleted = 0;
        foreach (string name in Orphans(names, sourceFolders))
        {
            try
            {
                Directory.Delete(Path.Combine(root, name), recursive: true);
                deleted++;
            }
            catch (Exception ex) when (FileIndex.IsFileError(ex))
            {
                // Tried again at the next start.
            }
        }

        return deleted;
    }
}
