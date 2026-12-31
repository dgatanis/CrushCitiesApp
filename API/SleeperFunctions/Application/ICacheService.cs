namespace SleeperFunctions.Application;

public interface ICacheService
{
    /// <summary>
    /// Returns the cached value for <paramref name="key"/>, or loads it with <paramref name="factory"/> and caches it.
    /// Null results and failed loads are not cached.
    /// </summary>
    Task<T> GetOrSetAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken = default);

    /// <summary>Expires every cached entry.</summary>
    void Clear();
}
