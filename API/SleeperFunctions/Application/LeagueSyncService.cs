using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class LeagueSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<LeagueSyncService> logger)
{
    private const string ServiceName = "LeagueSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<LeagueSyncService> _logger = logger;

    public async Task<int> SyncLeaguesAsync(CancellationToken cancellationToken = default, string? season = null)
    {
        string? connectionString = null;
        var targetSeason = season?.Trim();

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var userId = _configuration["SleeperUserId"];
            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new InvalidOperationException(
                    "The Sleeper user ID is missing. Configure SleeperUserId in the Function App settings.");
            }

            if (string.IsNullOrWhiteSpace(targetSeason))
            {
                targetSeason = await GetLatestNFLStateSeasonAsync(connectionString, cancellationToken);
                if (string.IsNullOrWhiteSpace(targetSeason))
                {
                    throw new InvalidOperationException(
                        "No valid season was found in dbo.NFLState. Run the NFL state sync before synchronizing leagues.");
                }
            }
            else if (targetSeason.Length != 4 || !int.TryParse(targetSeason, out _))
            {
                throw new ArgumentException("The requested league season must be a four-digit year.", nameof(season));
            }

            var client = _httpClientFactory.CreateClient("SleeperClient");
            var path = $"user/{Uri.EscapeDataString(userId)}/leagues/nfl/{Uri.EscapeDataString(targetSeason)}";
            var leagues = await client.GetFromJsonAsync<List<LeagueModel>>(path, cancellationToken)
                ?? throw new JsonException($"Sleeper's league response for season '{targetSeason}' was empty.");
            leagues = leagues
                .Where(league => string.Equals(league.Name?.Trim(), "Crush Cities", StringComparison.Ordinal))
                .ToList();

            foreach (var league in leagues)
            {
                if (string.IsNullOrWhiteSpace(league.LeagueId))
                {
                    throw new JsonException($"Sleeper returned a league without an ID for season '{targetSeason}'.");
                }
            }

                    await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertLeaguesAsync(connection, leagues, cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {leagues.Count} Sleeper league records for season '{targetSeason}' to dbo.Leagues.",
                cancellationToken);

            return leagues.Count;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "League synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize Sleeper league records for season '{targetSeason ?? "current"}' to dbo.Leagues.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the LeagueSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task<string?> GetLatestNFLStateSeasonAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await using var command = StoredProcedureCommand.Create(connection, "dbo.GetLatestNFLStateSeason");
        var season = await command.ExecuteScalarAsync(cancellationToken);
        return season as string;
    }

    private static async Task UpsertLeaguesAsync(
        SqlConnection connection,
        IReadOnlyCollection<LeagueModel> leagues,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(leagues);
        await using var command = StoredProcedureCommand.Create(connection, "dbo.UpsertLeagues");
        command.Parameters.Add("@LeaguesJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

}
