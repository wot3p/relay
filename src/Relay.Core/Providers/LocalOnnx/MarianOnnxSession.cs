using System.Runtime;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Relay.Core.Providers.LocalOnnx;

/// <summary>
/// High-speed ONNX Runtime inference session for quantized Helsinki-NLP / Xenova MarianMT models.
/// Supports:
///   1) Straight-line fused KV-Cache (decoder_model_quantized + decoder_with_past_model_quantized) — fastest!
///   2) Merged single-file KV-Cache (decoder_model_merged_quantized) — lowest disk/RAM.
///   3) Legacy non-cached decoder fallback.
/// </summary>
public sealed class MarianOnnxSession : IDisposable
{
    private static readonly Regex SentenceSplitRegex = new(
        @"(?<=[.!?…])\s+",
        RegexOptions.Compiled);

    private readonly InferenceSession _encoder;
    private readonly InferenceSession _decoder;
    private readonly InferenceSession? _decoderWithPast;
    private readonly SentencePieceTokenizer _sourceTokenizer;
    private readonly SentencePieceTokenizer _targetTokenizer;
    private readonly int _decoderStartTokenId;
    private readonly int _eosTokenId;
    private readonly int _padTokenId;
    private readonly int _numHeads;
    private readonly int _headDim;
    private readonly HashSet<int> _badTokenIds;
    private readonly bool _decoderNeedsEncoderMask;
    private readonly bool _pastNeedsEncoderMask;
    private readonly bool _supportsMergedKvCache;
    private readonly string[] _decoderPastNames;
    private readonly string[] _encoderPastNames;
    private readonly SemaphoreSlim _inferLock = new(1, 1);

    public string PairId { get; }
    public bool UsesKvCache => _decoderWithPast != null || _supportsMergedKvCache;
    public DateTime LastUsedUtc { get; private set; } = DateTime.UtcNow;

