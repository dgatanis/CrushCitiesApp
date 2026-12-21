using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class MatchupsSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<MatchupsSyncService> logger)
{
    private const string ServiceName = "MatchupsSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<MatchupsSyncService> _logger = logger;

    public async Task<(string LeagueId, int Week, int MatchupCount)> SyncCurrentWeekAsync(
        CancellationToken cancellationToken = default)
    {
        string? connectionString = null;
        string? targetLeagueId = null;
        string? targetSeason = null;
        int? processingWeek = null;

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var currentTarget = await GetCurrentSyncTargetAsync(connectionString, cancellationToken);
            targetLeagueId = currentTarget.LeagueId;
            targetSeason = currentTarget.Season;
            var week = currentTarget.Week;
            processingWeek = week;
            var weekText = week.ToString();
            var matchupsByKey = new Dictionary<(string LeagueId, string Season, string Week, int RosterId), MatchupModel>();
            var client = _httpClientFactory.CreateClient("SleeperClient");
            var path = $"league/{Uri.EscapeDataString(targetLeagueId)}/matchups/{weekText}";
            var matchups = await client.GetFromJsonAsync<List<MatchupModel>>(path, cancellationToken)
                ?? throw new JsonException(
                    $"Sleeper's matchup response for league '{targetLeagueId}' week {week} was empty.");

            foreach (var matchup in matchups)
            {
                if (matchup is null)
                {
                    throw new JsonException(
                        $"Sleeper returned a null matchup for league '{targetLeagueId}' week {week}.");
                }

                matchup.LeagueId = targetLeagueId;
                matchup.Season = targetSeason;
                matchup.Week = weekText;
                matchupsByKey[(targetLeagueId, targetSeason, weekText, matchup.RosterId)] = matchup;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertMatchupsAsync(connection, matchupsByKey.Values.ToList(), cancellationToken);

            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {matchupsByKey.Count} matchups for league '{targetLeagueId}' week {week} to dbo.Matchups.",
                cancellationToken);

            return (targetLeagueId, week, matchupsByKey.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Matchup synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    var week = processingWeek?.ToString() ?? "current NFL week";
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize matchups for league '{targetLeagueId ?? "current"}' week {week} to dbo.Matchups.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the MatchupsSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task<(string LeagueId, string Season, int Week)> GetCurrentSyncTargetAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var leagueId = await CurrentLeagueResolver.GetCurrentLeagueIdAsync(connectionString, cancellationToken);

        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

        const string stateSql = """
            SELECT TOP (1) Season, Week
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC;
            """;

        await using var stateCommand = new SqlCommand(stateSql, connection);
        await using var stateReader = await stateCommand.ExecuteReaderAsync(cancellationToken);
        if (!await stateReader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("No current NFL season and week were found in dbo.NFLState.");
        }

        var season = stateReader.GetString(0);
        var week = stateReader.GetInt32(1);
        return (leagueId, season, week);
    }

    private static async Task UpsertMatchupsAsync(
        SqlConnection connection,
        IReadOnlyCollection<MatchupModel> matchups,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH MatchupPayload AS
            (
                SELECT
                    LeagueId,
                    Season,
                    Week,
                    RosterId,
                    Points,
                    PlayersJson,
                    CustomPoints,
                    MatchupId,
                    StartersJson,
                    StartersPointsJson,
                    PlayersPointsJson
                FROM OPENJSON(@MatchupsJson)
                WITH
                (
                    LeagueId NVARCHAR(64) '$.LeagueId',
                    Season NVARCHAR(20) '$.Season',
                    Week NVARCHAR(10) '$.Week',
                    RosterId INT '$.roster_id',
                    Points FLOAT '$.points',
                    PlayersJson NVARCHAR(MAX) '$.players' AS JSON,
                    CustomPoints FLOAT '$.custom_points',
                    MatchupId INT '$.matchup_id',
                    StartersJson NVARCHAR(MAX) '$.starters' AS JSON,
                    StartersPointsJson NVARCHAR(MAX) '$.starters_points' AS JSON,
                    PlayersPointsJson NVARCHAR(MAX) '$.players_points' AS JSON
                )
            )
            MERGE dbo.Matchups WITH (HOLDLOCK) AS target
            USING MatchupPayload AS source
                ON target.LeagueId = source.LeagueId
                AND target.Season = source.Season
                AND target.Week = source.Week
                AND target.RosterId = source.RosterId
            WHEN MATCHED THEN
                UPDATE SET
                    Points = source.Points,
                    PlayersJson = source.PlayersJson,
                    CustomPoints = source.CustomPoints,
                    MatchupId = source.MatchupId,
                    StartersJson = source.StartersJson,
                    StartersPointsJson = source.StartersPointsJson,
                    PlayersPointsJson = source.PlayersPointsJson,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    LeagueId, Season, Week, RosterId, Points, PlayersJson,
                    CustomPoints, MatchupId, StartersJson, StartersPointsJson,
                    PlayersPointsJson, ModifiedDateUTC
                )
                VALUES
                (
                    source.LeagueId, source.Season, source.Week, source.RosterId,
                    source.Points, source.PlayersJson, source.CustomPoints,
                    source.MatchupId, source.StartersJson, source.StartersPointsJson,
                    source.PlayersPointsJson, SYSUTCDATETIME()
                );
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@MatchupsJson", System.Data.SqlDbType.NVarChar, -1).Value =
            JsonSerializer.Serialize(matchups);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
