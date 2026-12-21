using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncDraftFunctions(
    DraftsSyncService draftsSyncService,
    ILogger<SyncDraftFunctions> logger)
{
    private readonly DraftsSyncService _draftsSyncService = draftsSyncService;
    private readonly ILogger<SyncDraftFunctions> _logger = logger;

    [Function("SyncDraftsToDatabase")]
    public async Task SyncDraftsToDatabase(
        [TimerTrigger("0 0 0 * * 0")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var (leagueId, draftCount) = await _draftsSyncService.SyncDraftsAsync(cancellationToken: cancellationToken);
        _logger.LogInformation(
            "Synchronized {DraftCount} drafts for league {LeagueId} to dbo.Drafts.",
            draftCount,
            leagueId);
    }

    [Function("SyncDraftPicksToDatabase")]
    public async Task SyncDraftPicksToDatabase(
        [TimerTrigger("0 0 0 * * 0")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {

        var (draftId, pickCount) = await _draftsSyncService.SyncLatestDraftPicksAsync(cancellationToken);
        _logger.LogInformation(
            "Synchronized {PickCount} picks for draft {DraftId} to dbo.DraftPicks.",
            pickCount,
            draftId);
    }
}