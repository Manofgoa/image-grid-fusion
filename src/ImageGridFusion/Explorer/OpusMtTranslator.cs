using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace ImageGridFusion.Explorer;

/// <summary>
/// Opus-MT fr-en, from the downloaded translation engine (<see cref="TranslationEngineFiles"/>): a French text in
/// English. The text cut into the source model's SentencePiece pieces, each given its id by the vocabulary, EOS
/// appended, through the encoder; then the decoder, greedily (<see cref="GreedyDecoder"/>), from the pad token, the pad
/// token never generated, up to EOS or <see cref="MaxTokens"/>; the ids turned back into text by the vocabulary.
/// Loaded by <see cref="QueryTranslator"/> when a query first needs it. See
/// workfiles/20261117-french-explorer-search.md § Translation Engine.
/// </summary>
internal sealed class OpusMtTranslator : ITranslationEngine
{
    /// <summary>The most tokens a translation has: a query is a few words.</summary>
    public const int MaxTokens = 32;

    /// <summary>The most tokens of a query read.</summary>
    private const int MaxSourceTokens = 64;

    // The model's config.json: EOS, and the pad token the decoder starts from and never generates.
    private const long Eos = 0;
    private const long Pad = 59513;

    private readonly InferenceSession _encoder;
    private readonly InferenceSession _decoder;
    private readonly SentencePieceTokenizer _tokenizer;
    private readonly MarianVocabulary _vocabulary;

    /// <summary>Loads the models, the tokenizer and the vocabulary — ONNX Runtime's native DLL resolved from the OCR engine's folder first. Throws when they do not load.</summary>
    public OpusMtTranslator()
        : this(TranslationEngineFiles.Folder)
    {
    }

    /// <summary>Loads the models, the tokenizer and the vocabulary from <paramref name="folder"/>.</summary>
    internal OpusMtTranslator(string folder)
    {
        OcrEngineFiles.ResolveNativeLibraries();
        using (var model = File.OpenRead(Path.Combine(folder, TranslationEngineFiles.SourceModel)))
        {
            this._tokenizer = SentencePieceTokenizer.Create(model, false, false);
        }

        using (var stream = File.OpenRead(Path.Combine(folder, TranslationEngineFiles.Vocabulary)))
        {
            this._vocabulary = new MarianVocabulary(JsonSerializer.Deserialize<Dictionary<string, int>>(stream) ?? []);
        }

        using var options = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR, IntraOpNumThreads = 2 };
        this._encoder = new InferenceSession(Path.Combine(folder, TranslationEngineFiles.Encoder), options);
        try
        {
            this._decoder = new InferenceSession(Path.Combine(folder, TranslationEngineFiles.Decoder), options);
        }
        catch
        {
            this._encoder.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        this._encoder.Dispose();
        this._decoder.Dispose();
    }

    public string Translate(string text)
    {
        var source = this._tokenizer.EncodeToTokens(text, out _, false, false)
            .Take(MaxSourceTokens - 1)
            .Select(token => this._vocabulary.IdOf(token.Value))
            .Append(Eos)
            .ToArray();
        var mask = new DenseTensor<long>(Enumerable.Repeat(1L, source.Length).ToArray(), [1, source.Length]);
        DenseTensor<float> encoded;
        using (var results = this._encoder.Run([
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(source, [1, source.Length])),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask)]))
        {
            encoded = results.First(r => r.Name == "last_hidden_state").AsTensor<float>().ToDenseTensor();
        }

        var ids = GreedyDecoder.Decode(
            generated =>
            {
                using var results = this._decoder.Run([
                    NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(generated, [1, generated.Length])),
                    NamedOnnxValue.CreateFromTensor("encoder_attention_mask", mask),
                    NamedOnnxValue.CreateFromTensor("encoder_hidden_states", encoded)]);
                var logits = results.First(r => r.Name == "logits").AsTensor<float>();
                int last = logits.Dimensions[1] - 1;
                var next = new float[logits.Dimensions[2]];
                for (int id = 0; id < next.Length; id++)
                {
                    next[id] = logits[0, last, id];
                }

                return next;
            },
            Pad,
            Eos,
            Pad,
            MaxTokens);
        return this._vocabulary.Text(ids);
    }
}
