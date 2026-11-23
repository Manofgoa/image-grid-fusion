using System.Runtime.InteropServices;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.Explorer;

/// <summary>A file or a folder the Thumbnails pass makes the disk thumbnails of.</summary>
internal sealed record ThumbnailPassItem(string Key, string FullPath, ThumbnailStamp? Stamp, bool IsFolder, bool Cloud);

/// <summary>
/// The Thumbnails pass's pieces: what it reads, what the disk cache keeps when compacted, and one item made — a Shell
/// thumbnail, extracted when Windows' cache lacks it, written to every level. See
/// workfiles/20261120-explorer-faster-thumbnails.md § Filling.
/// </summary>
internal static class ThumbnailPass
{
    /// <summary>The side the Shell is asked at: the largest level, every smaller one reduced from it.</summary>
    public static int Side => ThumbnailStore.Levels[^1];

    /// <summary>The files of <paramref name="entries"/> that have a stamp, then the <paramref name="folders"/> — every one stamped now.</summary>
    public static ThumbnailPassItem[] Items(IEnumerable<IndexEntry> entries, IEnumerable<string> folders, string root)
    {
        var items = new List<ThumbnailPassItem>();
        foreach (var entry in entries)
        {
            if (entry.Stamp is { } stamp)
            {
                items.Add(new ThumbnailPassItem(
                    ThumbnailStore.FileKey(entry.RelativePath),
                    Path.Combine(root, entry.RelativePath),
                    new ThumbnailStamp(stamp.Size, stamp.Written.Ticks),
                    IsFolder: false,
                    entry.Cloud));
            }
        }

        foreach (string folder in folders)
        {
            string path = Path.Combine(root, folder);
            items.Add(new ThumbnailPassItem(ThumbnailStore.FolderKey(folder), path, ThumbnailStamp.OfFolder(path), IsFolder: true, Cloud: false));
        }

        return [.. items];
    }

    /// <summary>
    /// <paramref name="items"/> with those under <paramref name="focus"/> — the folder being looked at, its subfolders
    /// included, the folder itself too — first, each part in its own order; as they are when it is null.
    /// </summary>
    public static List<ThumbnailPassItem> Ordered(IEnumerable<ThumbnailPassItem> items, string? focus)
    {
        if (string.IsNullOrEmpty(focus))
        {
            return [.. items];
        }

        var under = new List<ThumbnailPassItem>();
        var others = new List<ThumbnailPassItem>();
        foreach (var item in items)
        {
            (IsUnder(item.FullPath, focus) ? under : others).Add(item);
        }

        under.AddRange(others);
        return under;
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or lies below it.</summary>
    public static bool IsUnder(string path, string folder)
    {
        string root = Path.TrimEndingDirectorySeparator(folder);
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && (path.Length == root.Length || path[root.Length] == Path.DirectorySeparatorChar || path[root.Length] == Path.AltDirectorySeparatorChar);
    }

    /// <summary>
    /// Whether the disk cache keeps an entry's key when compacted: a file still indexed, a folder holding one, a face of
    /// a file still indexed; any other key dropped.
    /// </summary>
    public static bool Keeps(string key, IReadOnlySet<string> files, IReadOnlySet<string> folders)
    {
        if (key.Length < 2 || key[1] != ':')
        {
            return false;
        }

        string rest = key[2..];
        return key[0] switch
        {
            'f' => files.Contains(rest),
            'd' => folders.Contains(rest),
            'p' => rest.IndexOf('|') is int at && at > 0 && files.Contains(rest[..at]),
            _ => false,
        };
    }

    /// <summary>
    /// One item made: its Shell picture — a cloud placeholder's, or a folder holding one, from Windows' cache only —
    /// written to every level; none to be had marked so, but a cloud one left for a later run.
    /// </summary>
    public static void Make(ThumbnailStore store, ThumbnailPassItem item)
    {
        if (item.Stamp is not { } stamp)
        {
            return;
        }

        try
        {
            using var picture = item.IsFolder
                ? ShellThumbnail.TryLoadFolder(item.FullPath, CloudFiles.HoldsPlaceholder(item.FullPath))
                : ShellThumbnail.TryLoad(item.FullPath, Side, cacheOnly: item.Cloud);
            if (picture is not null)
            {
                store.Write(item.Key, stamp, picture);
            }
            else if (!item.Cloud)
            {
                store.WriteNone(item.Key, stamp);
            }
        }
        catch (Exception ex) when (ex is ExternalException or ArgumentException or OutOfMemoryException or IOException or UnauthorizedAccessException)
        {
            // Unreadable this time: tried again at the next run.
        }
    }
}
