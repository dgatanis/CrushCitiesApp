using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;
using Shared.Models;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public sealed class RostersDataFunctions(
    IConfiguration configuration,
    ILogger<RostersDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<RostersDataFunctions> _logger = logger;

    [Function("GetRostersFromDatabaseAsync")]
    public async Task<IActionResult> GetRostersFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "rosters")] HttpRequest request,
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
            var rosters = await _cache.GetOrSetAsync(
                "rosters",
                token => LoadRostersAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(rosters);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve rosters from the database.");
            throw;
        }
    }

    private static async Task<List<RostersModel>> LoadRostersAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            var leagueId = await CurrentLeagueResolver.GetCurrentLeagueIdAsync(connectionString, cancellationToken);

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await using var command = StoredProcedureCommand.Create(connection, "dbo.GetRostersByLeague");
            command.Parameters.Add("@LeagueId", System.Data.SqlDbType.NVarChar, 64).Value = leagueId;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var rosters = new List<RostersModel>();
            while (await reader.ReadAsync(cancellationToken))
            {
                rosters.Add(new RostersModel
                {
                    LeagueId = reader.GetString(0),
                    RosterId = reader.GetInt32(1),
                    Starters = DeserializeJson<List<string>>(reader, 2),
                    Settings = DeserializeJson<RosterSettingsModel>(reader, 3),
                    Reserve = DeserializeJson<List<string>>(reader, 4),
                    Players = DeserializeJson<List<string>>(reader, 5),
                    OwnerId = reader.IsDBNull(6) ? null : reader.GetString(6),
                    Taxi = DeserializeJson<List<string>>(reader, 7),
                    Metadata = DeserializeJson<Dictionary<string, string>>(reader, 8)
                });
            }

            return rosters;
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
