using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncUserFunctions(
    UserSyncService userSyncService,
    ILogger<SyncUserFunctions> logger)
{
    private readonly UserSyncService _userSyncService = userSyncService;
    private readonly ILogger<SyncUserFunctions> _logger = logger;

    [Function("SyncUsersToDatabase")]
    public async Task SyncUsersToDatabase(
        [TimerTrigger("0 0 0 * * 0,3")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var (leagueId, userCount) = await _userSyncService.SyncUsersAsync(cancellationToken: cancellationToken);
        _logger.LogInformation(
            "Synchronized {UserCount} users for league {LeagueId} to dbo.Users.",
            userCount,
            leagueId);
    }

    [Function("SyncUsersToDatabaseOnDemand")]
    public async Task<IActionResult> SyncUsersToDatabaseOnDemand(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "users/sync")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        var leagueId = req.Query["league_id"].ToString();
        var (syncedLeagueId, userCount) = await _userSyncService.SyncUsersAsync(leagueId, cancellationToken);
        return new OkObjectResult(new { LeagueId = syncedLeagueId, UserCount = userCount });
    }
}