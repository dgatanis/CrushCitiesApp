using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;
using Shared.Models;

namespace SleeperFunctions.Functions;

public sealed class PlayersDataFunctions(
    IConfiguration configuration,
    ILogger<PlayersDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<PlayersDataFunctions> _logger = logger;

    [Function("GetPlayersFromDatabaseAsync")]
    public async Task<IActionResult> GetPlayersFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "players")] HttpRequest request,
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
            var players = await _cache.GetOrSetAsync(
                "players",
                token => LoadPlayersAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(players);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve players from the database.");
            throw;
        }
    }

    private static async Task<List<PlayerLiteModel>> LoadPlayersAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await using var command = StoredProcedureCommand.Create(connection, "dbo.GetPlayers");
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var players = new List<PlayerLiteModel>();
            while (await reader.ReadAsync(cancellationToken))
            {
                players.Add(new PlayerLiteModel
                {
                    PlayerId = reader.GetString(0),
                    Position = GetNullableString(reader, 1),
                    Firstname = GetNullableString(reader, 2),
                    Lastname = GetNullableString(reader, 3),
                    Age = GetNullableInt32(reader, 4),
                    Team = GetNullableString(reader, 5),
                    Number = GetNullableInt32(reader, 6),
                    Height = GetNullableString(reader, 7),
                    Weight = GetNullableString(reader, 8),
                    YearsExp = GetNullableInt32(reader, 9),
                    RotowireId = GetNullableInt32(reader, 10),
                    College = GetNullableString(reader, 11),
                    SearchRank = GetNullableInt32(reader, 12),
                    InjuryStatus = GetNullableString(reader, 13),
                    InjuryBodyPart = GetNullableString(reader, 14)
                });
            }

            return players;
    }

    private static string? GetNullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static int? GetNullableInt32(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
}
