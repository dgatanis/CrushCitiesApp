using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;
using Shared.Models;

namespace SleeperFunctions.Functions;

public sealed class StatsDataFunctions(
    IConfiguration configuration,
    ILogger<StatsDataFunctions> logger)
{
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<StatsDataFunctions> _logger = logger;

    [Function("GetStatsAsync")]
    public async Task<IActionResult> GetStatsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stats")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var stats = new StatsDashboardModel
            {
                LowestScoringTeams = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, Points
                    FROM dbo.Stats_LowestScoringTeams
                    ORDER BY Points ASC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsTeamResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        Points = reader.GetDouble(5)
                    },
                    cancellationToken),
                TopScoringTeams = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, Points
                    FROM dbo.Stats_TopScoringTeams
                    ORDER BY Points DESC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsTeamResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        Points = reader.GetDouble(5)
                    },
                    cancellationToken),
                LowestScoringStarters = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points
                    FROM dbo.Stats_LowestScoringStarters
                    ORDER BY Points ASC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsStarterResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        PlayerId = reader.GetString(5),
                        Points = reader.GetDouble(6)
                    },
                    cancellationToken),
                TopScoringStarters = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points
                    FROM dbo.Stats_TopScoringStarters
                    ORDER BY Points DESC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsStarterResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        PlayerId = reader.GetString(5),
                        Points = reader.GetDouble(6)
                    },
                    cancellationToken),
                MostLowScoringWeeks = await ReadRowsAsync(
                    connection,
                    """
                    SELECT RosterId, OwnerId, LowScoringWeeks
                    FROM dbo.Stats_MostLowScoringWeeks
                    ORDER BY LowScoringWeeks DESC, RosterId;
                    """,
                    reader => new StatsWeekCountResultModel
                    {
                        RosterId = reader.GetInt32(0),
                        OwnerId = GetNullableString(reader, 1),
                        ScoringWeeks = reader.GetInt32(2)
                    },
                    cancellationToken),
                MostHighScoringWeeks = await ReadRowsAsync(
                    connection,
                    """
                    SELECT RosterId, OwnerId, HighScoringWeeks
                    FROM dbo.Stats_MostHighScoringWeeks
                    ORDER BY HighScoringWeeks DESC, RosterId;
                    """,
                    reader => new StatsWeekCountResultModel
                    {
                        RosterId = reader.GetInt32(0),
                        OwnerId = GetNullableString(reader, 1),
                        ScoringWeeks = reader.GetInt32(2)
                    },
                    cancellationToken),
                LargestMarginsVictory = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, Points, MatchupId, Margin
                    FROM dbo.Stats_LargestMarginsVictory
                    ORDER BY Margin DESC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsMarginResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        Points = reader.GetDouble(5),
                        MatchupId = reader.GetInt32(6),
                        Margin = reader.GetDouble(7)
                    },
                    cancellationToken),
                TightestMarginsVictory = await ReadRowsAsync(
                    connection,
                    """
                    SELECT LeagueId, Season, Week, RosterId, OwnerId, Points, MatchupId, Margin
                    FROM dbo.Stats_TightestMarginsVictory
                    ORDER BY Margin ASC, Season DESC, TRY_CONVERT(INT, Week) DESC, RosterId;
                    """,
                    reader => new StatsMarginResultModel
                    {
                        LeagueId = reader.GetString(0),
                        Season = reader.GetString(1),
                        Week = reader.GetString(2),
                        RosterId = reader.GetInt32(3),
                        OwnerId = GetNullableString(reader, 4),
                        Points = reader.GetDouble(5),
                        MatchupId = reader.GetInt32(6),
                        Margin = reader.GetDouble(7)
                    },
                    cancellationToken),
                AllTimeRecords = await ReadRowsAsync(
                    connection,
                    """
                    SELECT RosterId, OwnerId, Wins, Losses, Ties
                    FROM dbo.Stats_AllTimeRecords
                    ORDER BY Wins DESC, RosterId;
                    """,
                    reader => new StatsAllTimeRecordResultModel
                    {
                        RosterId = reader.GetInt32(0),
                        OwnerId = GetNullableString(reader, 1),
                        Wins = reader.GetInt32(2),
                        Losses = reader.GetInt32(3),
                        Ties = reader.GetInt32(4)
                    },
                    cancellationToken)
            };

            return new OkObjectResult(stats);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve statistics from the database.");
            throw;
        }
    }

    [Function("GetSeasonByRecordsAsync")]
    public async Task<IActionResult> GetSeasonByRecordsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stats/season-by-record")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var records = await ReadRowsAsync(
                connection,
                """
                SELECT Season, Week, RosterId, Wins, Losses, Ties, PointsFor
                FROM dbo.Stats_SeasonByRecord
                ORDER BY Season DESC, Week DESC, RosterId;
                """,
                reader => new StatsSeasonByRecordResultModel
                {
                    Season = reader.GetString(0),
                    Week = reader.GetInt32(1),
                    RosterId = reader.GetInt32(2),
                    Wins = reader.GetInt32(3),
                    Losses = reader.GetInt32(4),
                    Ties = reader.GetInt32(5),
                    PointsFor = reader.GetDecimal(6)
                },
                cancellationToken);

            return new OkObjectResult(records);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve season-by-record statistics from the database.");
            throw;
        }
    }

    [Function("GetTradeParticipantsForStatsAsync")]
    public async Task<IActionResult> GetTradeParticipantsForStatsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stats/trades")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var trades = await ReadRowsAsync(
                connection,
                """
                SELECT ConsenterIdsJson
                FROM dbo.Transactions
                WHERE Type = N'trade'
                    AND ConsenterIdsJson IS NOT NULL
                ORDER BY Created;
                """,
                reader => new StatsTradeResultModel
                {
                    ConsenterIds = DeserializeJson<List<int>>(reader, 0) ?? []
                },
                cancellationToken);

            return new OkObjectResult(trades);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve trade statistics from the database.");
            throw;
        }
    }

    [Function("GetPlayoffBracketsForStatsAsync")]
    public async Task<IActionResult> GetPlayoffBracketsForStatsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stats/playoff-brackets")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var brackets = await ReadRowsAsync(
                connection,
                """
                SELECT Season, PlacementGame, Round, LoserId, WinnerId, Team1, Team2
                FROM dbo.PlayoffBrackets
                WHERE BracketType = N'Winners'
                ORDER BY TRY_CONVERT(INT, Season), Round, MatchId;
                """,
                reader => new StatsPlayoffBracketResultModel
                {
                    Season = reader.GetString(0),
                    PlacementGame = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    Round = reader.GetInt32(2),
                    LoserId = reader.IsDBNull(3) ? null : reader.GetInt32(3),
                    WinnerId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                    Team1 = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    Team2 = reader.IsDBNull(6) ? null : reader.GetInt32(6)
                },
                cancellationToken);

            return new OkObjectResult(brackets);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve playoff bracket statistics from the database.");
            throw;
        }
    }

    private static async Task<List<T>> ReadRowsAsync<T>(
        SqlConnection connection,
        string sql,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static string? GetNullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static T? DeserializeJson<T>(SqlDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return default;
        }

        var json = reader.GetString(ordinal);
        return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json);
    }
}
