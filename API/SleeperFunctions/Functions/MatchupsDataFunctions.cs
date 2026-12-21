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

public sealed class MatchupsDataFunctions(
    IConfiguration configuration,
    ILogger<MatchupsDataFunctions> logger)
{
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<MatchupsDataFunctions> _logger = logger;

    [Function("GetMatchupsFromDatabaseAsync")]
    public async Task<IActionResult> GetMatchupsFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "matchups")] HttpRequest request,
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

            const string sql = """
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
                FROM dbo.StatsRelevantMatchups
                ORDER BY
                    TRY_CONVERT(INT, Season) DESC,
                    TRY_CONVERT(INT, Week) DESC,
                    LeagueId,
                    MatchupId,
                    RosterId;
                """;

            await using var command = new SqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var matchups = new List<MatchupModel>();

            while (await reader.ReadAsync(cancellationToken))
            {
                matchups.Add(new MatchupModel
                {
                    LeagueId = reader.GetString(0),
                    Season = reader.GetString(1),
                    Week = reader.GetString(2),
                    RosterId = reader.GetInt32(3),
                    Points = reader.GetDouble(4),
                    Players = DeserializeJson<List<string>>(reader, 5),
                    CustomPoints = reader.IsDBNull(6) ? null : reader.GetDouble(6),
                    MatchupId = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                    Starters = DeserializeJson<List<string>>(reader, 8),
                    StartersPoints = DeserializeJson<List<double>>(reader, 9),
                    PlayersPoints = DeserializeJson<Dictionary<string, double>>(reader, 10)
                });
            }

            return new OkObjectResult(matchups);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve matchups from the database.");
            throw;
        }
    }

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
