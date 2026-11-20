namespace ImageGridFusion.Imaging;

/// <summary>The ONNX engines, as the memory readout and the ⚙ Memory submenu name them, in the order they list them.</summary>
internal enum EngineKind
{
    Cutout,
    Upscale,
    VisionSearch,
    Vision,
    Faces,
    Captions,
    RapidOcr,
}

/// <summary>An engine loaded and its estimate: the sum of its open models' file sizes — their weights, never their working memory.</summary>
internal sealed record LoadedEngine(EngineKind Kind, long Bytes);

/// <summary>
/// The ONNX sessions open, the one place that knows them (workfiles/20261120-engines-memory-unload.md § Loaded Engines
/// Registry): every holder of a session registers its models when it creates it, and disposes the handle with it.
/// ONNX Runtime gives no memory per session: an engine's estimate is its models' file sizes, marked ≈ wherever it shows.
/// Thread-safe; <see cref="Changed"/> is raised on the thread that opened or closed a handle.
/// </summary>
internal static class LoadedEngines
{
    private static readonly object Gate = new();
    private static readonly List<Handle> Handles = [];

    /// <summary>Raised when a handle opens or closes, on its own thread.</summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// Registers the models at <paramref name="paths"/> as open for <paramref name="kind"/>, their sizes read once now;
    /// disposing the handle unregisters them. A file that cannot be read counts as 0.
    /// </summary>
    public static IDisposable Open(EngineKind kind, params string[] paths) => Open(kind, paths.Sum(SizeOf));

    /// <summary>Registers <paramref name="bytes"/> as open for <paramref name="kind"/>; disposing the handle unregisters them.</summary>
    public static IDisposable Open(EngineKind kind, long bytes)
    {
        var handle = new Handle(kind, Math.Max(0, bytes));
        lock (Gate)
        {
            Handles.Add(handle);
        }

        Changed?.Invoke(null, EventArgs.Empty);
        return handle;
    }

    /// <summary>The engines loaded, one row per kind — its models summed —, in <see cref="EngineKind"/>'s order.</summary>
    public static IReadOnlyList<LoadedEngine> Snapshot()
    {
        lock (Gate)
        {
            return Handles
                .GroupBy(h => h.Kind)
                .OrderBy(g => g.Key)
                .Select(g => new LoadedEngine(g.Key, g.Sum(h => h.Bytes)))
                .ToArray();
        }
    }

    /// <summary>The estimate of every engine loaded together.</summary>
    public static long TotalBytes
    {
        get
        {
            lock (Gate)
            {
                return Handles.Sum(h => h.Bytes);
            }
        }
    }

    private static long SizeOf(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }

    private static void Close(Handle handle)
    {
        bool removed;
        lock (Gate)
        {
            removed = Handles.Remove(handle);
        }

        if (removed)
        {
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    // One registration: compared by reference, so two models of one size stay apart.
    private sealed class Handle(EngineKind kind, long bytes) : IDisposable
    {
        public EngineKind Kind { get; } = kind;

        public long Bytes { get; } = bytes;

        public void Dispose() => Close(this);
    }
}
