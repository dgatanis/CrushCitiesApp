using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncRosterFunctions(
    RosterSyncService rosterSyncService,
    ILogger<SyncRosterFunctions> logger)
{
    private readonly RosterSyncService _rosterSyncService = rosterSyncService;
    private readonly ILogger<SyncRosterFunctions> _logger = logger;

    [Function("SyncRostersToDatabase")]
    public async Task SyncRostersToDatabase(
        [TimerTrigger("0 0 0 * * *")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var (leagueId, rosterCount) = await _rosterSyncService.SyncRostersAsync(cancellationToken: cancellationToken);
        _logger.LogInformation(
            "Synchronized {RosterCount} rosters for league {LeagueId} to dbo.Rosters.",
            rosterCount,
            leagueId);
    }
}