    private MarianOnnxSession(
        string pairId,
        InferenceSession encoder,
        InferenceSession decoder,
        InferenceSession? decoderWithPast,
        SentencePieceTokenizer sourceTokenizer,
        SentencePieceTokenizer targetTokenizer,
        int decoderStartTokenId,
        int eosTokenId,
        int padTokenId,
        int numHeads,
        int headDim,
        HashSet<int> badTokenIds)
    {
        PairId = pairId;
        _encoder = encoder;
        _decoder = decoder;
        _decoderWithPast = decoderWithPast;
        _sourceTokenizer = sourceTokenizer;
        _targetTokenizer = targetTokenizer;
        _decoderStartTokenId = decoderStartTokenId;
        _eosTokenId = eosTokenId;
        _padTokenId = padTokenId;
        _numHeads = numHeads;
        _headDim = headDim;
        _badTokenIds = badTokenIds;

        _decoderNeedsEncoderMask = decoder.InputMetadata.ContainsKey("encoder_attention_mask");
        _pastNeedsEncoderMask = decoderWithPast?.InputMetadata.ContainsKey("encoder_attention_mask") ?? false;
        _supportsMergedKvCache = decoderWithPast == null && decoder.InputMetadata.ContainsKey("use_cache_branch");

        var kvSource = decoderWithPast ?? decoder;
        _decoderPastNames = kvSource.InputMetadata.Keys
            .Where(k => k.StartsWith("past_key_values.", StringComparison.Ordinal) && k.Contains(".decoder.", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();

        _encoderPastNames = kvSource.InputMetadata.Keys
            .Where(k => k.StartsWith("past_key_values.", StringComparison.Ordinal) && k.Contains(".encoder.", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();
    }

    public static MarianOnnxSession Load(string pairId, string modelDirectory)
    {
        var (decoderStartId, eosId, padId, numHeads, headDim, badWords) = ReadModelConfig(modelDirectory);
        var vocabPath = Path.Combine(modelDirectory, "vocab.json");
        var sourceSpm = Path.Combine(modelDirectory, "source.spm");
        var targetSpm = Path.Combine(modelDirectory, "target.spm");

        var sourceTok = SentencePieceTokenizer.Load(sourceSpm, vocabPath, eosId, padId);
        var targetTok = SentencePieceTokenizer.Load(targetSpm, vocabPath, eosId, padId);

        if (decoderStartId < 0) decoderStartId = sourceTok.PadTokenId;
        if (eosId < 0) eosId = sourceTok.EosTokenId;
        if (padId < 0) padId = sourceTok.PadTokenId;

        var onnxDir = Path.Combine(modelDirectory, "onnx");
        var encoderPath = Path.Combine(onnxDir, "encoder_model_quantized.onnx");
        var baseDecoderPath = Path.Combine(onnxDir, "decoder_model_quantized.onnx");
        var pastDecoderPath = Path.Combine(onnxDir, "decoder_with_past_model_quantized.onnx");
        var mergedDecoderPath = Path.Combine(onnxDir, "decoder_model_merged_quantized.onnx");

        var opts = CreateSessionOptions();
        InferenceSession? encoder = null;
        InferenceSession? decoder = null;
        InferenceSession? decoderWithPast = null;
        try
        {
            encoder = new InferenceSession(encoderPath, opts);

            if (File.Exists(baseDecoderPath) && File.Exists(pastDecoderPath))
            {
                // Straight-line fused graphs with zero ONNX If control-flow overhead
                decoder = LoadOptimizedDecoder(baseDecoderPath, opts);
                decoderWithPast = LoadOptimizedDecoder(pastDecoderPath, opts);
            }
            else if (File.Exists(mergedDecoderPath))
            {
                decoder = LoadOptimizedDecoder(mergedDecoderPath, opts);
            }
            else
            {
                decoder = LoadOptimizedDecoder(baseDecoderPath, opts);
            }

            var metaSource = decoderWithPast ?? decoder;
            foreach (var (name, meta) in metaSource.InputMetadata)
            {
                if (name.StartsWith("past_key_values.", StringComparison.Ordinal) && meta.Dimensions.Length == 4)
                {
                    if (meta.Dimensions[1] > 0) numHeads = meta.Dimensions[1];
                    if (meta.Dimensions[3] > 0) headDim = meta.Dimensions[3];
                    break;
                }
            }

            return new MarianOnnxSession(
                pairId, encoder, decoder, decoderWithPast, sourceTok, targetTok,
                decoderStartId, eosId, padId, numHeads, headDim, badWords);
        }
        catch
        {
            encoder?.Dispose();
            decoder?.Dispose();
            decoderWithPast?.Dispose();
            throw;
        }
        finally
        {
            opts.Dispose();
        }
    }

    public async Task<string> TranslateAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        await _inferLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            LastUsedUtc = DateTime.UtcNow;
            return await Task.Run(() => TranslateInternal(text, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            _inferLock.Release();
        }
    }

    private string TranslateInternal(string text, CancellationToken ct)
    {
        var lines = text.Split('\n');
        var translatedLines = new string[lines.Length];

        for (int i = 0; i < lines.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                translatedLines[i] = string.Empty;
                continue;
            }

            var sentences = SentenceSplitRegex.Split(line);
            if (sentences.Length == 1)
            {
                translatedLines[i] = TranslateSegment(line, ct);
            }
            else
            {
                var translatedSentences = new List<string>(sentences.Length);
                foreach (var s in sentences)
                {
                    ct.ThrowIfCancellationRequested();
                    var trimmed = s.Trim();
                    if (string.IsNullOrEmpty(trimmed)) continue;
                    translatedSentences.Add(TranslateSegment(trimmed, ct));
                }
                translatedLines[i] = string.Join(" ", translatedSentences);
            }
        }

        return string.Join(text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n", translatedLines);
    }

    private string TranslateSegment(string segment, CancellationToken ct)
    {
        var inputIds = _sourceTokenizer.Encode(segment, appendEos: true, maxTokens: 384);
        if (inputIds.Length == 0)
            return string.Empty;

        var seqLen = inputIds.Length;
        var inputTensor = new DenseTensor<long>(inputIds, [1, seqLen]);
        var attentionMask = new DenseTensor<long>(Enumerable.Repeat(1L, seqLen).ToArray(), [1, seqLen]);

        var encoderInputs = new List<NamedOnnxValue>(2)
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputTensor),
            NamedOnnxValue.CreateFromTensor("attention_mask", attentionMask)
        };

        using var runOptions = new RunOptions();
        runOptions.AddRunConfigEntry("memory.enable_memory_arena_shrinkage", "cpu:0");

        using var encoderOutputs = _encoder.Run(encoderInputs, _encoder.OutputNames, runOptions);
        var encoderHiddenStates = CloneTensor(encoderOutputs.First().AsTensor<float>());
        var maxNewTokens = Math.Clamp(seqLen * 3 + 20, 28, 224);

        if (_decoderWithPast != null)
            return DecodeWithSplitKvCache(encoderHiddenStates, attentionMask, maxNewTokens, runOptions, ct);

        if (_supportsMergedKvCache)
            return DecodeWithMergedKvCache(encoderHiddenStates, attentionMask, maxNewTokens, runOptions, ct);

        return DecodeLegacy(encoderHiddenStates, attentionMask, maxNewTokens, ct);
    }

    private string DecodeWithSplitKvCache(
        DenseTensor<float> encoderHiddenStates,
        DenseTensor<long> attentionMask,
        int maxNewTokens,
        RunOptions shrinkOptions,
        CancellationToken ct)
    {
        var generated = new List<long>(maxNewTokens) { _decoderStartTokenId };
        var decoderPast = new Dictionary<string, DenseTensor<float>>(_decoderPastNames.Length, StringComparer.Ordinal);
        var encoderPast = new Dictionary<string, DenseTensor<float>>(_encoderPastNames.Length, StringComparer.Ordinal);

        // Step 0: base decoder builds initial KV cache + constant encoder cross-attention cache
        {
            var startTensor = new DenseTensor<long>(new[] { (long)_decoderStartTokenId }, new[] { 1, 1 });
            var step0Inputs = new List<NamedOnnxValue>(3)
            {
                NamedOnnxValue.CreateFromTensor("input_ids", startTensor),
                NamedOnnxValue.CreateFromTensor("encoder_hidden_states", encoderHiddenStates)
            };
            if (_decoderNeedsEncoderMask)
                step0Inputs.Add(NamedOnnxValue.CreateFromTensor("encoder_attention_mask", attentionMask));

            using var step0Outputs = _decoder.Run(step0Inputs);
            Tensor<float>? logits = null;
            foreach (var output in step0Outputs)
            {
                if (output.Name == "logits")
                    logits = output.AsTensor<float>();
                else if (output.Name.StartsWith("present.", StringComparison.Ordinal))
                {
                    var pastName = "past_key_values." + output.Name["present.".Length..];
                    if (output.Name.Contains(".decoder.", StringComparison.Ordinal))
                        decoderPast[pastName] = CloneTensor(output.AsTensor<float>());
                    else if (output.Name.Contains(".encoder.", StringComparison.Ordinal))
                        encoderPast[pastName] = CloneTensor(output.AsTensor<float>());
                }
            }

            if (logits == null) return string.Empty;
            var firstToken = SelectNextToken(logits, generated, lastPos: 0);
            if (firstToken == _eosTokenId) return string.Empty;
            generated.Add(firstToken);
        }

        // Pre-bind constant encoder KV values once for all remaining steps!
        var constantInputs = new List<NamedOnnxValue>(1 + _encoderPastNames.Length);
        if (_pastNeedsEncoderMask)
            constantInputs.Add(NamedOnnxValue.CreateFromTensor("encoder_attention_mask", attentionMask));
        foreach (var name in _encoderPastNames)
            constantInputs.Add(NamedOnnxValue.CreateFromTensor(name, encoderPast[name]));

        var tokenBuf = new long[1];
        var tokenTensor = new DenseTensor<long>(tokenBuf, new[] { 1, 1 });
        var tokenInput = NamedOnnxValue.CreateFromTensor("input_ids", tokenTensor);

        // Steps 1..N: ultra-fast straight-line fused decoder_with_past
        for (int step = 1; step < maxNewTokens; step++)
        {
            ct.ThrowIfCancellationRequested();

            tokenBuf[0] = generated[^1];
            var inputs = new List<NamedOnnxValue>(1 + constantInputs.Count + _decoderPastNames.Length) { tokenInput };
            inputs.AddRange(constantInputs);
            foreach (var name in _decoderPastNames)
                inputs.Add(NamedOnnxValue.CreateFromTensor(name, decoderPast[name]));

            using var outputs = step % 6 == 5
                ? _decoderWithPast!.Run(inputs, _decoderWithPast.OutputNames, shrinkOptions)
                : _decoderWithPast!.Run(inputs);
            Tensor<float>? logits = null;
            foreach (var output in outputs)
            {
                if (output.Name == "logits")
                    logits = output.AsTensor<float>();
                else if (output.Name.StartsWith("present.", StringComparison.Ordinal) &&
                         output.Name.Contains(".decoder.", StringComparison.Ordinal))
                {
                    var pastName = "past_key_values." + output.Name["present.".Length..];
                    decoderPast[pastName] = CloneTensor(output.AsTensor<float>());
                }
            }

            if (logits == null) break;
            var bestToken = SelectNextToken(logits, generated, lastPos: 0);
            if (bestToken == _eosTokenId) break;
            generated.Add(bestToken);
        }

        var outputTokens = generated.Count > 1 ? generated.GetRange(1, generated.Count - 1) : new List<long>();
        return _targetTokenizer.Decode(outputTokens);
    }

    private string DecodeWithMergedKvCache(
        DenseTensor<float> encoderHiddenStates,
        DenseTensor<long> attentionMask,
        int maxNewTokens,
        RunOptions shrinkOptions,
        CancellationToken ct)
    {
        var generated = new List<long>(maxNewTokens) { _decoderStartTokenId };
        var emptyPast = new DenseTensor<float>(Array.Empty<float>(), [1, _numHeads, 0, _headDim]);
        var useCacheFalse = new DenseTensor<bool>(new[] { false }, new[] { 1 });
        var useCacheTrue = new DenseTensor<bool>(new[] { true }, new[] { 1 });

        var decoderPast = new Dictionary<string, DenseTensor<float>>(_decoderPastNames.Length, StringComparer.Ordinal);
        var encoderPast = new Dictionary<string, DenseTensor<float>>(_encoderPastNames.Length, StringComparer.Ordinal);

        var tokenBuf = new long[1];
        var tokenTensor = new DenseTensor<long>(tokenBuf, new[] { 1, 1 });
        var tokenInput = NamedOnnxValue.CreateFromTensor("input_ids", tokenTensor);
        var encoderHiddenInput = NamedOnnxValue.CreateFromTensor("encoder_hidden_states", encoderHiddenStates);
        var useCacheFalseInput = NamedOnnxValue.CreateFromTensor("use_cache_branch", useCacheFalse);
        var useCacheTrueInput = NamedOnnxValue.CreateFromTensor("use_cache_branch", useCacheTrue);
        var encoderMaskInput = _decoderNeedsEncoderMask
            ? NamedOnnxValue.CreateFromTensor("encoder_attention_mask", attentionMask)
            : null;
        List<NamedOnnxValue>? cachedStep1PlusPrefix = null;

        for (int step = 0; step < maxNewTokens; step++)
        {
            ct.ThrowIfCancellationRequested();

            tokenBuf[0] = generated[^1];
            var inputs = new List<NamedOnnxValue>(4 + _decoderPastNames.Length + _encoderPastNames.Length)
            {
                tokenInput
            };

            if (step == 0)
            {
                inputs.Add(encoderHiddenInput);
                inputs.Add(useCacheFalseInput);
                if (encoderMaskInput != null) inputs.Add(encoderMaskInput);
                foreach (var name in _decoderPastNames)
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, emptyPast));
                foreach (var name in _encoderPastNames)
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, emptyPast));
            }
            else
            {
                if (cachedStep1PlusPrefix == null)
                {
                    cachedStep1PlusPrefix = new List<NamedOnnxValue>(3 + _encoderPastNames.Length)
                    {
                        encoderHiddenInput,
                        useCacheTrueInput
                    };
                    if (encoderMaskInput != null) cachedStep1PlusPrefix.Add(encoderMaskInput);
                    foreach (var name in _encoderPastNames)
                        cachedStep1PlusPrefix.Add(NamedOnnxValue.CreateFromTensor(name, encoderPast[name]));
                }

                inputs.AddRange(cachedStep1PlusPrefix);
                foreach (var name in _decoderPastNames)
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, decoderPast[name]));
            }

            // Shrink CPU memory arena after step 0 (prefill) and periodically so decoder RAM never balloons
            using var outputs = (step == 0 || step % 6 == 5)
                ? _decoder.Run(inputs, _decoder.OutputNames, shrinkOptions)
                : _decoder.Run(inputs);
            Tensor<float>? logits = null;
            foreach (var output in outputs)
            {
                if (output.Name == "logits")
                    logits = output.AsTensor<float>();
                else if (output.Name.StartsWith("present.", StringComparison.Ordinal))
                {
                    var pastName = "past_key_values." + output.Name["present.".Length..];
                    if (output.Name.Contains(".decoder.", StringComparison.Ordinal))
                        decoderPast[pastName] = CloneTensor(output.AsTensor<float>());
                    else if (step == 0 && output.Name.Contains(".encoder.", StringComparison.Ordinal))
                        encoderPast[pastName] = CloneTensor(output.AsTensor<float>());
                }
            }

            if (logits == null) break;
            var bestToken = SelectNextToken(logits, generated, lastPos: 0);
            if (bestToken == _eosTokenId) break;
            generated.Add(bestToken);
        }

        var outputTokens = generated.Count > 1 ? generated.GetRange(1, generated.Count - 1) : new List<long>();
        return _targetTokenizer.Decode(outputTokens);
    }

    private string DecodeLegacy(
        DenseTensor<float> encoderHiddenStates,
        DenseTensor<long> attentionMask,
        int maxNewTokens,
        CancellationToken ct)
    {
        var generated = new List<long>(maxNewTokens) { _decoderStartTokenId };

        for (int step = 0; step < maxNewTokens; step++)
        {
            ct.ThrowIfCancellationRequested();

            var decIdsTensor = new DenseTensor<long>(generated.ToArray(), [1, generated.Count]);
            var decoderInputs = new List<NamedOnnxValue>(3)
            {
                NamedOnnxValue.CreateFromTensor("input_ids", decIdsTensor),
                NamedOnnxValue.CreateFromTensor("encoder_hidden_states", encoderHiddenStates)
            };

            if (_decoderNeedsEncoderMask)
                decoderInputs.Add(NamedOnnxValue.CreateFromTensor("encoder_attention_mask", attentionMask));

            using var decoderOutputs = _decoder.Run(decoderInputs);
            var logits = decoderOutputs.First().AsTensor<float>();

            var bestToken = SelectNextToken(logits, generated, lastPos: generated.Count - 1);
            if (bestToken == _eosTokenId) break;
            generated.Add(bestToken);
        }

        var outputTokens = generated.Count > 1 ? generated.GetRange(1, generated.Count - 1) : new List<long>();
        return _targetTokenizer.Decode(outputTokens);
    }

    private int SelectNextToken(Tensor<float> logits, List<long> generated, int lastPos)
    {
        var vocabSize = logits.Dimensions[2];
        var blockedForLoop = FindTrigramBlockedTokens(generated);
        int bestToken = _eosTokenId;
        float bestScore = float.NegativeInfinity;

        if (logits is DenseTensor<float> dense)
        {
            var span = dense.Buffer.Span;
            var rowOffset = lastPos * vocabSize;
            for (int v = 0; v < vocabSize; v++)
            {
                var score = span[rowOffset + v];
                if (score <= bestScore) continue;
                if (v == _padTokenId || _badTokenIds.Contains(v)) continue;
                if (blockedForLoop != null && blockedForLoop.Contains(v)) continue;

                bestScore = score;
                bestToken = v;
            }
            return bestToken;
        }

        for (int v = 0; v < vocabSize; v++)
        {
            var score = logits[0, lastPos, v];
            if (score <= bestScore) continue;
            if (v == _padTokenId || _badTokenIds.Contains(v)) continue;
            if (blockedForLoop != null && blockedForLoop.Contains(v)) continue;

            bestScore = score;
            bestToken = v;
        }
        return bestToken;
    }

    private static DenseTensor<float> CloneTensor(Tensor<float> src)
    {
        var dims = src.Dimensions.ToArray();
        if (src is DenseTensor<float> dense)
        {
            var copy = new float[dense.Buffer.Length];
            dense.Buffer.Span.CopyTo(copy);
            return new DenseTensor<float>(copy, dims);
        }
        return new DenseTensor<float>(src.ToArray(), dims);
    }

    private static HashSet<int>? FindTrigramBlockedTokens(List<long> tokens)
    {
        if (tokens.Count < 4) return null;
        var prev2 = tokens[^2];
        var prev1 = tokens[^1];
        HashSet<int>? blocked = null;

        for (int i = 1; i <= tokens.Count - 3; i++)
        {
            if (tokens[i] == prev2 && tokens[i + 1] == prev1)
            {
                blocked ??= new HashSet<int>();
                blocked.Add((int)tokens[i + 2]);
            }
        }
        return blocked;
    }

    private static InferenceSession LoadOptimizedDecoder(string decoderPath, SessionOptions opts)
    {
        var session = TryLoadOptimizedInIsolatedFrame(decoderPath, opts);
        if (session != null)
        {
            // Isolated frame ensures the 87 MB temporary rewrite buffers are unreachable and collected cleanly
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            return session;
        }
        return new InferenceSession(decoderPath, opts);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static InferenceSession? TryLoadOptimizedInIsolatedFrame(string decoderPath, SessionOptions opts)
    {
        string? tempPath = null;
        try
        {
            if (!OnnxLmHeadOptimizer.TryOptimizeDecoder(decoderPath, out var optimizedBytes))
                return null;

            // Load from a short-lived temp file so ONNX Runtime streams directly without pinning an extra 87 MB byte[] copy
            tempPath = Path.Combine(Path.GetTempPath(), $"relay-opt-{Guid.NewGuid():N}.onnx");
            File.WriteAllBytes(tempPath, optimizedBytes);
            optimizedBytes = Array.Empty<byte>();
            return new InferenceSession(tempPath, opts);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (tempPath != null)
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static SessionOptions CreateSessionOptions()
    {
        // Optimal thread count (ProcessorCount / 2, capped at 4) avoids cross-core barrier overhead
        // while still saturating AVX2/VNNI pipelines for the 62k-vocab projection layer.
        var opts = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            EnableMemoryPattern = true,
            EnableCpuMemArena = true,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4),
            InterOpNumThreads = 1
        };
        opts.AddSessionConfigEntry("session.set_denormal_as_zero", "1");
        return opts;
    }

    private static (int DecoderStartId, int EosId, int PadId, int NumHeads, int HeadDim, HashSet<int> BadWords)
        ReadModelConfig(string dir)
    {
        int decoderStart = -1;
        int eos = -1;
        int pad = -1;
        int dModel = 512;
        int numHeads = 8;
        var bad = new HashSet<int>();

        foreach (var fileName in new[] { "config.json", "generation_config.json" })
        {
            var path = Path.Combine(dir, fileName);
            if (!File.Exists(path)) continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                if (root.TryGetProperty("decoder_start_token_id", out var ds) && ds.TryGetInt32(out var dsv))
                    decoderStart = dsv;
                if (root.TryGetProperty("eos_token_id", out var eo) && eo.TryGetInt32(out var eov))
                    eos = eov;
                if (root.TryGetProperty("pad_token_id", out var pa) && pa.TryGetInt32(out var pav))
                    pad = pav;
                if (root.TryGetProperty("d_model", out var dm) && dm.TryGetInt32(out var dmv) && dmv > 0)
                    dModel = dmv;
                if (root.TryGetProperty("decoder_attention_heads", out var dh) && dh.TryGetInt32(out var dhv) && dhv > 0)
                    numHeads = dhv;
                if (root.TryGetProperty("bad_words_ids", out var bw) && bw.ValueKind == JsonValueKind.Array)
                {
                    foreach (var group in bw.EnumerateArray())
                    {
                        if (group.ValueKind == JsonValueKind.Array && group.GetArrayLength() == 1 &&
                            group[0].TryGetInt32(out var badId))
                        {
                            bad.Add(badId);
                        }
                    }
                }
            }
            catch { }
        }

        var headDim = Math.Max(16, dModel / Math.Max(1, numHeads));
        return (decoderStart, eos, pad, numHeads, headDim, bad);
    }

    public void Dispose()
    {
        _encoder.Dispose();
        _decoder.Dispose();
        _decoderWithPast?.Dispose();
        _inferLock.Dispose();
    }
}
