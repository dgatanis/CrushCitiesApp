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

public sealed class LeaguesDataFunctions(
    IConfiguration configuration,
    ILogger<LeaguesDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<LeaguesDataFunctions> _logger = logger;

    [Function("GetLeaguesFromDatabaseAsync")]
    public async Task<IActionResult> GetLeaguesFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "leagues")] HttpRequest request,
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
            var leagues = await _cache.GetOrSetAsync(
                "leagues",
                token => LoadLeaguesAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(leagues);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve leagues from the database.");
            throw;
        }
    }

    private static async Task<List<LeagueModel>> LoadLeaguesAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var leagues = await ReadRowsAsync(
                connection,
                "dbo.GetLeagues",
                reader => new LeagueModel
                {
                    LeagueId = reader.GetString(0),
                    Name = GetNullableString(reader, 1),
                    PreviousLeagueId = GetNullableString(reader, 2),
                    Season = GetNullableString(reader, 3),
                    RosterPositions = DeserializeJson<List<string>>(reader, 4),
                    Settings = DeserializeJson<LeagueSettingsModel>(reader, 5)
                },
                cancellationToken);

            return leagues;
    }

    [Function("GetNFLStateFromDatabaseAsync")]
    public async Task<IActionResult> GetNFLStateFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "nfl-state")] HttpRequest request,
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
            var state = await _cache.GetOrSetAsync(
                "nfl-state",
                token => LoadNFLStateAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(state);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve NFL state from the database.");
            throw;
        }
    }

    private static async Task<NFLStateModel?> LoadNFLStateAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await using var command = StoredProcedureCommand.Create(connection, "dbo.GetLatestNFLState");
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            var state = new NFLStateModel
            {
                Week = reader.GetInt32(0),
                Leg = reader.GetInt32(1),
                Season = reader.GetString(2),
                SeasonType = GetNullableString(reader, 3),
                LeagueSeason = GetNullableString(reader, 4),
                PreviousSeason = GetNullableString(reader, 5),
                SeasonStartDate = GetNullableString(reader, 6),
                DisplayWeek = reader.GetInt32(7),
                LeagueCreateSeason = GetNullableString(reader, 8),
                SeasonHasScores = reader.GetBoolean(9)
            };

            return state;
    }

    private static async Task<List<T>> ReadRowsAsync<T>(
        SqlConnection connection,
        string procedureName,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var command = StoredProcedureCommand.Create(connection, procedureName);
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
