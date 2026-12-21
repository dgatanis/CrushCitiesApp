using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class TransactionsSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<TransactionsSyncService> logger)
{
    private const string ServiceName = "TransactionsSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<TransactionsSyncService> _logger = logger;

    public async Task<(string LeagueId, int Week, int TransactionCount)> SyncCurrentWeekAsync(
        CancellationToken cancellationToken = default)
    {
        string? connectionString = null;
        string? targetLeagueId = null;
        int? processingWeek = null;

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var currentTarget = await GetCurrentSyncTargetAsync(connectionString, cancellationToken);
            targetLeagueId = currentTarget.LeagueId;
            var week = currentTarget.Week;
            processingWeek = week;

            var transactionsById = new Dictionary<string, TransactionsModel>(StringComparer.OrdinalIgnoreCase);
            var client = _httpClientFactory.CreateClient("SleeperClient");
            var path = $"league/{Uri.EscapeDataString(targetLeagueId)}/transactions/{week}";
            var transactions = await client.GetFromJsonAsync<List<TransactionsModel>>(path, cancellationToken)
                ?? throw new JsonException($"Sleeper's transaction response for league '{targetLeagueId}' week {week} was empty.");

            foreach (var transaction in transactions)
            {
                if (transaction is null
                    || string.IsNullOrWhiteSpace(transaction.TransactionId)
                    || transaction.TransactionId.Length > 64)
                {
                    throw new JsonException(
                        $"Sleeper returned a transaction without a valid ID for league '{targetLeagueId}' week {week}.");
                }

                transactionsById[transaction.TransactionId] = transaction;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertTransactionsAsync(connection, transactionsById.Values.ToList(), cancellationToken);

            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {transactionsById.Count} transactions for league '{targetLeagueId}' week {week} to dbo.Transactions.",
                cancellationToken);

            return (targetLeagueId, week, transactionsById.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Transaction synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    var week = processingWeek?.ToString() ?? "current NFL week";
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize transactions for league '{targetLeagueId ?? "current"}' week {week} to dbo.Transactions.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the TransactionsSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task<(string LeagueId, int Week)> GetCurrentSyncTargetAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

        const string weekSql = """
            SELECT TOP (1) Week
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC;
            """;

        await using var weekCommand = new SqlCommand(weekSql, connection);
        var weekValue = await weekCommand.ExecuteScalarAsync(cancellationToken);
        if (weekValue is not int week)
        {
            throw new InvalidOperationException("No current NFL week was found in dbo.NFLState.");
        }

        const string leagueSql = """
            SELECT TOP (1) LeagueId
            FROM dbo.Leagues
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC, LeagueId DESC;
            """;

        await using var leagueCommand = new SqlCommand(leagueSql, connection);
        var leagueValue = await leagueCommand.ExecuteScalarAsync(cancellationToken);
        if (leagueValue is not string leagueId || string.IsNullOrWhiteSpace(leagueId))
        {
            throw new InvalidOperationException("No current league ID was found in dbo.Leagues.");
        }

        return (leagueId, week);
    }

    private static async Task UpsertTransactionsAsync(
        SqlConnection connection,
        IReadOnlyCollection<TransactionsModel> transactions,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH TransactionPayload AS
            (
                SELECT
                    TransactionId,
                    Status,
                    Type,
                    MetadataJson,
                    Created,
                    SettingsJson,
                    Leg,
                    DraftPicksJson,
                    Creator,
                    AddsJson,
                    DropsJson,
                    ConsenterIdsJson,
                    RosterIdsJson,
                    StatusUpdated,
                    WaiverBudgetJson
                FROM OPENJSON(@TransactionsJson)
                WITH
                (
                    TransactionId NVARCHAR(64) '$.transaction_id',
                    Status NVARCHAR(50) '$.status',
                    Type NVARCHAR(50) '$.type',
                    MetadataJson NVARCHAR(MAX) '$.metadata' AS JSON,
                    Created BIGINT '$.created',
                    SettingsJson NVARCHAR(MAX) '$.settings' AS JSON,
                    Leg INT '$.leg',
                    DraftPicksJson NVARCHAR(MAX) '$.draft_picks' AS JSON,
                    Creator NVARCHAR(64) '$.creator',
                    AddsJson NVARCHAR(MAX) '$.adds' AS JSON,
                    DropsJson NVARCHAR(MAX) '$.drops' AS JSON,
                    ConsenterIdsJson NVARCHAR(MAX) '$.consenter_ids' AS JSON,
                    RosterIdsJson NVARCHAR(MAX) '$.roster_ids' AS JSON,
                    StatusUpdated BIGINT '$.status_updated',
                    WaiverBudgetJson NVARCHAR(MAX) '$.waiver_budget' AS JSON
                )
            )
            MERGE dbo.Transactions WITH (HOLDLOCK) AS target
            USING TransactionPayload AS source
                ON target.TransactionId = source.TransactionId
            WHEN MATCHED THEN
                UPDATE SET
                    Status = source.Status,
                    Type = source.Type,
                    MetadataJson = source.MetadataJson,
                    Created = source.Created,
                    SettingsJson = source.SettingsJson,
                    Leg = source.Leg,
                    DraftPicksJson = source.DraftPicksJson,
                    Creator = source.Creator,
                    AddsJson = source.AddsJson,
                    DropsJson = source.DropsJson,
                    ConsenterIdsJson = source.ConsenterIdsJson,
                    RosterIdsJson = source.RosterIdsJson,
                    StatusUpdated = source.StatusUpdated,
                    WaiverBudgetJson = source.WaiverBudgetJson,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    TransactionId, Status, Type, MetadataJson, Created, SettingsJson,
                    Leg, DraftPicksJson, Creator, AddsJson, DropsJson, ConsenterIdsJson,
                    RosterIdsJson, StatusUpdated, WaiverBudgetJson, ModifiedDateUTC
                )
                VALUES
                (
                    source.TransactionId, source.Status, source.Type, source.MetadataJson,
                    source.Created, source.SettingsJson, source.Leg, source.DraftPicksJson,
                    source.Creator, source.AddsJson, source.DropsJson, source.ConsenterIdsJson,
                    source.RosterIdsJson, source.StatusUpdated, source.WaiverBudgetJson,
                    SYSUTCDATETIME()
                );
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@TransactionsJson", System.Data.SqlDbType.NVarChar, -1).Value =
            JsonSerializer.Serialize(transactions);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
