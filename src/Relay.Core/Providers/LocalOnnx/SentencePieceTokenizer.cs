using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Relay.Core.Providers.LocalOnnx;

/// <summary>
/// Pure C# SentencePiece (.spm) + MarianMT vocab.json tokenizer and detokenizer.
/// Parses the SentencePiece ModelProto protobuf directly and supports both Unigram (Viterbi DP)
/// and BPE segmentation modes without native SentencePiece DLL dependencies.
/// </summary>
public sealed class SentencePieceTokenizer
{
    private const char Metaspace = '\u2581'; // '▁'

    private readonly Dictionary<string, float> _pieceScores;
    private readonly Dictionary<string, int> _vocabToId;
    private readonly Dictionary<int, string> _idToVocab;
    private readonly int _maxPieceLength;
    private readonly int _modelType; // 1 = UNIGRAM, 2 = BPE
    private readonly bool _addDummyPrefix;
    private readonly bool _removeExtraWhitespaces;
    private readonly float _unknownPenalty;

    public int EosTokenId { get; }
    public int PadTokenId { get; }
    public int UnkTokenId { get; }

    private SentencePieceTokenizer(
        Dictionary<string, float> pieceScores,
        Dictionary<string, int> vocabToId,
        Dictionary<int, string> idToVocab,
        int maxPieceLength,
        int modelType,
        bool addDummyPrefix,
        bool removeExtraWhitespaces,
        int eosTokenId,
        int padTokenId,
        int unkTokenId)
    {
        _pieceScores = pieceScores;
        _vocabToId = vocabToId;
        _idToVocab = idToVocab;
        _maxPieceLength = maxPieceLength;
        _modelType = modelType;
        _addDummyPrefix = addDummyPrefix;
        _removeExtraWhitespaces = removeExtraWhitespaces;
        EosTokenId = eosTokenId;
        PadTokenId = padTokenId;
        UnkTokenId = unkTokenId;

        var minScore = pieceScores.Count > 0 ? pieceScores.Values.Min() : -10f;
        _unknownPenalty = minScore - 10.0f;
    }

    public static SentencePieceTokenizer Load(
        string spmModelPath,
        string vocabJsonPath,
        int eosTokenId = 0,
        int padTokenId = 58100,
        int unkTokenId = 1)
    {
        var spmBytes = File.ReadAllBytes(spmModelPath);
        var (pieces, modelType, addDummyPrefix, removeExtraWhitespaces) = ParseModelProto(spmBytes);

        var vocabJson = File.ReadAllText(vocabJsonPath, Encoding.UTF8);
        var vocabToId = JsonSerializer.Deserialize<Dictionary<string, int>>(vocabJson)
                        ?? throw new InvalidDataException($"Invalid vocab.json at {vocabJsonPath}");

        var idToVocab = new Dictionary<int, string>(vocabToId.Count);
        foreach (var (token, id) in vocabToId)
            idToVocab[id] = token;

        if (vocabToId.TryGetValue("</s>", out var foundEos)) eosTokenId = foundEos;
        if (vocabToId.TryGetValue("<pad>", out var foundPad)) padTokenId = foundPad;
        if (vocabToId.TryGetValue("<unk>", out var foundUnk)) unkTokenId = foundUnk;

        var maxLen = 1;
        foreach (var k in pieces.Keys)
        {
            if (k.Length > maxLen) maxLen = k.Length;
        }

        return new SentencePieceTokenizer(
            pieces,
            vocabToId,
            idToVocab,
            maxLen,
            modelType,
            addDummyPrefix,
            removeExtraWhitespaces,
            eosTokenId,
            padTokenId,
            unkTokenId);
    }

    public long[] Encode(string text, bool appendEos = true, int maxTokens = 512)
    {
        if (string.IsNullOrEmpty(text))
            return appendEos ? [EosTokenId] : [];

        var normalized = Normalize(text);
        if (string.IsNullOrEmpty(normalized))
            return appendEos ? [EosTokenId] : [];

        var pieces = _modelType == 2
            ? SegmentBpe(normalized)
            : SegmentUnigramViterbi(normalized);

        var ids = new List<long>(Math.Min(pieces.Count + 1, maxTokens));
        var limit = appendEos ? maxTokens - 1 : maxTokens;

        foreach (var piece in pieces)
        {
            if (ids.Count >= limit) break;
            if (_vocabToId.TryGetValue(piece, out var id))
                ids.Add(id);
            else
                ids.Add(UnkTokenId);
        }

        if (appendEos)
            ids.Add(EosTokenId);

        return ids.ToArray();
    }

