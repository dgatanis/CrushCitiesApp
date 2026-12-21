using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class PlayoffBracketsSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<PlayoffBracketsSyncService> logger)
{
    private const string WinnersBracket = "Winners";
    private const string LosersBracket = "Losers";
    private const string ServiceName = "PlayoffBracketsSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<PlayoffBracketsSyncService> _logger = logger;

    public Task<(string LeagueId, int BracketCount)> SyncWinnersBracketAsync(
        CancellationToken cancellationToken = default) =>
        SyncBracketAsync(WinnersBracket, "winners_bracket", cancellationToken);

    public Task<(string LeagueId, int BracketCount)> SyncLosersBracketAsync(
        CancellationToken cancellationToken = default) =>
        SyncBracketAsync(LosersBracket, "losers_bracket", cancellationToken);

    private async Task<(string LeagueId, int BracketCount)> SyncBracketAsync(
        string bracketType,
        string endpoint,
        CancellationToken cancellationToken)
    {
        string? connectionString = null;
        string? targetLeagueId = null;
        string? targetSeason = null;

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var currentLeague = await GetCurrentLeagueAsync(connectionString, cancellationToken);
            targetLeagueId = currentLeague.LeagueId;
            targetSeason = currentLeague.Season;

            var client = _httpClientFactory.CreateClient("SleeperClient");
            var path = $"league/{Uri.EscapeDataString(targetLeagueId)}/{endpoint}";
            var brackets = await client.GetFromJsonAsync<List<PlayoffBracketsModel>>(path, cancellationToken)
                ?? throw new JsonException(
                    $"Sleeper's {bracketType.ToLowerInvariant()} bracket response for league '{targetLeagueId}' was empty.");

            if (brackets.Any(bracket => bracket is null))
            {
                throw new JsonException(
                    $"Sleeper returned a null matchup in the {bracketType.ToLowerInvariant()} bracket for league '{targetLeagueId}'.");
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertBracketsAsync(
                connection,
                targetLeagueId,
                targetSeason,
                bracketType,
                brackets,
                cancellationToken);

            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {brackets.Count} {bracketType.ToLowerInvariant()} bracket matchups for league '{targetLeagueId}' to dbo.PlayoffBrackets.",
                cancellationToken);

            return (targetLeagueId, brackets.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "{BracketType} bracket synchronization failed.", bracketType);

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize the {bracketType.ToLowerInvariant()} bracket for league '{targetLeagueId ?? "current"}' to dbo.PlayoffBrackets.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the PlayoffBracketsSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task<(string LeagueId, string Season)> GetCurrentLeagueAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (1) LeagueId, Season
            FROM dbo.Leagues
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC, LeagueId DESC;
            """;

        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("No current league ID and season were found in dbo.Leagues.");
        }

        return (reader.GetString(0), reader.GetString(1));
    }

    private static async Task UpsertBracketsAsync(
        SqlConnection connection,
        string leagueId,
        string season,
        string bracketType,
        IReadOnlyCollection<PlayoffBracketsModel> brackets,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH BracketPayload AS
            (
                SELECT
                    LeagueId,
                    Season,
                    BracketType,
                    PlacementGame,
                    MatchId,
                    Round,
                    LoserId,
                    WinnerId,
                    Team1,
                    Team2,
                    T1FromJson,
                    T2FromJson
                FROM OPENJSON(@BracketsJson)
                WITH
                (
                    LeagueId NVARCHAR(64) '$.LeagueId',
                    Season NVARCHAR(20) '$.Season',
                    BracketType NVARCHAR(20) '$.BracketType',
                    PlacementGame INT '$.PlacementGame',
                    MatchId INT '$.MatchId',
                    Round INT '$.Round',
                    LoserId INT '$.LoserId',
                    WinnerId INT '$.WinnerId',
                    Team1 INT '$.Team1',
                    Team2 INT '$.Team2',
                    T1FromJson NVARCHAR(MAX) '$.T1FromJson',
                    T2FromJson NVARCHAR(MAX) '$.T2FromJson'
                )
            )
            MERGE dbo.PlayoffBrackets WITH (HOLDLOCK) AS target
            USING BracketPayload AS source
                ON target.LeagueId = source.LeagueId
                AND target.Season = source.Season
                AND target.BracketType = source.BracketType
                AND target.MatchId = source.MatchId
            WHEN MATCHED THEN
                UPDATE SET
                    PlacementGame = source.PlacementGame,
                    Round = source.Round,
                    LoserId = source.LoserId,
                    WinnerId = source.WinnerId,
                    Team1 = source.Team1,
                    Team2 = source.Team2,
                    T1FromJson = source.T1FromJson,
                    T2FromJson = source.T2FromJson,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    LeagueId, Season, BracketType, PlacementGame, MatchId, Round,
                    LoserId, WinnerId, Team1, Team2, T1FromJson, T2FromJson,
                    ModifiedDateUTC
                )
                VALUES
                (
                    source.LeagueId, source.Season, source.BracketType,
                    source.PlacementGame, source.MatchId, source.Round,
                    source.LoserId, source.WinnerId, source.Team1, source.Team2,
                    source.T1FromJson, source.T2FromJson, SYSUTCDATETIME()
                );
            """;

        var payload = brackets.Select(bracket => new
        {
            LeagueId = leagueId,
            Season = season,
            BracketType = bracketType,
            bracket.PlacementGame,
            bracket.MatchId,
            bracket.Round,
            bracket.LoserId,
            bracket.WinnerId,
            bracket.Team1,
            bracket.Team2,
            T1FromJson = SerializeJson(bracket.T1From),
            T2FromJson = SerializeJson(bracket.T2From)
        });

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@BracketsJson", System.Data.SqlDbType.NVarChar, -1).Value =
            JsonSerializer.Serialize(payload);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string? SerializeJson<T>(T? value) =>
        value is null ? null : JsonSerializer.Serialize(value);
}
