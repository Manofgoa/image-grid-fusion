using ImageGridFusion.Explorer;

namespace ImageGridFusion.Tests.Explorer;

// The translator's decoding, vocabulary and cache, on fakes — the real model is never loaded
// (workfiles/20261117-french-explorer-search.md § Translation Engine).
[TestClass]
public sealed class QueryTranslatorTests
{
    private const long Start = 9;
    private const long Eos = 0;

    [TestMethod]
    public void TheDecoderTakesTheMostLikelyTokenUntilEos()
    {
        long[][] steps = [[5], [6], [Eos]];
        var asked = new List<long[]>();

        long[] ids = GreedyDecoder.Decode(generated => { asked.Add(generated); return Logits(steps[asked.Count - 1][0]); }, Start, Eos, Start, 10);

        CollectionAssert.AreEqual(new long[] { 5, 6 }, ids);
        CollectionAssert.AreEqual(new long[] { Start }, asked[0]);
        CollectionAssert.AreEqual(new long[] { Start, 5, 6 }, asked[2]);
    }

    [TestMethod]
    public void TheDecoderStopsAtItsLengthCap()
    {
        long[] ids = GreedyDecoder.Decode(_ => Logits(3), Start, Eos, Start, 4);

        CollectionAssert.AreEqual(new long[] { 3, 3, 3, 3 }, ids);
    }

    [TestMethod]
    public void TheDecoderNeverGeneratesTheBannedToken()
    {
        // The start token scores best: the next best is taken.
        var logits = new float[10];
        logits[Start] = 5;
        logits[4] = 2;
        int calls = 0;

        long[] ids = GreedyDecoder.Decode(_ => calls++ == 0 ? logits : Logits(Eos), Start, Eos, Start, 10);

        CollectionAssert.AreEqual(new long[] { 4 }, ids);
    }

    [TestMethod]
    public void TheVocabularyTurnsIdsIntoText()
    {
        var vocabulary = new MarianVocabulary(new Dictionary<string, int>
        {
            ["</s>"] = 0, ["<unk>"] = 1, ["▁a"] = 2, ["▁bott"] = 3, ["le"] = 4, ["▁of"] = 5, ["▁wine"] = 6, ["<pad>"] = 7,
        });

        Assert.AreEqual("a bottle of wine", vocabulary.Text([7, 2, 3, 4, 5, 6, 0, 99]));
        Assert.AreEqual(6L, vocabulary.IdOf("▁wine"));
        Assert.AreEqual(1L, vocabulary.IdOf("▁vin"));
    }

    [TestMethod]
    public void AQueryIsTranslatedOncePerSession()
    {
        var engine = new FakeEngine();
        using var translator = new QueryTranslator(() => engine, 60_000);

        Assert.IsNull(translator.Cached("vin"));
        Assert.AreEqual("wine", translator.Translate("vin"));
        Assert.AreEqual("wine", translator.Translate("vin"));
        Assert.AreEqual("wine", translator.Cached("vin"));

        Assert.AreEqual(1, engine.Calls);
    }

    [TestMethod]
    public void AReleasedEngineKeepsTheTranslationsAndLoadsAgain()
    {
        int created = 0;
        var engines = new List<FakeEngine>();
        using var translator = new QueryTranslator(() => { created++; var engine = new FakeEngine(); engines.Add(engine); return engine; }, 60_000);
        translator.Translate("vin");

        translator.Release();
        Assert.IsTrue(translator.IsLoaded, "Used just now: kept");

        translator.Release(force: true);
        Assert.IsFalse(translator.IsLoaded);
        Assert.IsTrue(engines[0].Disposed);
        Assert.AreEqual("wine", translator.Cached("vin"));

        translator.Translate("chat");
        Assert.AreEqual(2, created);
    }

    private static float[] Logits(long best)
    {
        var logits = new float[10];
        logits[best] = 1;
        return logits;
    }

    private sealed class FakeEngine : ITranslationEngine
    {
        public int Calls { get; private set; }

        public bool Disposed { get; private set; }

        public string Translate(string text)
        {
            this.Calls++;
            return text switch
            {
                "vin" => "wine",
                "chat" => "cat",
                _ => text,
            };
        }

        public void Dispose() => this.Disposed = true;
    }
}
