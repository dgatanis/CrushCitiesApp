using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SleeperFunctions.Application;

public sealed class PlayerSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<PlayerSyncService> logger)
{
    private const int BatchSize = 250;
    private const string ServiceName = "PlayerSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<PlayerSyncService> _logger = logger;

    public async Task<int> SyncPlayersAsync(CancellationToken cancellationToken = default)
    {
        string? connectionString = null;
        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            var client = _httpClientFactory.CreateClient("SleeperClient");
            var response = await client.GetAsync("players/nfl", cancellationToken);
            response.EnsureSuccessStatusCode();

            await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var players = await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
            if (players.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("Sleeper's NFL players response was not a JSON object.");
            }

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var batch = new List<JsonObject>(BatchSize);
            var syncedCount = 0;

            foreach (var player in players.RootElement.EnumerateObject())
            {
                if (player.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var playerRow = JsonNode.Parse(player.Value.GetRawText())?.AsObject()
                    ?? throw new JsonException($"Player '{player.Name}' could not be parsed as a JSON object.");
                playerRow["PlayerKey"] = player.Name;
                batch.Add(playerRow);

                if (batch.Count == BatchSize)
                {
                    await UpsertBatchAsync(connection, batch, cancellationToken);
                    syncedCount += batch.Count;
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await UpsertBatchAsync(connection, batch, cancellationToken);
                syncedCount += batch.Count;
            }

            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {syncedCount} NFL player records to dbo.Players.",
                cancellationToken);

            return syncedCount;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Player synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize NFL player records to dbo.Players.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the PlayerSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task UpsertBatchAsync(
        SqlConnection connection,
        IReadOnlyCollection<JsonObject> players,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(players);
        await using var command = StoredProcedureCommand.Create(connection, "dbo.UpsertPlayers");
        command.Parameters.Add("@PlayersJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
