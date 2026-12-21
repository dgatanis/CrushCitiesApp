using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncMatchupFunctions(
    MatchupsSyncService matchupsSyncService,
    PlayoffBracketsSyncService playoffBracketsSyncService,
    ILogger<SyncMatchupFunctions> logger)
{
    private readonly MatchupsSyncService _matchupsSyncService = matchupsSyncService;
    private readonly PlayoffBracketsSyncService _playoffBracketsSyncService = playoffBracketsSyncService;
    private readonly ILogger<SyncMatchupFunctions> _logger = logger;


    [Function("SyncMatchupsToDatabaseAt1600")]
    public Task SyncMatchupsToDatabaseAt1600(
        [TimerTrigger("0 0 16 * * 0,1,4,6")] TimerInfo timerInfo,
        CancellationToken cancellationToken) =>
        SyncCurrentWeekMatchupsAsync(cancellationToken);

    [Function("SyncMatchupsToDatabaseAt2345")]
    public Task SyncMatchupsToDatabaseAt2345(
        [TimerTrigger("0 45 23 * * 0,1,4,6")] TimerInfo timerInfo,
        CancellationToken cancellationToken) =>
        SyncCurrentWeekMatchupsAsync(cancellationToken);

    [Function("SyncWinnersBracketToDatabase")]
    public Task SyncWinnersBracketToDatabase(
        [TimerTrigger("0 0 8 * * 2")] TimerInfo timerInfo,
        CancellationToken cancellationToken) =>
        SyncWinnersBracketAsync(cancellationToken);

    [Function("SyncLosersBracketToDatabase")]
    public Task SyncLosersBracketToDatabase(
        [TimerTrigger("0 0 8 * * 2")] TimerInfo timerInfo,
        CancellationToken cancellationToken) =>
        SyncLosersBracketAsync(cancellationToken);

    private async Task SyncCurrentWeekMatchupsAsync(CancellationToken cancellationToken)
    {
        var (leagueId, week, matchupCount) =
            await _matchupsSyncService.SyncCurrentWeekAsync(cancellationToken);
        _logger.LogInformation(
            "Synchronized {MatchupCount} matchups for league {LeagueId}, week {Week}, to dbo.Matchups.",
            matchupCount,
            leagueId,
            week);
    }

    private async Task SyncWinnersBracketAsync(CancellationToken cancellationToken)
    {
        var (leagueId, bracketCount) =
            await _playoffBracketsSyncService.SyncWinnersBracketAsync(cancellationToken: cancellationToken);
        _logger.LogInformation(
            "Synchronized {BracketCount} winners bracket matchups for league {LeagueId} to dbo.PlayoffBrackets.",
            bracketCount,
            leagueId);
    }

    private async Task SyncLosersBracketAsync(CancellationToken cancellationToken)
    {
        var (leagueId, bracketCount) =
            await _playoffBracketsSyncService.SyncLosersBracketAsync(cancellationToken: cancellationToken);
        _logger.LogInformation(
            "Synchronized {BracketCount} losers bracket matchups for league {LeagueId} to dbo.PlayoffBrackets.",
            bracketCount,
            leagueId);
    }
}