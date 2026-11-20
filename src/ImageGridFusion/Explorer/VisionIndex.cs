using System.Collections.Concurrent;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Text;

namespace ImageGridFusion.Explorer;

/// <summary>
/// The images' embeddings the Vision pass computed, cached in <see cref="FileName"/> in the indexing
/// folder — a file of its own, never a slot of the content texts, as the faces'. Binary: a header, a
/// version, the base folder, the model the embeddings come from — another one empties it — the key of the
/// vocabulary the tags were last computed with, then per file its relative path, the size and last write
/// (UTC ticks) it was analysed at, and its embedding — none for a file that could not be decoded, so it is
/// not analysed again until it changes; a file absent is not analysed yet. Read on the UI thread while the
/// pass writes it from a worker. See workfiles/20261027-image-content-analysis.md § Vision Index.
/// <para>
/// In memory the embeddings are <see cref="Half"/> values in shared blocks — half the weight of the file's
/// <see cref="float"/>s, no array of their own per file —, the file unchanged on disk
/// (workfiles/20261120-exe-size-and-memory.md § Embeddings in Memory).
/// </para>
/// </summary>
internal sealed class VisionIndex
{
    public const string FileName = "files.vision";

    /// <summary>How many embeddings a block holds: under the large object heap's threshold, so a block is compacted like any object.</summary>
    internal const int BlockEmbeddings = 48;

    private const string Magic = "ImageGridFusion vision";
    private const int Version = 1;

    private readonly ConcurrentDictionary<string, VisionFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _saving = new();

    // The blocks and the slots given back by a file dropped or analysed again, under _storing. A block never moves:
    // an embedding handed out keeps reading it.
    private readonly object _storing = new();
    private readonly List<Half[]> _blocks = [];
    private readonly Stack<int> _free = new();
    private int _used;
    private int _width;

    public VisionIndex(string baseFolder)
    {
        this.BaseFolder = FileIndex.NormalizeFolder(baseFolder);
    }

    /// <summary>The folder the embeddings belong to, normalized by <see cref="FileIndex.NormalizeFolder"/>.</summary>
    public string BaseFolder { get; }

    /// <summary>The key of the vocabulary the stored tags were computed with (<see cref="VisionTags.Key"/>); "" before any.</summary>
    public string TagsKey { get; set; } = "";

    public static string DefaultPath => Path.Combine(FileIndex.Folder, FileName);

    /// <summary>
    /// Reads the cached embeddings of <paramref name="baseFolder"/>; empty when there are none, they cannot
    /// be read, or they belong to another folder, another model or an unknown version.
    /// </summary>
    public static VisionIndex Load(string path, string baseFolder)
    {
        var index = new VisionIndex(baseFolder);
        try
        {
            using var reader = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
            if (reader.ReadString() != Magic || reader.ReadInt32() != Version
                || !string.Equals(Path.TrimEndingDirectorySeparator(reader.ReadString()), index.BaseFolder, StringComparison.OrdinalIgnoreCase)
                || reader.ReadString() != VisionEngineFiles.EmbeddingModelId)
            {
                return index;
            }

            index.TagsKey = reader.ReadString();
            int count = reader.ReadInt32();
            float[] embedding = [];
            for (int i = 0; i < count; i++)
            {
                string relative = reader.ReadString();
                long size = reader.ReadInt64();
                long ticks = reader.ReadInt64();
                int length = reader.ReadInt32();
                if (embedding.Length != length)
                {
                    embedding = new float[length];
                }

                for (int v = 0; v < length; v++)
                {
                    embedding[v] = reader.ReadSingle();
                }

                if (ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
                {
                    index.Set(relative, new FileStamp(size, new DateTime(ticks, DateTimeKind.Utc)), embedding);
                }
            }
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex) || ex is EndOfStreamException or FormatException or OverflowException or ArgumentException)
        {
            // What was read before the damage is kept: those files are not analysed again.
        }

        return index;
    }

    /// <summary>How many files the index holds, with or without an embedding.</summary>
    public int Count => this._files.Count;

    /// <summary>The bytes the embeddings' blocks take, every block counted whole.</summary>
    public long EmbeddingBytes
    {
        get
        {
            lock (this._storing)
            {
                return this._blocks.Sum(block => (long)block.Length * 2);
            }
        }
    }

    /// <summary>Whether the pass analysed the file at the stamp the scan found it with. False for an entry without a stamp.</summary>
    public bool IsCurrent(IndexEntry entry) =>
        entry.Stamp is { } stamp && this._files.TryGetValue(entry.RelativePath, out var file) && file.Stamp == stamp;

