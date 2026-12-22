using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class RosterSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<RosterSyncService> logger)
{
    private const string ServiceName = "RosterSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<RosterSyncService> _logger = logger;

    public async Task<(string LeagueId, int RosterCount)> SyncRostersAsync(
        string? leagueId = null,
        CancellationToken cancellationToken = default)
    {
        string? connectionString = null;
        var targetLeagueId = leagueId?.Trim();

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var client = _httpClientFactory.CreateClient("SleeperClient");
            if (string.IsNullOrWhiteSpace(targetLeagueId))
            {
                targetLeagueId = await CurrentLeagueResolver.GetCurrentLeagueIdAsync(
                    connectionString,
                    cancellationToken);
            }

            if (targetLeagueId.Length > 64)
            {
                throw new ArgumentException("The league ID cannot exceed 64 characters.", nameof(leagueId));
            }

            var rosterPath = $"league/{Uri.EscapeDataString(targetLeagueId)}/rosters";
            var rosters = await client.GetFromJsonAsync<List<RostersModel>>(rosterPath, cancellationToken)
                ?? throw new JsonException($"Sleeper's roster response for league '{targetLeagueId}' was empty.");

            foreach (var roster in rosters)
            {
                if (roster is null)
                {
                    throw new JsonException($"Sleeper returned a null roster for league '{targetLeagueId}'.");
                }

                roster.LeagueId = targetLeagueId;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertRostersAsync(connection, rosters, cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {rosters.Count} rosters for league '{targetLeagueId}' to dbo.Rosters.",
                cancellationToken);

            return (targetLeagueId, rosters.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Roster synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize rosters for league '{targetLeagueId ?? "current"}' to dbo.Rosters.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the RosterSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task UpsertRostersAsync(
        SqlConnection connection,
        IReadOnlyCollection<RostersModel> rosters,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(rosters);
        await using var command = StoredProcedureCommand.Create(connection, "dbo.UpsertRosters");
        command.Parameters.Add("@RostersJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

}
