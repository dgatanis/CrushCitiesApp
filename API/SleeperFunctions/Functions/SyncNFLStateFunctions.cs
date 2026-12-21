using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public sealed class SyncNFLStateFunctions(
    NFLStateSyncService nflStateSyncService,
    ILogger<SyncNFLStateFunctions> logger)
{
    private readonly NFLStateSyncService _nflStateSyncService = nflStateSyncService;
    private readonly ILogger<SyncNFLStateFunctions> _logger = logger;

    [Function("SyncNFLStateToDatabase")]
    public async Task SyncNFLStateToDatabase(
        [TimerTrigger("0 0 12 * * 3")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var season = await _nflStateSyncService.SyncNFLStateAsync(cancellationToken);
        _logger.LogInformation("Synchronized NFL state for season {Season} to dbo.NFLState.", season);
    }
}