    /// <summary>A file's embedding; null when it has none or was not analysed.</summary>
    public ImageEmbedding? EmbeddingOf(string relativePath) =>
        this._files.TryGetValue(relativePath, out var file) ? file.Embedding : null;

    /// <summary>Every file with an embedding, its stamp and its embedding.</summary>
    public IEnumerable<(string RelativePath, FileStamp Stamp, ImageEmbedding Embedding)> WithEmbeddings() =>
        this._files.Where(pair => pair.Value.Embedding is not null).Select(pair => (pair.Key, pair.Value.Stamp, pair.Value.Embedding!.Value));

    /// <summary>
    /// Records a file's embedding at its stamp — empty for a file that could not be read. An embedding of another
    /// length than the ones kept — another model's — is recorded as none.
    /// </summary>
    public void Set(string relativePath, FileStamp stamp, float[] embedding)
    {
        lock (this._storing)
        {
            ImageEmbedding? stored = null;
            if (embedding.Length > 0 && (this._width == 0 || this._width == embedding.Length))
            {
                this._width = embedding.Length;
                int slot = this._free.Count > 0 ? this._free.Pop() : this._used++;
                var block = this.BlockOf(slot);
                int offset = (slot % BlockEmbeddings) * this._width;
                TensorPrimitives.ConvertToHalf(embedding, block.AsSpan(offset, this._width));
                stored = new ImageEmbedding(block, offset, this._width, new StrongBox<object?>());
                this.Release(relativePath);
                this._files[relativePath] = new VisionFile(stamp, slot, stored);
                return;
            }

            this.Release(relativePath);
            this._files[relativePath] = new VisionFile(stamp, -1, stored);
        }
    }

    /// <summary>Drops the embeddings of the files no longer in the index; true when any was dropped.</summary>
    public bool RetainOnly(IReadOnlyList<IndexEntry> entries)
    {
        var kept = new HashSet<string>(entries.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            kept.Add(entry.RelativePath);
        }

        bool dropped = false;
        lock (this._storing)
        {
            foreach (string path in this._files.Keys)
            {
                if (!kept.Contains(path) && this._files.TryRemove(path, out var file))
                {
                    dropped = true;
                    this.Free(file);
                }
            }
        }

        return dropped;
    }

    public void Clear()
    {
        lock (this._storing)
        {
            this._files.Clear();
            this._blocks.Clear();
            this._free.Clear();
            this._used = 0;
            this._width = 0;
        }

        this.TagsKey = "";
    }

    /// <summary>
    /// Writes the embeddings to a temp file, moved over the previous one: a crash keeps that one. Safe from
    /// any thread, one save at a time. Throws like <see cref="FileIndex.Save"/>.
    /// </summary>
    public void Save(string path)
    {
        lock (this._saving)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            var files = this._files.ToArray();
            using (var writer = new BinaryWriter(File.Create(temp), Encoding.UTF8))
            {
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(this.BaseFolder);
                writer.Write(VisionEngineFiles.EmbeddingModelId);
                writer.Write(this.TagsKey);
                writer.Write(files.Length);
                foreach (var (relative, file) in files)
                {
                    writer.Write(relative);
                    writer.Write(file.Stamp.Size);
                    writer.Write(file.Stamp.Written.Ticks);
                    var values = file.Embedding is { } embedding ? embedding.Values : [];
                    writer.Write(values.Length);
                    foreach (var value in values)
                    {
                        writer.Write((float)value);
                    }
                }
            }

            File.Move(temp, path, overwrite: true);
        }
    }

    /// <summary>Deletes a cached file; a missing one is no error. Throws like <see cref="File.Delete"/>.</summary>
    public static void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // The block holding a slot, added when the slots run past the last one. Under _storing.
    private Half[] BlockOf(int slot)
    {
        int index = slot / BlockEmbeddings;
        while (this._blocks.Count <= index)
        {
            this._blocks.Add(new Half[BlockEmbeddings * this._width]);
        }

        return this._blocks[index];
    }

    // A file's previous slot given back. Under _storing.
    private void Release(string relativePath)
    {
        if (this._files.TryGetValue(relativePath, out var previous))
        {
            this.Free(previous);
        }
    }

    // A slot given back for the next embedding. Under _storing.
    private void Free(VisionFile file)
    {
        if (file.Slot >= 0)
        {
            this._free.Push(file.Slot);
        }
    }

    private sealed record VisionFile(FileStamp Stamp, int Slot, ImageEmbedding? Embedding);
}
