using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace ImageGridFusion.Explorer;

/// <summary>What a file or a folder was when its thumbnails were made: its size and its last write.</summary>
internal readonly record struct ThumbnailStamp(long Size, long Ticks)
{
    /// <summary>A file's stamp, read without opening it — a cloud placeholder stays online; null when it is gone.</summary>
    public static ThumbnailStamp? OfFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new ThumbnailStamp(info.Length, info.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>A folder's stamp: its last write, which changes as files come and go; null when it is gone.</summary>
    public static ThumbnailStamp? OfFolder(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            return info.Exists ? new ThumbnailStamp(0, info.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// The file explorer's own thumbnail cache of one index, on disk: every file's, folder's and face's picture at a few
/// fixed sizes — <see cref="Levels"/>, the longer side in pixels, the aspect ratio kept — so a tile gets a picture at
/// once whatever Windows' cache holds. One pack per level in <see cref="FolderName"/> of the index's folder, read on
/// demand an entry at a time and never held in memory: only the table of where each entry lies is. The smallest level
/// holds raw pixels, read without a decode; the others a JPEG, or a PNG when the picture has transparency. Keyed by
/// the path relative to the index's root and the stamp of what it shows; written by appending, the entries replaced
/// or gone dropped by <see cref="Compact"/>. Safe from any thread. See workfiles/20261120-explorer-faster-thumbnails.md.
/// </summary>
internal sealed class ThumbnailStore : IDisposable
{
    /// <summary>The cache's folder, in the index's folder.</summary>
    public const string FolderName = "thumbnail-cache";

    /// <summary>The sizes kept, the longer side in pixels, ascending.</summary>
    public static readonly int[] Levels = [16, 32, 64, 128];

    private readonly Pack[] _packs;

    /// <param name="indexFolder">The index's folder: the cache lives in its <see cref="FolderName"/>.</param>
    /// <param name="writes">Whether entries are written; a pack another process writes already is only read.</param>
    public ThumbnailStore(string indexFolder, bool writes)
    {
        this.Folder = Path.Combine(indexFolder, FolderName);
        this.Writes = writes;
        this._packs = [.. Levels.Select(level => new Pack(Path.Combine(this.Folder, FileNameOf(level)), writes))];
    }

    public string Folder { get; }

    public bool Writes { get; }

    /// <summary>A level's pack file name.</summary>
    public static string FileNameOf(int level) => $"level-{level}.pack";

    /// <summary>A file's key: its path relative to the index's root.</summary>
    public static string FileKey(string relative) => "f:" + relative;

    /// <summary>A folder's key.</summary>
    public static string FolderKey(string relative) => "d:" + relative;

    /// <summary>A face's key: its file's path relative to the index's root, then the face's box as its tile key writes it.</summary>
    public static string FaceKey(string relative, string box) => "p:" + relative + box;

    /// <summary>The index of the largest level not above <paramref name="side"/>; -1 when even the smallest is.</summary>
    public static int LevelFor(int side)
    {
        for (int i = Levels.Length - 1; i >= 0; i--)
        {
            if (Levels[i] <= side)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The bytes the cache's files take on the disk; 0 when they are not there.</summary>
    public static long BytesIn(string indexFolder)
    {
        try
        {
            string folder = Path.Combine(indexFolder, FolderName);
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles().Sum(file => file.Length) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// The sharpest picture kept for <paramref name="key"/> at its <paramref name="stamp"/> no larger than the level
    /// <paramref name="side"/> calls for — at that level when it is kept, else the nearest below —, with its level's
    /// index; null when none is.
    /// </summary>
    public Bitmap? Read(string key, ThumbnailStamp stamp, int side, out int level)
    {
        for (level = Math.Max(0, LevelFor(side)); level >= 0; level--)
        {
            if (this._packs[level].Read(key, stamp) is { } bitmap)
            {
                return bitmap;
            }
        }

        level = -1;
        return null;
    }

    /// <summary>
    /// Whether every level <paramref name="key"/> can have is kept at its <paramref name="stamp"/>: the largest one, or
    /// every one up to its source's size, or the mark that it has no thumbnail.
    /// </summary>
    public bool IsDone(string key, ThumbnailStamp stamp)
    {
        if (this._packs[0].Find(key, stamp) is not { } smallest)
        {
            return false;
        }

        return smallest.Format == PackFormat.None
            || this._packs[^1].Find(key, stamp) is not null
            || smallest.SourceSide < Levels[^1];
    }

    /// <summary>
    /// Keeps <paramref name="source"/> as <paramref name="key"/>'s picture at its <paramref name="stamp"/>: reduced to
    /// every level not larger than it — the smallest always — that is not kept at that stamp yet.
    /// </summary>
    public void Write(string key, ThumbnailStamp stamp, Bitmap source)
    {
        if (!this.Writes)
        {
            return;
        }

        int sourceSide = Math.Max(source.Width, source.Height);
        for (int i = 0; i < Levels.Length; i++)
        {
            if (i > 0 && Levels[i] > sourceSide)
            {
                break;
            }

            if (this._packs[i].Find(key, stamp) is { Format: not PackFormat.None })
            {
                continue;
            }

            using var reduced = Reduce(source, Levels[i]);
            bool alpha = HasAlpha(reduced);
            byte[] data = i == 0 ? Raw(reduced) : Encode(reduced, alpha);
            var format = i == 0 ? PackFormat.Raw : alpha ? PackFormat.Png : PackFormat.Jpeg;
            this._packs[i].Append(key, stamp, format, sourceSide, reduced.Width, reduced.Height, data);
        }
    }

    /// <summary>Marks <paramref name="key"/> at its <paramref name="stamp"/> as having no thumbnail, so a pass does not ask again until it changes.</summary>
    public void WriteNone(string key, ThumbnailStamp stamp)
    {
        if (this.Writes && this._packs[0].Find(key, stamp) is null)
        {
            this._packs[0].Append(key, stamp, PackFormat.None, 0, 0, 0, []);
        }
    }

    /// <summary>Every pack rewritten without the entries replaced since, nor those whose key <paramref name="keep"/> refuses — when they weigh enough to matter.</summary>
    public void Compact(Func<string, bool> keep)
    {
        if (!this.Writes)
        {
            return;
        }

        foreach (var pack in this._packs)
        {
            pack.Compact(keep);
        }
    }

    public void Dispose()
    {
        foreach (var pack in this._packs)
        {
            pack.Dispose();
        }
    }

    /// <summary><paramref name="source"/> fitted within <paramref name="side"/> × <paramref name="side"/>, its proportions kept, never enlarged.</summary>
    internal static Bitmap Reduce(Bitmap source, int side)
    {
        double scale = Math.Min(1.0, (double)side / Math.Max(source.Width, source.Height));
        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var reduced = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(reduced);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        return reduced;
    }

    private static bool HasAlpha(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[bitmap.Width * 4];
            for (int y = 0; y < bitmap.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                for (int x = 3; x < row.Length; x += 4)
                {
                    if (row[x] != 255)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static byte[] Raw(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = bitmap.Width * 4;
            var bytes = new byte[rowBytes * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + (y * data.Stride), bytes, y * rowBytes, rowBytes);
            }

            return bytes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static Bitmap FromRaw(byte[] bytes, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(bytes, y * width * 4, data.Scan0 + (y * data.Stride), width * 4);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    private static readonly ImageCodecInfo? JpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

    private static byte[] Encode(Bitmap bitmap, bool alpha)
    {
        using var stream = new MemoryStream();
        if (alpha || JpegCodec is null)
        {
            bitmap.Save(stream, ImageFormat.Png);
        }
        else
        {
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
            bitmap.Save(stream, JpegCodec, parameters);
        }

        return stream.ToArray();
    }

    private static Bitmap Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var decoded = new Bitmap(stream);
        return new Bitmap(decoded);
    }

    internal enum PackFormat : byte
    {
        None = 0,
        Raw = 1,
        Jpeg = 2,
        Png = 3,
    }

    /// <summary>Where an entry lies in its pack, and what it is.</summary>
    internal sealed record Slot(long Offset, int Length, ThumbnailStamp Stamp, PackFormat Format, int SourceSide, int Width, int Height);

    /// <summary>
    /// One level's file: a header, then records appended — magic, key, stamp, format, source side, size, data — the
    /// table of the last record of each key read at the first use. A record cut short ends the file: the next append
    /// writes over it.
    /// </summary>
    private sealed class Pack(string path, bool writes) : IDisposable
    {
        private const uint FileMagic = 0x54464749; // "IGFT"
        private const uint RecordMagic = 0x52544749; // "IGTR"
        private const int Version = 1;
        private const long CompactFloor = 1L << 20;

        private readonly object _lock = new();
        private Dictionary<string, Slot>? _slots;
        private FileStream? _stream;
        private long _end;
        private long _dead;
        private bool _failed;
        private bool _writing;

        public Slot? Find(string key, ThumbnailStamp stamp)
        {
            lock (this._lock)
            {
                return this.Open() && this._slots!.TryGetValue(key, out var slot) && slot.Stamp == stamp ? slot : null;
            }
        }

        public Bitmap? Read(string key, ThumbnailStamp stamp)
        {
            Slot slot;
            byte[] bytes;
            lock (this._lock)
            {
                if (!this.Open() || !this._slots!.TryGetValue(key, out var found) || found.Stamp != stamp || found.Format == PackFormat.None)
                {
                    return null;
                }

                slot = found;
                bytes = new byte[slot.Length];
                try
                {
                    this._stream!.Position = slot.Offset;
                    this._stream.ReadExactly(bytes);
                }
                catch (Exception ex) when (ex is IOException or EndOfStreamException)
                {
                    this._slots.Remove(key);
                    return null;
                }
            }

            try
            {
                return slot.Format == PackFormat.Raw ? FromRaw(bytes, slot.Width, slot.Height) : Decode(bytes);
            }
            catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
            {
                return null;
            }
        }

        public void Append(string key, ThumbnailStamp stamp, PackFormat format, int sourceSide, int width, int height, byte[] data)
        {
            lock (this._lock)
            {
                if (!writes || !this.Open() || !this._writing)
                {
                    return;
                }

                try
                {
                    using var buffer = new MemoryStream();
                    using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
                    {
                        if (this._end == 0)
                        {
                            writer.Write(FileMagic);
                            writer.Write(Version);
                        }

                        writer.Write(RecordMagic);
                        writer.Write(key);
                        writer.Write(stamp.Size);
                        writer.Write(stamp.Ticks);
                        writer.Write((byte)format);
                        writer.Write((ushort)Math.Min(sourceSide, ushort.MaxValue));
                        writer.Write((ushort)width);
                        writer.Write((ushort)height);
                        writer.Write(data.Length);
                    }

                    long dataOffset = this._end + buffer.Length;
                    buffer.Write(data);
                    this._stream!.Position = this._end;
                    buffer.Position = 0;
                    buffer.CopyTo(this._stream);
                    this._stream.SetLength(this._end + buffer.Length);
                    this._stream.Flush();
                    this._end += buffer.Length;
                    if (this._slots!.TryGetValue(key, out var replaced))
                    {
                        this._dead += replaced.Length;
                    }

                    this._slots[key] = new Slot(dataOffset, data.Length, stamp, format, sourceSide, width, height);
                }
                catch (IOException)
                {
                    // A full disk or a lost drive: the entry is not kept, the tile shows what it read anyway.
                }
            }
        }

        public void Compact(Func<string, bool> keep)
        {
            lock (this._lock)
            {
                if (!this.Open() || !this._writing)
                {
                    return;
                }

                var gone = this._slots!.Where(pair => !keep(pair.Key)).ToArray();
                long goneBytes = gone.Sum(pair => (long)pair.Value.Length);
                if (this._dead + goneBytes < CompactFloor || this._dead + goneBytes < this._end / 4)
                {
                    return;
                }

                string temporary = path + ".tmp";
                try
                {
                    var kept = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
                    using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var writer = new BinaryWriter(output, Encoding.UTF8))
                    {
                        writer.Write(FileMagic);
                        writer.Write(Version);
                        foreach (var (key, slot) in this._slots!.Where(pair => keep(pair.Key)))
                        {
                            var data = new byte[slot.Length];
                            this._stream!.Position = slot.Offset;
                            this._stream.ReadExactly(data);
                            writer.Write(RecordMagic);
                            writer.Write(key);
                            writer.Write(slot.Stamp.Size);
                            writer.Write(slot.Stamp.Ticks);
                            writer.Write((byte)slot.Format);
                            writer.Write((ushort)Math.Min(slot.SourceSide, ushort.MaxValue));
                            writer.Write((ushort)slot.Width);
                            writer.Write((ushort)slot.Height);
                            writer.Write(data.Length);
                            writer.Flush();
                            kept[key] = slot with { Offset = output.Position };
                            writer.Write(data);
                        }
                    }

                    this._stream!.Dispose();
                    this._stream = null;
                    File.Move(temporary, path, overwrite: true);
                    this._slots = null;
                    this._end = 0;
                    this._dead = 0;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                    {
                    }
                }
                finally
                {
                    this._slots = null;
                    this._stream?.Dispose();
                    this._stream = null;
                    this._writing = false;
                    this._failed = false;
                }
            }
        }

        public void Dispose()
        {
            lock (this._lock)
            {
                this._stream?.Dispose();
                this._stream = null;
                this._slots = null;
                this._failed = true;
            }
        }

        /// <summary>Opens the file and reads its table at the first use; false when it cannot be — the pack then answers nothing.</summary>
        private bool Open()
        {
            if (this._slots is not null)
            {
                return true;
            }

            if (this._failed)
            {
                return false;
            }

            try
            {
                // One writer per pack: another process writing it already — a second instance of the same exe —, this one only reads.
                if (writes && this.TryOpenForWriting())
                {
                }
                else if (File.Exists(path))
                {
                    this._stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                }
                else
                {
                    this._slots = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
                    return true;
                }

                this._slots = this.ReadTable(out this._end, out this._dead);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                this._stream?.Dispose();
                this._stream = null;
                this._failed = true;
                return false;
            }
        }

        private bool TryOpenForWriting()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                this._stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
                this._writing = true;
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private Dictionary<string, Slot> ReadTable(out long end, out long dead)
        {
            var slots = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
            end = 0;
            dead = 0;
            var stream = this._stream!;
            stream.Position = 0;
            using var reader = new BinaryReader(new BufferedStream(stream, 1 << 16), Encoding.UTF8, leaveOpen: true);
            try
            {
                if (stream.Length < 8 || reader.ReadUInt32() != FileMagic || reader.ReadInt32() != Version)
                {
                    return slots;
                }

                long position = 8;
                end = position;
                while (position < stream.Length)
                {
                    if (reader.ReadUInt32() != RecordMagic)
                    {
                        break;
                    }

                    string key = reader.ReadString();
                    var stamp = new ThumbnailStamp(reader.ReadInt64(), reader.ReadInt64());
                    var format = (PackFormat)reader.ReadByte();
                    int sourceSide = reader.ReadUInt16();
                    int width = reader.ReadUInt16();
                    int height = reader.ReadUInt16();
                    int length = reader.ReadInt32();
                    long dataOffset = position + 4 + Encoding.UTF8.GetByteCount(key) + LengthPrefix(key) + 8 + 8 + 1 + 2 + 2 + 2 + 4;
                    if (length < 0 || dataOffset + length > stream.Length || format > PackFormat.Png)
                    {
                        break;
                    }

                    reader.BaseStream.Seek(dataOffset + length, SeekOrigin.Begin);
                    if (slots.TryGetValue(key, out var replaced))
                    {
                        dead += replaced.Length;
                    }

                    slots[key] = new Slot(dataOffset, length, stamp, format, sourceSide, width, height);
                    position = dataOffset + length;
                    end = position;
                }
            }
            catch (EndOfStreamException)
            {
                // A record cut short: the file ends at the last whole one.
            }

            return slots;
        }

        /// <summary>The bytes of <see cref="BinaryWriter.Write(string)"/>'s length prefix for <paramref name="key"/>.</summary>
        private static int LengthPrefix(string key)
        {
            int count = Encoding.UTF8.GetByteCount(key);
            int bytes = 1;
            while (count >= 0x80)
            {
                count >>= 7;
                bytes++;
            }

            return bytes;
        }
    }
}

/// <summary>
/// The thumbnail stores of the indexes — the base folder's and each secondary source's — found by the full path of
/// what a tile shows: the store of the root holding it, and its path relative to that root. A path under no root has
/// none. Safe from any thread.
/// </summary>
internal static class ThumbnailStores
{
    private static readonly object Lock = new();
    private static readonly List<(string Root, ThumbnailStore Store)> Roots = [];

    /// <summary>Whether the stores write; set before any store — the tests' stores pass their own.</summary>
    public static bool Writes { get; set; } = true;

    /// <summary>
    /// The roots now indexed, each with its index's folder: a store kept for a root still there, opened for a new one,
    /// closed for one gone.
    /// </summary>
    public static void SetRoots(IEnumerable<(string Root, string IndexFolder)> roots)
    {
        lock (Lock)
        {
            var wanted = roots.ToArray();
            foreach (var gone in Roots.Where(held => !wanted.Any(root => SameRoot(root, held))).ToArray())
            {
                gone.Store.Dispose();
                Roots.Remove(gone);
            }

            foreach (var root in wanted.Where(root => !Roots.Any(held => SameRoot(root, held))))
            {
                Roots.Add((Path.TrimEndingDirectorySeparator(root.Root), new ThumbnailStore(root.IndexFolder, Writes)));
            }
        }
    }

    /// <summary>The store holding <paramref name="fullPath"/>, with its path relative to the store's root; null when no root holds it.</summary>
    public static ThumbnailStore? For(string fullPath, out string relative)
    {
        lock (Lock)
        {
            foreach (var (root, store) in Roots)
            {
                if (fullPath.Length > root.Length + 1 && fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    && (fullPath[root.Length] == Path.DirectorySeparatorChar || fullPath[root.Length] == Path.AltDirectorySeparatorChar))
                {
                    relative = fullPath[(root.Length + 1)..];
                    return store;
                }
            }
        }

        relative = "";
        return null;
    }

    /// <summary>The store of the index in <paramref name="indexFolder"/>, when its root is held.</summary>
    public static ThumbnailStore? OfIndex(string indexFolder)
    {
        string folder = Path.Combine(indexFolder, ThumbnailStore.FolderName);
        lock (Lock)
        {
            return Roots.FirstOrDefault(held => string.Equals(held.Store.Folder, folder, StringComparison.OrdinalIgnoreCase)).Store;
        }
    }

    /// <summary>
    /// Every store's files deleted — the ones of <paramref name="indexFolders"/> too, held or not — the stores opened
    /// again empty; the bytes freed, and the first error met, if any.
    /// </summary>
    public static (long Freed, string? Error) Forget(IEnumerable<string> indexFolders)
    {
        lock (Lock)
        {
            var reopened = Roots.Select(held => (held.Root, IndexFolder: Path.GetDirectoryName(held.Store.Folder)!)).ToArray();
            foreach (var (_, store) in Roots)
            {
                store.Dispose();
            }

            Roots.Clear();
            long freed = 0;
            string? error = null;
            foreach (string indexFolder in reopened.Select(root => root.IndexFolder).Concat(indexFolders).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string folder = Path.Combine(indexFolder, ThumbnailStore.FolderName);
                long bytes = ThumbnailStore.BytesIn(indexFolder);
                try
                {
                    if (Directory.Exists(folder))
                    {
                        Directory.Delete(folder, recursive: true);
                        freed += bytes;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    error ??= ex.Message;
                }
            }

            foreach (var root in reopened)
            {
                Roots.Add((root.Root, new ThumbnailStore(root.IndexFolder, Writes)));
            }

            return (freed, error);
        }
    }

    /// <summary>The store of <paramref name="indexFolder"/> closed, its root dropped — before its index is deleted.</summary>
    public static void Close(string indexFolder)
    {
        string folder = Path.Combine(indexFolder, ThumbnailStore.FolderName);
        lock (Lock)
        {
            foreach (var held in Roots.Where(held => string.Equals(held.Store.Folder, folder, StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                held.Store.Dispose();
                Roots.Remove(held);
            }
        }
    }

    private static bool SameRoot((string Root, string IndexFolder) root, (string Root, ThumbnailStore Store) held) =>
        string.Equals(Path.TrimEndingDirectorySeparator(root.Root), held.Root, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.Combine(root.IndexFolder, ThumbnailStore.FolderName), held.Store.Folder, StringComparison.OrdinalIgnoreCase);
}
