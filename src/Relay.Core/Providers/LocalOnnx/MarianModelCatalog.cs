namespace Relay.Core.Providers.LocalOnnx;

public sealed record MarianModelSpec(
    string PairId,
    string SourceCode,
    string TargetCode,
    string HuggingFaceRepo,
    int EstimatedSizeMb,
    string DisplayName)
{
    public IReadOnlyList<string> RequiredFiles { get; } =
    [
        "config.json",
        "generation_config.json",
        "vocab.json",
        "source.spm",
        "target.spm",
        "onnx/encoder_model_quantized.onnx",
        "onnx/decoder_model_merged_quantized.onnx"
    ];

    public string BuildDownloadUrl(string relativeFile) =>
        $"https://huggingface.co/{HuggingFaceRepo}/resolve/main/{relativeFile}";
}

public sealed record MarianTranslationPlan(
    IReadOnlyList<MarianModelSpec> Steps,
    bool UsesEnglishPivot);

public static class MarianModelCatalog
{
    /// <summary>
    /// All HuggingFace Xenova/opus-mt-* ONNX repositories verified to host quantized encoder/decoder ONNX graphs.
    /// </summary>
    public static readonly IReadOnlyList<MarianModelSpec> All =
    [
        new("ru-en", "ru", "en", "Xenova/opus-mt-ru-en", 110, "Russian → English"),
        new("en-ru", "en", "ru", "Xenova/opus-mt-en-ru", 110, "English → Russian"),
        new("ru-uk", "ru", "uk", "Xenova/opus-mt-ru-uk", 110, "Russian → Ukrainian"),
        new("uk-ru", "uk", "ru", "Xenova/opus-mt-uk-ru", 110, "Ukrainian → Russian"),
        new("uk-en", "uk", "en", "Xenova/opus-mt-uk-en", 105, "Ukrainian → English"),
        new("en-uk", "en", "uk", "Xenova/opus-mt-en-uk", 105, "English → Ukrainian"),
        new("pl-en", "pl", "en", "Xenova/opus-mt-pl-en", 102, "Polish → English"),
        new("de-en", "de", "en", "Xenova/opus-mt-de-en", 102, "German → English"),
        new("en-de", "en", "de", "Xenova/opus-mt-en-de", 102, "English → German"),
        new("fr-en", "fr", "en", "Xenova/opus-mt-fr-en", 102, "French → English"),
        new("en-fr", "en", "fr", "Xenova/opus-mt-en-fr", 102, "English → French"),
        new("es-en", "es", "en", "Xenova/opus-mt-es-en", 102, "Spanish → English"),
        new("en-es", "en", "es", "Xenova/opus-mt-en-es", 102, "English → Spanish"),
        new("ja-en", "ja", "en", "Xenova/opus-mt-ja-en", 102, "Japanese → English"),
        new("en-ja", "en", "ja", "Xenova/opus-mt-en-jap", 102, "English → Japanese"),
        new("ko-en", "ko", "en", "Xenova/opus-mt-ko-en", 102, "Korean → English"),
        new("it-en", "it", "en", "Xenova/opus-mt-it-en", 102, "Italian → English"),
        new("en-it", "en", "it", "Xenova/opus-mt-en-it", 102, "English → Italian"),
        new("nl-en", "nl", "en", "Xenova/opus-mt-nl-en", 102, "Dutch → English"),
        new("en-nl", "en", "nl", "Xenova/opus-mt-en-nl", 102, "English → Dutch"),
        new("cs-en", "cs", "en", "Xenova/opus-mt-cs-en", 102, "Czech → English"),
        new("en-cs", "en", "cs", "Xenova/opus-mt-en-cs", 102, "English → Czech"),
        new("zh-en", "zh", "en", "Xenova/opus-mt-zh-en", 108, "Chinese → English"),
        new("en-zh", "en", "zh", "Xenova/opus-mt-en-zh", 108, "English → Chinese")
    ];

    public static MarianModelSpec? FindDirect(string sourceCode, string targetCode) =>
        All.FirstOrDefault(m =>
            m.SourceCode.Equals(sourceCode, StringComparison.OrdinalIgnoreCase) &&
            m.TargetCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase));

    public static MarianModelSpec? FindByPairId(string pairId) =>
        All.FirstOrDefault(m => m.PairId.Equals(pairId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolves either a direct model (e.g. ru->en) or a two-hop English pivot (e.g. ru->en + en->de).
    /// </summary>
    public static MarianTranslationPlan? ResolvePlan(string sourceCode, string targetCode)
    {
        if (sourceCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase))
            return null;

        var direct = FindDirect(sourceCode, targetCode);
        if (direct != null)
            return new MarianTranslationPlan([direct], UsesEnglishPivot: false);

        if (!sourceCode.Equals("en", StringComparison.OrdinalIgnoreCase) &&
            !targetCode.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            var toEn = FindDirect(sourceCode, "en");
            var fromEn = FindDirect("en", targetCode);
            if (toEn != null && fromEn != null)
                return new MarianTranslationPlan([toEn, fromEn], UsesEnglishPivot: true);
        }

        return null;
    }
}
