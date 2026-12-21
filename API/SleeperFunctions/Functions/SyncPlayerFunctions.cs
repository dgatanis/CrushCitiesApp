using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;
public class SyncPlayerFunctions(
    PlayerSyncService playerSyncService,
    ILogger<SyncPlayerFunctions> logger)
{
    private readonly PlayerSyncService _playerSyncService = playerSyncService;
    private readonly ILogger<SyncPlayerFunctions> _logger = logger;

    [Function("SyncPlayersToDatabase")]
    public async Task SyncPlayersToDatabase(
        [TimerTrigger("0 0 0 * * 0,3")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _playerSyncService.SyncPlayersAsync(cancellationToken);
        _logger.LogInformation("Synchronized {PlayerCount} NFL player records to dbo.Players.", count);
    }
}