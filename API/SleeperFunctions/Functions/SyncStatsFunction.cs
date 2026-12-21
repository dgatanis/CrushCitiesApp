using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public sealed class SyncStatsFunction(
    StatsSyncService statsSyncService,
    ILogger<SyncStatsFunction> logger)
{
    private const string WednesdayNoonSchedule = "0 0 12 * * 3";

    private readonly StatsSyncService _statsSyncService = statsSyncService;
    private readonly ILogger<SyncStatsFunction> _logger = logger;

    [Function("RefreshStatsLowestScoringTeams")]
    public async Task RefreshLowestScoringTeams(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshLowestScoringTeamsAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_LowestScoringTeams with {Count} records.", count);
    }

    [Function("RefreshStatsTopScoringTeams")]
    public async Task RefreshTopScoringTeams(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshTopScoringTeamsAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_TopScoringTeams with {Count} records.", count);
    }

    [Function("RefreshStatsLowestScoringStarters")]
    public async Task RefreshLowestScoringStarters(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshLowestScoringStartersAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_LowestScoringStarters with {Count} records.", count);
    }

    [Function("RefreshStatsTopScoringStarters")]
    public async Task RefreshTopScoringStarters(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshTopScoringStartersAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_TopScoringStarters with {Count} records.", count);
    }

    [Function("RefreshStatsMostLowScoringWeeks")]
    public async Task RefreshMostLowScoringWeeks(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshMostLowScoringWeeksAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_MostLowScoringWeeks with {Count} records.", count);
    }

    [Function("RefreshStatsMostHighScoringWeeks")]
    public async Task RefreshMostHighScoringWeeks(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshMostHighScoringWeeksAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_MostHighScoringWeeks with {Count} records.", count);
    }

    [Function("RefreshStatsLargestMarginsVictory")]
    public async Task RefreshLargestMarginsVictory(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshLargestMarginsVictoryAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_LargestMarginsVictory with {Count} records.", count);
    }

    [Function("RefreshStatsTightestMarginsVictory")]
    public async Task RefreshTightestMarginsVictory(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshTightestMarginsVictoryAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_TightestMarginsVictory with {Count} records.", count);
    }

    [Function("RefreshStatsAllTimeRecords")]
    public async Task RefreshAllTimeRecords(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshAllTimeRecordsAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_AllTimeRecords with {Count} records.", count);
    }

    [Function("RefreshStatsSeasonByRecord")]
    public async Task RefreshSeasonByRecords(
        [TimerTrigger(WednesdayNoonSchedule)] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshSeasonByRecordsAsync(cancellationToken);
        _logger.LogInformation("Refreshed dbo.Stats_SeasonByRecord with {Count} records.", count);
    }

    [Function("BackfillStatsSeasonByRecord")]
    public async Task<IActionResult> BackfillSeasonByRecords(
        [HttpTrigger(
            AuthorizationLevel.Function,
            "post",
            Route = "stats/season-by-record/backfill")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var count = await _statsSyncService.RefreshSeasonByRecordsAsync(cancellationToken);
        _logger.LogInformation("Backfilled dbo.Stats_SeasonByRecord with {Count} records.", count);

        return new OkObjectResult(new
        {
            Table = "dbo.Stats_SeasonByRecord",
            RowsRefreshed = count
        });
    }
}
