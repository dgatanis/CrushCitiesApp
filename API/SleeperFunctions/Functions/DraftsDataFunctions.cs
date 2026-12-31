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

public sealed class DraftsDataFunctions(
    IConfiguration configuration,
    ILogger<DraftsDataFunctions> logger,
    ICacheService cache)
{
    private readonly ICacheService _cache = cache;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<DraftsDataFunctions> _logger = logger;

    [Function("GetDraftDataFromDatabaseAsync")]
    public async Task<IActionResult> GetDraftDataFromDatabaseAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "drafts")] HttpRequest request,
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
            var result = await _cache.GetOrSetAsync(
                "drafts",
                token => LoadDraftDataAsync(connectionString, token),
                cancellationToken);

            return new OkObjectResult(result);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve draft data from the database.");
            throw;
        }
    }

    private static async Task<DraftsDatabaseResultModel> LoadDraftDataAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            var drafts = await ReadRowsAsync(
                connection,
                "dbo.GetDrafts",
                reader => new DraftsModel
                {
                    DraftId = reader.GetString(0),
                    Created = reader.GetInt64(1),
                    Creators = DeserializeJson<List<string>>(reader, 2),
                    DraftOrder = DeserializeJson<Dictionary<string, int>>(reader, 3),
                    LastMessageId = GetNullableString(reader, 4),
                    LastMessageTime = reader.IsDBNull(5) ? null : reader.GetInt64(5),
                    LastPicked = DeserializeJsonElement(reader, 6),
                    LeagueId = GetNullableString(reader, 7),
                    Metadata = DeserializeJson<DraftMetadataModel>(reader, 8),
                    Season = GetNullableString(reader, 9),
                    SeasonType = GetNullableString(reader, 10),
                    Settings = DeserializeJson<DraftSettingsModel>(reader, 11),
                    Sport = GetNullableString(reader, 12),
                    StartTime = reader.IsDBNull(13) ? null : reader.GetInt64(13),
                    Status = GetNullableString(reader, 14),
                    Type = GetNullableString(reader, 15)
                },
                cancellationToken);

            var draftPicks = await ReadRowsAsync(
                connection,
                "dbo.GetDraftPicks",
                reader => new DraftPicksModel
                {
                    DraftId = reader.GetString(0),
                    DraftSlot = reader.GetInt32(1),
                    IsKeeper = DeserializeJsonElement(reader, 2),
                    Metadata = DeserializeJson<DraftPickMetadataModel>(reader, 3),
                    PickNo = reader.GetInt32(4),
                    PickedBy = GetNullableString(reader, 5),
                    PlayerId = GetNullableString(reader, 6),
                    Reactions = DeserializeJsonElement(reader, 7),
                    RosterId = reader.GetInt32(8),
                    Round = reader.GetInt32(9),
                    OriginalPickOwner = GetNullableString(reader, 10)
                },
                cancellationToken);

            var rookieRankings = await ReadRowsAsync(
                connection,
                "dbo.GetDraftRookieRankings",
                reader => new RookieRankingResponse(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4)),
                cancellationToken);

            return new DraftsDatabaseResultModel
            {
                Drafts = drafts,
                DraftPicks = draftPicks,
                RookieRankings = rookieRankings
            };
    }

    private static async Task<List<T>> ReadRowsAsync<T>(
        SqlConnection connection,
        string procedureName,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var command = StoredProcedureCommand.Create(connection, procedureName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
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
