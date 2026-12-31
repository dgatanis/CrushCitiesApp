using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace SleeperFunctions.Application;

public sealed class CacheService(IMemoryCache cache, ILogger<CacheService> logger) : ICacheService
{
    // Upper bound on staleness for changes that don't clear this instance's cache,
    // such as manual database edits or a sync that ran on another Functions instance.
    private static readonly TimeSpan TimeToLive = TimeSpan.FromHours(1);

    private readonly IMemoryCache _cache = cache;
    private readonly ILogger<CacheService> _logger = logger;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private CancellationTokenSource _generation = new();

    public async Task<T> GetOrSetAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(key, out T? cached) && cached is not null)
        {
            _logger.LogDebug("Cache hit [{CacheKey}]", key);
            return cached;
        }

        // Concurrent misses for the same key wait here so only one of them queries the database.
        var keyLock = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(key, out cached) && cached is not null)
            {
                _logger.LogDebug("Cache hit [{CacheKey}]", key);
                return cached;
            }

            _logger.LogDebug("Cache miss [{CacheKey}]", key);

            // Captured before loading so that a Clear() during the load also expires this result.
            var generation = _generation.Token;
            var data = await factory(cancellationToken);
            if (data is not null)
            {
                var options = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeToLive }
                    .AddExpirationToken(new CancellationChangeToken(generation));
                _cache.Set(key, data, options);
            }

            return data;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public void Clear()
    {
        Interlocked.Exchange(ref _generation, new CancellationTokenSource()).Cancel();
        _logger.LogInformation("Cache cleared.");
    }
}