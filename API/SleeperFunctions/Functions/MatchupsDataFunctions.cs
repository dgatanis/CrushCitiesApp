using System.Data;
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
    ILogger<MatchupsDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<MatchupsDataFunctions> _logger = logger;

    [Function("GetMatchupsFromDatabaseAsync")]
    public async Task<IActionResult> GetMatchupsFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "matchups")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var includeAll = false;
        if (request.Query.TryGetValue("includeAll", out var includeAllValue)
            && !bool.TryParse(includeAllValue.ToString(), out includeAll))
        {
            return new BadRequestObjectResult("includeAll must be true or false.");
        }

        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            var matchups = await _cache.GetOrSetAsync(
                includeAll ? "matchups:all" : "matchups",
                token => LoadMatchupsAsync(connectionString, includeAll, token),
                cancellationToken);

            return new OkObjectResult(matchups);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve matchups from the database.");
            throw;
        }
    }

    private static async Task<List<MatchupModel>> LoadMatchupsAsync(
        string connectionString,
        bool includeAll,
        CancellationToken cancellationToken)
    {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await using var command = StoredProcedureCommand.Create(connection, "dbo.GetStatsRelevantMatchups");
            if (includeAll)
            {
                command.Parameters.Add("@IncludeAll", SqlDbType.Bit).Value = true;
            }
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

            return matchups;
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
