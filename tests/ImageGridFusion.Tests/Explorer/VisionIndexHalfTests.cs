using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

/// <summary>
/// The vision embeddings kept as <see cref="Half"/> in shared blocks (workfiles/20261120-exe-size-and-memory.md
/// § Embeddings in Memory): the scores as close to the <see cref="float"/> ones as to rank alike, the file unchanged on
/// disk, each file's embedding found in its block, a slot given back reused.
/// </summary>
[TestClass]
public sealed class VisionIndexHalfTests
{
    private const int Width = 768;

    private static readonly FileStamp Stamp = new(1234, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc));

    private string _folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        this._folder = Path.Combine(Path.GetTempPath(), "vision-index-half-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._folder);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(this._folder, recursive: true);

    [TestMethod]
    public void AScoreStaysWithinAThousandthOfTheFloatOne()
    {
        var random = new Random(7);
        var query = Unit(random);
        var index = new VisionIndex(this._folder);
        for (int i = 0; i < 200; i++)
        {
            var embedding = Unit(random);
            index.Set($"image{i}.png", Stamp, embedding);

            float kept = index.EmbeddingOf($"image{i}.png")!.Value.Dot(query);

            Assert.AreEqual(Embeddings.Dot(embedding, query), kept, 1e-3f);
        }
    }

    [TestMethod]
    public void TheClosestImagesRankAlike()
    {
        var random = new Random(11);
        var query = Unit(random);
        var index = new VisionIndex(this._folder);
        var embeddings = new Dictionary<string, float[]>();
        for (int i = 0; i < 500; i++)
        {
            // Each image a share of the query plus noise, so the scores spread as real ones do.
            var embedding = Unit(random, query, i / 500f);
            embeddings[$"image{i}.png"] = embedding;
            index.Set($"image{i}.png", Stamp, embedding);
        }

        var byFloat = embeddings.OrderByDescending(pair => Embeddings.Dot(pair.Value, query)).Select(pair => pair.Key).Take(20).ToArray();
        var byHalf = index.WithEmbeddings().OrderByDescending(file => file.Embedding.Dot(query)).Select(file => file.RelativePath).Take(20).ToArray();

        CollectionAssert.AreEqual(byFloat, byHalf);
    }

    [TestMethod]
    public void TheFileIsWrittenAndReadBackAsFloats()
    {
        var random = new Random(3);
        string path = Path.Combine(this._folder, VisionIndex.FileName);
        var index = new VisionIndex(this._folder) { TagsKey = "tags" };
        var embeddings = Enumerable.Range(0, VisionIndex.BlockEmbeddings * 2 + 5).Select(_ => Unit(random)).ToArray();
        for (int i = 0; i < embeddings.Length; i++)
        {
            index.Set($"folder/image{i}.png", Stamp, embeddings[i]);
        }

        index.Set("unreadable.png", Stamp, []);
        index.Save(path);

        var loaded = VisionIndex.Load(path, this._folder);

        Assert.AreEqual(embeddings.Length + 1, loaded.Count);
        Assert.AreEqual("tags", loaded.TagsKey);
        Assert.IsNull(loaded.EmbeddingOf("unreadable.png"));
        for (int i = 0; i < embeddings.Length; i++)
        {
            var values = loaded.EmbeddingOf($"folder/image{i}.png")!.Value.ToArray();
            Assert.AreEqual(Width, values.Length);
            for (int v = 0; v < Width; v++)
            {
                Assert.AreEqual(embeddings[i][v], values[v], 1e-3f);
            }
        }
    }

    [TestMethod]
    public void AFileAnalysedAgainKeepsItsNewEmbeddingOnly()
    {
        var random = new Random(5);
        var index = new VisionIndex(this._folder);
        var first = Unit(random);
        var second = Unit(random);
        index.Set("a.png", Stamp, first);
        index.Set("b.png", Stamp, Unit(random));

        index.Set("a.png", Stamp, second);

        CollectionAssert.AreEqual(Rounded(second), index.EmbeddingOf("a.png")!.Value.ToArray());
        Assert.AreEqual(2, index.WithEmbeddings().Count());
    }

    [TestMethod]
    public void ASlotGivenBackIsReused()
    {
        var random = new Random(9);
        var index = new VisionIndex(this._folder);
        for (int i = 0; i < VisionIndex.BlockEmbeddings; i++)
        {
            index.Set($"image{i}.png", Stamp, Unit(random));
        }

        long full = index.EmbeddingBytes;
        index.RetainOnly([new IndexEntry("image1.png", DateTime.MinValue, Stamp)]);
        for (int i = 0; i < VisionIndex.BlockEmbeddings - 1; i++)
        {
            index.Set($"new{i}.png", Stamp, Unit(random));
        }

        Assert.AreEqual(full, index.EmbeddingBytes);
        Assert.AreEqual(VisionIndex.BlockEmbeddings, index.WithEmbeddings().Count());
    }

    private static float[] Unit(Random random, float[]? toward = null, float share = 0)
    {
        var vector = new float[Width];
        for (int i = 0; i < Width; i++)
        {
            vector[i] = (float)(random.NextDouble() * 2 - 1) + (toward is null ? 0 : toward[i] * share * Width / 10);
        }

        float length = MathF.Sqrt(vector.Sum(value => value * value));
        return [.. vector.Select(value => value / length)];
    }

    private static float[] Rounded(float[] values) => [.. values.Select(value => (float)(Half)value)];
}
