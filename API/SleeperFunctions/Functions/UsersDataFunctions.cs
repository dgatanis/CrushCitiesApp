using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public sealed class UsersDataFunctions(
    IConfiguration configuration,
    ILogger<UsersDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<UsersDataFunctions> _logger = logger;

    [Function("GetUsersFromDatabaseAsync")]
    public async Task<IActionResult> GetUsersFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "users")] HttpRequest request,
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
            var users = await _cache.GetOrSetAsync(
                "users",
                token => LoadUsersAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(users);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve users from the database.");
            throw;
        }
    }

    private static async Task<List<UsersModel>> LoadUsersAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            var leagueId = await CurrentLeagueResolver.GetCurrentLeagueIdAsync(connectionString, cancellationToken);

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await using var command = StoredProcedureCommand.Create(connection, "dbo.GetUsersByLeague");
            command.Parameters.Add("@LeagueId", System.Data.SqlDbType.NVarChar, 64).Value = leagueId;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var users = new List<UsersModel>();
            while (await reader.ReadAsync(cancellationToken))
            {
                users.Add(new UsersModel
                {
                    LeagueId = reader.GetString(0),
                    UserId = reader.GetString(1),
                    Avatar = reader.IsDBNull(2) ? null : reader.GetString(2),
                    DisplayName = reader.IsDBNull(3) ? null : reader.GetString(3),
                    IsBot = reader.GetBoolean(4),
                    IsOwner = reader.IsDBNull(5) ? null : reader.GetBoolean(5),
                    Metadata = DeserializeJson<UserMetadataModel>(reader, 6),
                    Settings = DeserializeJsonElement(reader, 7)
                });
            }

            return users;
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

    private static JsonElement? DeserializeJsonElement(SqlDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        var json = reader.GetString(ordinal);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
