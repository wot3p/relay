using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime;
using Relay.Core.Models;
using Relay.Core.Text;

namespace Relay.Core.Providers.LocalOnnx;

/// <summary>
/// Free, 100% offline local neural translation provider powered by MarianMT (OPUS-MT) via ONNX Runtime.
/// Lazily loads ONNX sessions only when needed and supports idle unloading to keep background RAM low.
/// </summary>
public sealed class LocalMarianProvider : ITranslationProvider, IDisposable
{
    private readonly MarianModelManager _modelManager;
    private readonly Func<RelaySettings>? _settingsAccessor;
    private readonly ConcurrentDictionary<string, MarianOnnxSession> _loadedSessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public TranslationProviderKind Kind => TranslationProviderKind.LocalMarianOnnx;
    public string DisplayName => "Local MarianMT (ONNX)";
    public bool RequiresApiKey => false;
    public bool RequiresInternet => false;
    public bool SupportsFullStyleRewriting => false;

    public int LoadedSessionCount => _loadedSessions.Count;
    public event Action? SessionsUnloaded;

    public LocalMarianProvider(MarianModelManager modelManager, Func<RelaySettings>? settingsAccessor = null)
    {
        _modelManager = modelManager;
        _settingsAccessor = settingsAccessor;
    }

    public Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var installedCount = _modelManager.ListModels().Count(m => m.IsInstalled);
        var loadedCount = _loadedSessions.Count;

        var summary = installedCount > 0
            ? $"{installedCount} local pair{(installedCount == 1 ? "" : "s")} installed ({loadedCount} active in RAM) · Offline ready"
            : "No local model pairs downloaded yet · Open Settings -> Local Models to download";

        return Task.FromResult(new ProviderStatus(
            Kind,
            DisplayName,
            IsReady: installedCount > 0,
            RequiresApiKey: false,
            HasApiKey: true,
            RequiresInternet: false,
            SupportsFullStyles: false,
            StatusSummary: summary));
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        var protectedText = TokenProtector.Protect(request.Text);
        if (!TokenProtector.HasTranslatableContent(protectedText.MaskedText))
        {
            return new TranslationResult(
                request.Text,
                request.SourceLanguageCode == "auto" ? LanguageDetector.Detect(request.Text) : request.SourceLanguageCode,
                request.TargetLanguageCode,
                request.Style,
                DisplayName,
                Kind,
                sw.ElapsedMilliseconds);
        }

        var sourceLang = request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(protectedText.MaskedText)
            : request.SourceLanguageCode.ToLowerInvariant();

        var targetLang = request.TargetLanguageCode.ToLowerInvariant();

        if (sourceLang.Equals(targetLang, StringComparison.OrdinalIgnoreCase))
        {
            return new TranslationResult(
                request.Text,
                sourceLang,
                targetLang,
                request.Style,
                DisplayName,
                Kind,
                sw.ElapsedMilliseconds);
        }

        // Ultra-fast <1ms local fast-path for everyday gaming/chat phrases (0 MB ONNX RAM needed!)
        if (request.Style != TranslationStyle.Literal &&
            InstantChatDictionary.TryTranslate(request.Text, sourceLang, targetLang, request.UseEnglishSlangOutput, out var instantHit))
        {
            sw.Stop();
            return new TranslationResult(
                instantHit,
                sourceLang,
                targetLang,
                request.Style,
                "Local Instant",
                Kind,
                sw.ElapsedMilliseconds);
        }

        var plan = MarianModelCatalog.ResolvePlan(sourceLang, targetLang);
        if (plan == null)
        {
            throw new InvalidOperationException(
                $"Local MarianMT does not have an offline model for {sourceLang.ToUpperInvariant()} -> {targetLang.ToUpperInvariant()}. " +
                "Switch to Gemini, OpenAI, DeepL, or Google Cloud in Settings for this language pair.");
        }

        var missing = plan.Steps.Where(step => !_modelManager.IsInstalled(step)).ToList();
        if (missing.Count > 0)
        {
            var names = string.Join(", ", missing.Select(m => m.DisplayName));
            throw new InvalidOperationException(
                $"Local ONNX model not downloaded: {names}. Download it once in Settings -> Translation Engine to translate offline.");
        }

