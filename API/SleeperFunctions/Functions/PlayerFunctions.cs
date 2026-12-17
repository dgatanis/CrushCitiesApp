using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;
public class PlayerFunctions(
    IPlayerService playerService,
    PlayerSyncService playerSyncService,
    ILogger<PlayerFunctions> logger)
{
    private readonly IPlayerService _playerService = playerService;
    private readonly PlayerSyncService _playerSyncService = playerSyncService;
    private readonly ILogger<PlayerFunctions> _logger = logger;

    [Function("SyncPlayersToDatabase")]
    public async Task SyncPlayersToDatabase(
        [TimerTrigger("0 0 0 * * 0,3,5")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _playerSyncService.SyncPlayersAsync(cancellationToken);
        _logger.LogInformation("Synchronized {PlayerCount} NFL player records to dbo.Players.", count);
    }

    [Function("GetPlayersAsync")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "players/nfl")] HttpRequest req)
    {
        var result = await _playerService.GetPlayersAsync();
        return new OkObjectResult(result);
    }
}