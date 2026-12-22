using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class NFLStateSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<NFLStateSyncService> logger)
{
    private const string ServiceName = "NFLStateSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<NFLStateSyncService> _logger = logger;

    public async Task<string> SyncNFLStateAsync(CancellationToken cancellationToken = default)
    {
        string? connectionString = null;
        string? season = null;

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var client = _httpClientFactory.CreateClient("SleeperClient");
            var state = await client.GetFromJsonAsync<NFLStateModel>("state/nfl", cancellationToken)
                ?? throw new JsonException("Sleeper's NFL state response was empty.");

            season = state.Season;
            if (string.IsNullOrWhiteSpace(season))
            {
                throw new JsonException("Sleeper's NFL state response did not contain a season.");
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertNFLStateAsync(connection, state, cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized NFL state for season '{season}' to dbo.NFLState.",
                cancellationToken);

            return season;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "NFL state synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize NFL state for season '{season ?? "unknown"}' to dbo.NFLState.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the NFLStateSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task UpsertNFLStateAsync(
        SqlConnection connection,
        NFLStateModel state,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(state);
        await using var command = StoredProcedureCommand.Create(connection, "dbo.UpsertNFLState");
        command.Parameters.Add("@StateJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

}
