using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using Relay.Core.Caching;
using Relay.Core.Models;
using Relay.Core.Providers;
using Relay.Core.Text;

namespace Relay.Core.Services;

public enum TranslationChannel
{
    ManualTranslator = 0,
    LivePreview = 1,
    OverlayAction = 2
}

/// <summary>
/// Central translation coordinator: cancels superseded in-flight requests per channel,
/// serves repeated queries from memory cache, enforces user consent for cloud providers,
/// and surfaces clean offline/configuration diagnostics.
/// </summary>
public sealed class TranslationOrchestrator : IDisposable
{
    private readonly Dictionary<TranslationProviderKind, ITranslationProvider> _providers;
    private readonly TranslationCache _cache;
    private readonly Func<RelaySettings> _settingsAccessor;
    private readonly ConcurrentDictionary<TranslationChannel, CancellationTokenSource> _activeRequests = new();

    public TranslationOrchestrator(
        IEnumerable<ITranslationProvider> providers,
        TranslationCache cache,
        Func<RelaySettings> settingsAccessor)
    {
        _providers = providers.ToDictionary(p => p.Kind);
        _cache = cache;
        _settingsAccessor = settingsAccessor;
    }

    public int CacheEntryCount => _cache.Count;

    public void ClearCache() => _cache.Clear();

    public ITranslationProvider GetProvider(TranslationProviderKind kind) =>
        _providers.TryGetValue(kind, out var p)
            ? p
            : throw new InvalidOperationException($"Translation provider {kind} is not registered.");

    public async Task<IReadOnlyList<ProviderStatus>> GetAllProviderStatusesAsync(CancellationToken ct = default)
    {
        var results = new List<ProviderStatus>(_providers.Count);
        foreach (var provider in _providers.Values)
            results.Add(await provider.GetStatusAsync(ct).ConfigureAwait(false));
        return results;
    }

    public void CancelChannel(TranslationChannel channel)
    {
        if (_activeRequests.TryRemove(channel, out var prev))
        {
            try { prev.Cancel(); } catch { }
            prev.Dispose();
        }
    }

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        TranslationChannel channel = TranslationChannel.ManualTranslator,
        CancellationToken externalCt = default)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            throw new ArgumentException("Input text cannot be empty.", nameof(request));

        // Cancel any stale/superseded request on the same channel immediately
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        var previous = _activeRequests.AddOrUpdate(
            channel,
            linkedCts,
            (_, old) =>
            {
                try { old.Cancel(); } catch { }
                old.Dispose();
                return linkedCts;
            });

        var ct = linkedCts.Token;

        try
        {
            var settings = _settingsAccessor();
            var effectiveRequest = request;

            // Smart Language Detection: automatically detects each message's language and flips
            // target -> native language when an Auto-source message is already in the target language.
            if (settings.SmartLanguageDetection &&
                request.SourceLanguageCode.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                var (detectedSource, resolvedTarget, autoFlipped) = LanguageDetector.ResolveSmartPair(
                    request.Text,
                    request.SourceLanguageCode,
                    request.TargetLanguageCode,
                    settings.NativeLanguageCode,
                    smartDetectionEnabled: true);

                if (autoFlipped)
                {
                    effectiveRequest = request with
                    {
                        SourceLanguageCode = detectedSource,
                        TargetLanguageCode = resolvedTarget
                    };
                }
            }

            if (_cache.TryGet(effectiveRequest, out var cached) && cached != null)
                return cached;

            var provider = GetProvider(effectiveRequest.Provider);

            if (provider.RequiresInternet && !settings.AllowCloudProviders)
            {
                throw new InvalidOperationException(
                    $"Cloud translation is disabled in Privacy Settings. Enable 'Allow Cloud Translation Providers' to send text to {provider.DisplayName}, or switch to Local MarianMT (ONNX) for offline translation.");
            }

            if (provider.RequiresInternet && !NetworkInterface.GetIsNetworkAvailable())
            {
                throw new InvalidOperationException(
                    $"No internet connection detected. {provider.DisplayName} requires network access — switch to Local MarianMT (ONNX) to keep translating offline.");
            }

            var result = await provider.TranslateAsync(effectiveRequest, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            _cache.Set(effectiveRequest, result);
            return result;
        }
        finally
        {
            // Clean up only if we are still the latest token source for this channel
            if (_activeRequests.TryGetValue(channel, out var current) && ReferenceEquals(current, linkedCts))
                _activeRequests.TryRemove(channel, out _);
            linkedCts.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var (_, cts) in _activeRequests)
        {
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }
        _activeRequests.Clear();
    }
}