        var expandSlang = _settingsAccessor?.Invoke().ExpandSlangAndAbbreviations ?? true;
        var normalized = SlangNormalizer.NormalizeForNeuralMt(
            protectedText.MaskedText,
            sourceLang,
            request.Style,
            expandSlang);

        // Second protection pass shields canonical game/brand names produced from Russian inflections (e.g. "роблокс" -> "Roblox")
        var gameProtected = TokenProtector.Protect(normalized, startIndex: protectedText.Tokens.Count);
        var currentText = gameProtected.MaskedText;

        foreach (var step in plan.Steps)
        {
            ct.ThrowIfCancellationRequested();
            var session = await GetOrLoadSessionAsync(step, ct).ConfigureAwait(false);
            currentText = await session.TranslateAsync(currentText, ct).ConfigureAwait(false);
        }

        if (request.UseEnglishSlangOutput && targetLang.Equals("en", StringComparison.OrdinalIgnoreCase))
            currentText = SlangNormalizer.StylizeEnglishToSlang(currentText);

        var restored = TokenProtector.Restore(
            TokenProtector.Restore(currentText, gameProtected.Tokens),
            protectedText.Tokens);
        sw.Stop();

        string? styleNote = request.Style != TranslationStyle.Natural && request.Style != TranslationStyle.Literal
            ? $"Local MarianMT uses neural translation; switch to Gemini or OpenAI for full {request.Style} tone rewriting."
            : (plan.UsesEnglishPivot ? "Translated locally via English pivot." : null);

        return new TranslationResult(
            restored,
            sourceLang,
            targetLang,
            request.Style,
            DisplayName,
            Kind,
            sw.ElapsedMilliseconds,
            FromCache: false,
            StyleNote: styleNote);
    }

    public int UnloadIdleSessions(TimeSpan maxIdle)
    {
        var cutoff = DateTime.UtcNow - maxIdle;
        int unloaded = 0;

        foreach (var (key, session) in _loadedSessions)
        {
            if (session.LastUsedUtc < cutoff && _loadedSessions.TryRemove(key, out var removed))
            {
                removed.Dispose();
                unloaded++;
            }
        }

        if (unloaded > 0)
        {
            CompactManagedHeap();
            SessionsUnloaded?.Invoke();
        }

        return unloaded;
    }

    public void UnloadAllSessions()
    {
        bool hadAny = false;
        foreach (var (key, _) in _loadedSessions)
        {
            if (_loadedSessions.TryRemove(key, out var removed))
            {
                removed.Dispose();
                hadAny = true;
            }
        }
        if (hadAny)
        {
            CompactManagedHeap();
            SessionsUnloaded?.Invoke();
        }
    }

    private static void CompactManagedHeap()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private async Task<MarianOnnxSession> GetOrLoadSessionAsync(MarianModelSpec spec, CancellationToken ct)
    {
        if (_loadedSessions.TryGetValue(spec.PairId, out var existing))
            return existing;

        await _loadLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_loadedSessions.TryGetValue(spec.PairId, out existing))
                return existing;

            var dir = _modelManager.ResolveInstalledDirectory(spec)
                      ?? throw new InvalidOperationException($"Model {spec.PairId} is not installed.");

            // Keep at most 1 ONNX model resident in RAM at a time so active memory never stacks toward 1 GB
            if (_loadedSessions.Count >= 1)
            {
                var lru = _loadedSessions.OrderBy(kv => kv.Value.LastUsedUtc).FirstOrDefault();
                if (!string.IsNullOrEmpty(lru.Key) && _loadedSessions.TryRemove(lru.Key, out var evicted))
                {
                    evicted.Dispose();
                    CompactManagedHeap();
                }
            }

            var loaded = await Task.Run(() => MarianOnnxSession.Load(spec.PairId, dir), ct).ConfigureAwait(false);
            _loadedSessions[spec.PairId] = loaded;
            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void Dispose()
    {
        UnloadAllSessions();
        _loadLock.Dispose();
    }
}