    public string Decode(IReadOnlyList<long> tokenIds)
    {
        if (tokenIds.Count == 0)
            return string.Empty;

        var sb = new StringBuilder(tokenIds.Count * 4);
        foreach (var id in tokenIds)
        {
            var intId = (int)id;
            if (intId == PadTokenId || intId == EosTokenId)
                continue;

            if (!_idToVocab.TryGetValue(intId, out var piece))
                continue;

            if (piece is "<pad>" or "</s>" or "<s>" or "<unk>")
                continue;

            sb.Append(piece);
        }

        var raw = sb.ToString().Replace(Metaspace, ' ');
        return CleanupDecodedSpacing(raw);
    }

    private string Normalize(string input)
    {
        var normalized = input.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(normalized.Length + 4);

        if (_addDummyPrefix)
            sb.Append(Metaspace);

        var prevWasSpace = _addDummyPrefix;
        foreach (var ch in normalized)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (_removeExtraWhitespaces && prevWasSpace)
                    continue;
                sb.Append(Metaspace);
                prevWasSpace = true;
            }
            else
            {
                sb.Append(ch);
                prevWasSpace = false;
            }
        }

        if (_removeExtraWhitespaces && sb.Length > 1 && sb[^1] == Metaspace)
            sb.Length -= 1;

        return sb.ToString();
    }

    private List<string> SegmentUnigramViterbi(string text)
    {
        var n = text.Length;
        var bestScore = new float[n + 1];
        var backPtr = new int[n + 1];
        Array.Fill(bestScore, float.NegativeInfinity);
        bestScore[0] = 0f;

        for (int i = 0; i < n; i++)
        {
            if (float.IsNegativeInfinity(bestScore[i]))
                continue;

            var maxEnd = Math.Min(n, i + _maxPieceLength);
            var matchedAny = false;

            for (int end = i + 1; end <= maxEnd; end++)
            {
                var sub = text[i..end];
                if (_pieceScores.TryGetValue(sub, out var score))
                {
                    var candidate = bestScore[i] + score;
                    if (candidate > bestScore[end])
                    {
                        bestScore[end] = candidate;
                        backPtr[end] = i;
                    }
                    matchedAny = true;
                }
            }

            if (!matchedAny)
            {
                // Single UTF-16 char (or surrogate pair) unknown fallback
                var step = char.IsHighSurrogate(text[i]) && i + 1 < n ? 2 : 1;
                var candidate = bestScore[i] + _unknownPenalty;
                if (candidate > bestScore[i + step])
                {
                    bestScore[i + step] = candidate;
                    backPtr[i + step] = i;
                }
            }
        }

        var result = new List<string>();
        var pos = n;
        while (pos > 0)
        {
            var prev = backPtr[pos];
            result.Add(text[prev..pos]);
            pos = prev;
        }
        result.Reverse();
        return result;
    }

    private List<string> SegmentBpe(string text)
    {
        var symbols = new List<string>(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length)
            {
                symbols.Add(text.Substring(i, 2));
                i++;
            }
            else
            {
                symbols.Add(text[i].ToString());
            }
        }

        while (symbols.Count > 1)
        {
            var bestIdx = -1;
            var bestScore = float.NegativeInfinity;
            string? bestMerged = null;

            for (int i = 0; i < symbols.Count - 1; i++)
            {
                var merged = symbols[i] + symbols[i + 1];
                if (_pieceScores.TryGetValue(merged, out var score) && score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                    bestMerged = merged;
                }
            }

            if (bestIdx < 0 || bestMerged == null)
                break;

            symbols[bestIdx] = bestMerged;
            symbols.RemoveAt(bestIdx + 1);
        }

        return symbols;
    }

    private static string CleanupDecodedSpacing(string text)
    {
        var s = text.Trim();
        // Clean stray spaces before standard punctuation produced by some SentencePiece models
        s = s.Replace(" ,", ",")
             .Replace(" .", ".")
             .Replace(" ?", "?")
             .Replace(" !", "!")
             .Replace(" ;", ";")
             .Replace(" :", ":")
             .Replace(" )", ")")
             .Replace("( ", "(");
        return s;
    }

    // --- Minimal zero-dependency SentencePiece ModelProto protobuf parser ---

    private static (Dictionary<string, float> Pieces, int ModelType, bool AddDummyPrefix, bool RemoveExtraWhitespaces)
        ParseModelProto(ReadOnlySpan<byte> data)
    {
        var pieces = new Dictionary<string, float>(32768, StringComparer.Ordinal);
        int modelType = 1; // UNIGRAM default
        bool addDummyPrefix = true;
        bool removeExtraWhitespaces = true;

        int offset = 0;
        while (offset < data.Length)
        {
            var tag = ReadVarint(data, ref offset);
            var fieldNumber = (int)(tag >> 3);
            var wireType = (int)(tag & 0x07);

            if (fieldNumber == 1 && wireType == 2) // repeated SentencePiece pieces
            {
                var len = (int)ReadVarint(data, ref offset);
                var slice = data.Slice(offset, len);
                offset += len;

                var (piece, score, type) = ParseSentencePieceEntry(slice);
                // Keep NORMAL (1), USER_DEFINED (4), and BYTE (6); skip CONTROL/UNKNOWN/UNUSED for segmentation
                if (!string.IsNullOrEmpty(piece) && type is 1 or 4)
                    pieces[piece] = score;
            }
            else if (fieldNumber == 2 && wireType == 2) // TrainerSpec
            {
                var len = (int)ReadVarint(data, ref offset);
                var slice = data.Slice(offset, len);
                offset += len;
                modelType = ParseTrainerSpecModelType(slice, modelType);
            }
            else if (fieldNumber == 3 && wireType == 2) // NormalizerSpec
            {
                var len = (int)ReadVarint(data, ref offset);
                var slice = data.Slice(offset, len);
                offset += len;
                (addDummyPrefix, removeExtraWhitespaces) = ParseNormalizerSpec(slice, addDummyPrefix, removeExtraWhitespaces);
            }
            else
            {
                SkipField(data, ref offset, wireType);
            }
        }

        return (pieces, modelType, addDummyPrefix, removeExtraWhitespaces);
    }

    private static (string Piece, float Score, int Type) ParseSentencePieceEntry(ReadOnlySpan<byte> data)
    {
        string piece = string.Empty;
        float score = 0f;
        int type = 1; // NORMAL

        int offset = 0;
        while (offset < data.Length)
        {
            var tag = ReadVarint(data, ref offset);
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 0x07);

            if (field == 1 && wire == 2)
            {
                var len = (int)ReadVarint(data, ref offset);
                piece = Encoding.UTF8.GetString(data.Slice(offset, len));
                offset += len;
            }
            else if (field == 2 && wire == 5)
            {
                score = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4));
                offset += 4;
            }
            else if (field == 3 && wire == 0)
            {
                type = (int)ReadVarint(data, ref offset);
            }
            else
            {
                SkipField(data, ref offset, wire);
            }
        }

        return (piece, score, type);
    }

    private static int ParseTrainerSpecModelType(ReadOnlySpan<byte> data, int current)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            var tag = ReadVarint(data, ref offset);
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 0x07);

            if (field == 3 && wire == 0)
                return (int)ReadVarint(data, ref offset);

            SkipField(data, ref offset, wire);
        }
        return current;
    }

    private static (bool AddDummyPrefix, bool RemoveExtraWhitespaces) ParseNormalizerSpec(
        ReadOnlySpan<byte> data,
        bool addDummyPrefix,
        bool removeExtraWhitespaces)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            var tag = ReadVarint(data, ref offset);
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 0x07);

            if (field == 4 && wire == 0)
                addDummyPrefix = ReadVarint(data, ref offset) != 0;
            else if (field == 5 && wire == 0)
                removeExtraWhitespaces = ReadVarint(data, ref offset) != 0;
            else
                SkipField(data, ref offset, wire);
        }
        return (addDummyPrefix, removeExtraWhitespaces);
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong result = 0;
        int shift = 0;
        while (offset < data.Length)
        {
            byte b = data[offset++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return result;
            shift += 7;
        }
        return result;
    }

    private static void SkipField(ReadOnlySpan<byte> data, ref int offset, int wireType)
    {
        switch (wireType)
        {
            case 0:
                ReadVarint(data, ref offset);
                break;
            case 1:
                offset += 8;
                break;
            case 2:
                var len = (int)ReadVarint(data, ref offset);
                offset += len;
                break;
            case 5:
                offset += 4;
                break;
            default:
                throw new InvalidDataException($"Unsupported protobuf wire type {wireType}");
        }
    }
}
