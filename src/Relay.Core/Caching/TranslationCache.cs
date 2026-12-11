using Relay.Core.Models;

namespace Relay.Core.Caching;

/// <summary>
/// Thread-safe bounded in-memory LRU cache for repeating translations.
/// Never writes translated messages to disk.
/// </summary>
public sealed class TranslationCache
{
    private readonly int _capacity;
    private readonly object _gate = new();
    private readonly Dictionary<CacheKey, LinkedListNode<CacheEntry>> _map;
    private readonly LinkedList<CacheEntry> _lru = new();

    public TranslationCache(int capacity = 512)
    {
        _capacity = Math.Max(16, capacity);
        _map = new Dictionary<CacheKey, LinkedListNode<CacheEntry>>(_capacity);
    }

    public int Count
    {
        get
        {
            lock (_gate) return _map.Count;
        }
    }

    public bool TryGet(TranslationRequest request, out TranslationResult? result)
    {
        var key = CacheKey.From(request);
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                result = node.Value.Result with { FromCache = true, LatencyMs = 0 };
                return true;
            }
        }

        result = null;
        return false;
    }

    public void Set(TranslationRequest request, TranslationResult result)
    {
        var key = CacheKey.From(request);
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                _lru.Remove(existing);
                existing.Value = new CacheEntry(key, result);
                _lru.AddFirst(existing);
                return;
            }

            if (_map.Count >= _capacity && _lru.Last is { } oldest)
            {
                _map.Remove(oldest.Value.Key);
                _lru.RemoveLast();
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(key, result));
            _lru.AddFirst(node);
            _map[key] = node;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    private readonly record struct CacheKey(
        TranslationProviderKind Provider,
        string SourceLang,
        string TargetLang,
        TranslationStyle Style,
        bool UseEnglishSlangOutput,
        string Text)
    {
        public static CacheKey From(TranslationRequest req) => new(
            req.Provider,
            req.SourceLanguageCode.Trim().ToLowerInvariant(),
            req.TargetLanguageCode.Trim().ToLowerInvariant(),
            req.Style,
            req.UseEnglishSlangOutput,
            req.Text.Trim());
    }

    private sealed record CacheEntry(CacheKey Key, TranslationResult Result);
}
