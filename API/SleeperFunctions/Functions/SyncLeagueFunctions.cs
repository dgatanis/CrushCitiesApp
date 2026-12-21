using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncLeagueFunctions(LeagueSyncService leagueSyncService, ILogger<SyncLeagueFunctions> logger)
{
    private readonly LeagueSyncService _leagueSyncService = leagueSyncService;
    private readonly ILogger<SyncLeagueFunctions> _logger = logger;

    [Function("SyncLeaguesToDatabase")]
    public async Task SyncLeaguesToDatabase(
        [TimerTrigger("0 0 0 * * 0,3")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _leagueSyncService.SyncLeaguesAsync(cancellationToken);
        _logger.LogInformation("Synchronized {LeagueCount} Sleeper league records to dbo.Leagues.", count);
    }

}