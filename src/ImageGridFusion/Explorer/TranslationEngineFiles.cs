namespace ImageGridFusion.Explorer;

/// <summary>
/// The translation engine, never shipped: Opus-MT fr-en (Helsinki-NLP, MarianMT, CC-BY 4.0) — its encoder and its
/// decoder, quantized, its source SentencePiece model and its vocabulary — installed from the Component updates window
/// into <see cref="FolderName"/> next to the exe, each file from a pinned URL and checked against its SHA-256
/// (<see cref="Components.ComponentRegistry"/>). It runs on ONNX Runtime's native DLL, the OCR engine's
/// (<see cref="OcrEngineFiles"/>). See workfiles/20261117-french-explorer-search.md § Translation Engine.
/// </summary>
internal static class TranslationEngineFiles
{
    /// <summary>The models' folder next to the exe.</summary>
    public const string FolderName = "translation-engine";

    public const string Encoder = "opus-mt-fr-en_encoder_quantized.onnx";
    public const string Decoder = "opus-mt-fr-en_decoder_quantized.onnx";
    public const string SourceModel = "opus-mt-fr-en_source.spm";
    public const string Vocabulary = "opus-mt-fr-en_vocab.json";

    // Opus-MT fr-en is CC-BY 4.0 (Helsinki-NLP/opus-mt-fr-en); its ONNX export is Xenova's, pinned to a revision.
    private const string Revision = "https://huggingface.co/Xenova/opus-mt-fr-en/resolve/6b166a182780e118c997879d0ad5be4b53671644/";

    public static readonly EngineFile[] Files =
    [
        new(Encoder, Revision + "onnx/encoder_model_quantized.onnx", "e727cb26ac6bf816394c49671af69c9ae5798868fed1e40849872415dffc1772", 50_090_398),
        new(Decoder, Revision + "onnx/decoder_model_quantized.onnx", "8c5a0c5d113a1c4c5ae46e014aacf770f3bff2109fe8b74ead6aae5c5f408ffc", 57_010_810),
        new(SourceModel, Revision + "source.spm", "78d0e717c77053f1c4b856d8661d9cb87c64f083a35418c087b9146300e4f585", 802_397),
        new(Vocabulary, Revision + "vocab.json", "f2ba9c69ae20f96b8bd821239a9152be422394f980350b77907cffc183db5f2d", 1_458_196),
    ];

    /// <summary>The models' folder: <c>translation-engine\</c> next to the exe.</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, FolderName);

    /// <summary>Whether a query can be translated: Opus-MT's files there, and ONNX Runtime.</summary>
    public static bool IsAvailable => DirectEngineDownload.AllPresent(Folder, Files) && OcrEngineFiles.HasRuntime;

    public static string PathOf(string name) => Path.Combine(Folder, name);
}
