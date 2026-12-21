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

public sealed class TransactionsDataFunctions(
    IConfiguration configuration,
    ILogger<TransactionsDataFunctions> logger)
{
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<TransactionsDataFunctions> _logger = logger;

    [Function("GetTransactionsFromDatabaseAsync")]
    public async Task<IActionResult> GetTransactionsFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "transactions")] HttpRequest request,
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
                SELECT Status, Type, MetadataJson, Created, SettingsJson, Leg,
                    DraftPicksJson, Creator, TransactionId, AddsJson, DropsJson,
                    ConsenterIdsJson, RosterIdsJson, StatusUpdated, WaiverBudgetJson
                FROM dbo.Transactions
                ORDER BY Created DESC, TransactionId;
                """;

            await using var command = new SqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var transactions = new List<TransactionsModel>();
            while (await reader.ReadAsync(cancellationToken))
            {
                transactions.Add(new TransactionsModel
                {
                    Status = GetNullableString(reader, 0),
                    Type = GetNullableString(reader, 1),
                    Metadata = DeserializeJson<TransactionMetadataModel>(reader, 2),
                    Created = reader.GetInt64(3),
                    Settings = DeserializeJson<TransactionSettingsModel>(reader, 4),
                    Leg = reader.GetInt32(5),
                    DraftPicks = DeserializeJson<List<TransactionDraftPickModel>>(reader, 6),
                    Creator = GetNullableString(reader, 7),
                    TransactionId = reader.GetString(8),
                    Adds = DeserializeJson<Dictionary<string, int>>(reader, 9),
                    Drops = DeserializeJson<Dictionary<string, int>>(reader, 10),
                    ConsenterIds = DeserializeJson<List<int>>(reader, 11),
                    RosterIds = DeserializeJson<List<int>>(reader, 12),
                    StatusUpdated = reader.GetInt64(13),
                    WaiverBudget = DeserializeJson<List<TransactionWaiverBudgetModel>>(reader, 14)
                });
            }

            return new OkObjectResult(transactions);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve transactions from the database.");
            throw;
        }
    }

    private static string? GetNullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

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
