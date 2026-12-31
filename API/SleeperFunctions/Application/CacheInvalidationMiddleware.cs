using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace SleeperFunctions.Application;

/// <summary>
/// Clears the cache after every timer function, since those are what write to the database.
/// </summary>
public sealed class CacheInvalidationMiddleware(ICacheService cache) : IFunctionsWorkerMiddleware
{
    private readonly ICacheService _cache = cache;

    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        try
        {
            await next(context);
        }
        finally
        {
            // Also runs when a sync fails, because it may have written some rows first.
            if (context.FunctionDefinition.InputBindings.Values.Any(binding => binding.Type == "timerTrigger"))
            {
                _cache.Clear();
            }
        }
    }
}
