using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class DraftsSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<DraftsSyncService> logger)
{
    private const string ServiceName = "DraftsSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<DraftsSyncService> _logger = logger;

    public async Task<(string LeagueId, int DraftCount)> SyncDraftsAsync(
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

            var path = $"league/{Uri.EscapeDataString(targetLeagueId)}/drafts";
            var drafts = await client.GetFromJsonAsync<List<DraftsModel>>(path, cancellationToken)
                ?? throw new JsonException($"Sleeper's draft response for league '{targetLeagueId}' was empty.");
            
            foreach (var draft in drafts)
            {
                if (draft is null || string.IsNullOrWhiteSpace(draft.DraftId))
                {
                    throw new JsonException($"Sleeper returned a draft without an ID for league '{targetLeagueId}'.");
                }

                draft.LeagueId = targetLeagueId;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            foreach (var draft in drafts)
            {
                await UpsertDraftAsync(connection, draft, cancellationToken);
            }

            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {drafts.Count} drafts for league '{targetLeagueId}' to dbo.Drafts.",
                cancellationToken);

            return (targetLeagueId, drafts.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Draft synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize drafts for league '{targetLeagueId ?? "current"}' to dbo.Drafts.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the DraftsSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    public Task<(string DraftId, int PickCount)> SyncLatestDraftPicksAsync(
        CancellationToken cancellationToken = default) =>
        SyncDraftPicksCoreAsync(null, cancellationToken);

    public Task<(string DraftId, int PickCount)> SyncDraftPicksAsync(
        string? draftId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(draftId))
        {
            throw new ArgumentException("A draft ID is required for draft-pick backfills.", nameof(draftId));
        }

        return SyncDraftPicksCoreAsync(draftId, cancellationToken);
    }

    private async Task<(string DraftId, int PickCount)> SyncDraftPicksCoreAsync(
        string? draftId,
        CancellationToken cancellationToken)
    {
        string? connectionString = null;
        var targetDraftId = draftId?.Trim();
        string? targetLeagueId = null;

        try
        {
            connectionString = _configuration.GetConnectionString("DB");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
            }

            var client = _httpClientFactory.CreateClient("SleeperClient");
            if (string.IsNullOrWhiteSpace(targetDraftId))
            {
                targetLeagueId = await CurrentLeagueResolver.GetCurrentLeagueIdAsync(
                    connectionString,
                    cancellationToken);

                if (targetLeagueId.Length > 64)
                {
                    throw new InvalidOperationException("The resolved current league ID cannot exceed 64 characters.");
                }

                targetDraftId = await GetMostRecentDraftIdAsync(
                    connectionString,
                    targetLeagueId,
                    cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(targetDraftId))
            {
                throw new InvalidOperationException("A draft ID could not be resolved for draft-pick synchronization.");
            }

            if (targetDraftId.Length > 64)
            {
                throw new ArgumentException("The draft ID cannot exceed 64 characters.", nameof(draftId));
            }

            var picksPath = $"draft/{Uri.EscapeDataString(targetDraftId)}/picks";
            var picks = await client.GetFromJsonAsync<List<DraftPicksModel>>(picksPath, cancellationToken)
                ?? throw new JsonException($"Sleeper's draft-pick response for draft '{targetDraftId}' was empty.");

            foreach (var pick in picks)
            {
                if (pick is null)
                {
                    throw new JsonException($"Sleeper returned a null draft pick for draft '{targetDraftId}'.");
                }

                pick.DraftId = targetDraftId;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);

            await UpsertDraftPicksAsync(connection, picks, cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {picks.Count} picks for draft '{targetDraftId}' to dbo.DraftPicks.",
                cancellationToken);

            return (targetDraftId, picks.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Draft-pick synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize picks for draft '{targetDraftId ?? "latest"}' to dbo.DraftPicks.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the DraftsSyncService draft-pick error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task<string> GetMostRecentDraftIdAsync(
        string connectionString,
        string leagueId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (1) DraftId
            FROM dbo.Drafts
            WHERE LeagueId = @LeagueId
            ORDER BY Created DESC, DraftId DESC;
            """;

        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@LeagueId", System.Data.SqlDbType.NVarChar, 64).Value = leagueId;

        var result = await command.ExecuteScalarAsync(cancellationToken);
        if (result is not string latestDraftId || string.IsNullOrWhiteSpace(latestDraftId))
        {
            throw new InvalidOperationException($"No drafts were found in dbo.Drafts for league '{leagueId}'.");
        }

        return latestDraftId;
    }

    private static async Task UpsertDraftAsync(
        SqlConnection connection,
        DraftsModel draft,
        CancellationToken cancellationToken)
    {
        const string sql = """
            MERGE dbo.Drafts WITH (HOLDLOCK) AS target
            USING (SELECT @DraftId AS DraftId) AS source
                ON target.DraftId = source.DraftId
            WHEN MATCHED THEN
                UPDATE SET
                    Created = @Created,
                    CreatorsJson = @CreatorsJson,
                    DraftOrderJson = @DraftOrderJson,
                    LastMessageId = @LastMessageId,
                    LastMessageTime = @LastMessageTime,
                    LastPickedJson = @LastPickedJson,
                    LeagueId = @LeagueId,
                    MetadataJson = @MetadataJson,
                    Season = @Season,
                    SeasonType = @SeasonType,
                    SettingsJson = @SettingsJson,
                    Sport = @Sport,
                    StartTime = @StartTime,
                    Status = @Status,
                    Type = @Type,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    DraftId, Created, CreatorsJson, DraftOrderJson, LastMessageId,
                    LastMessageTime, LastPickedJson, LeagueId, MetadataJson, Season,
                    SeasonType, SettingsJson, Sport, StartTime, Status, Type,
                    ModifiedDateUTC
                )
                VALUES
                (
                    @DraftId, @Created, @CreatorsJson, @DraftOrderJson, @LastMessageId,
                    @LastMessageTime, @LastPickedJson, @LeagueId, @MetadataJson, @Season,
                    @SeasonType, @SettingsJson, @Sport, @StartTime, @Status, @Type,
                    SYSUTCDATETIME()
                );
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@DraftId", System.Data.SqlDbType.NVarChar, 64).Value = draft.DraftId!;
        command.Parameters.Add("@Created", System.Data.SqlDbType.BigInt).Value = draft.Created;
        command.Parameters.Add("@CreatorsJson", System.Data.SqlDbType.NVarChar, -1).Value = DbValue(SerializeJson(draft.Creators));
        command.Parameters.Add("@DraftOrderJson", System.Data.SqlDbType.NVarChar, -1).Value = DbValue(SerializeJson(draft.DraftOrder));
        command.Parameters.Add("@LastMessageId", System.Data.SqlDbType.NVarChar, 100).Value = DbValue(draft.LastMessageId);
        command.Parameters.Add("@LastMessageTime", System.Data.SqlDbType.BigInt).Value = DbValue(draft.LastMessageTime);
        command.Parameters.Add("@LastPickedJson", System.Data.SqlDbType.NVarChar, -1).Value = DbValue(draft.LastPicked?.GetRawText());
        command.Parameters.Add("@LeagueId", System.Data.SqlDbType.NVarChar, 64).Value = DbValue(draft.LeagueId);
        command.Parameters.Add("@MetadataJson", System.Data.SqlDbType.NVarChar, -1).Value = DbValue(SerializeJson(draft.Metadata));
        command.Parameters.Add("@Season", System.Data.SqlDbType.NVarChar, 20).Value = DbValue(draft.Season);
        command.Parameters.Add("@SeasonType", System.Data.SqlDbType.NVarChar, 50).Value = DbValue(draft.SeasonType);
        command.Parameters.Add("@SettingsJson", System.Data.SqlDbType.NVarChar, -1).Value = DbValue(SerializeJson(draft.Settings));
        command.Parameters.Add("@Sport", System.Data.SqlDbType.NVarChar, 50).Value = DbValue(draft.Sport);
        command.Parameters.Add("@StartTime", System.Data.SqlDbType.BigInt).Value = DbValue(draft.StartTime);
        command.Parameters.Add("@Status", System.Data.SqlDbType.NVarChar, 50).Value = DbValue(draft.Status);
        command.Parameters.Add("@Type", System.Data.SqlDbType.NVarChar, 50).Value = DbValue(draft.Type);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task UpsertDraftPicksAsync(
        SqlConnection connection,
        IReadOnlyCollection<DraftPicksModel> picks,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH DraftPickPayload AS
            (
                SELECT
                    DraftId,
                    PickNo,
                    DraftSlot,
                    IsKeeperJson,
                    MetadataJson,
                    PickedBy,
                    PlayerId,
                    ReactionsJson,
                    RosterId,
                    Round,
                    OriginalPickOwner
                FROM OPENJSON(@DraftPicksJson)
                WITH
                (
                    DraftId NVARCHAR(64) '$.DraftId',
                    PickNo INT '$.PickNo',
                    DraftSlot INT '$.DraftSlot',
                    IsKeeperJson NVARCHAR(MAX) '$.IsKeeperJson',
                    MetadataJson NVARCHAR(MAX) '$.MetadataJson',
                    PickedBy NVARCHAR(64) '$.PickedBy',
                    PlayerId NVARCHAR(64) '$.PlayerId',
                    ReactionsJson NVARCHAR(MAX) '$.ReactionsJson',
                    RosterId INT '$.RosterId',
                    Round INT '$.Round',
                    OriginalPickOwner NVARCHAR(64) '$.OriginalPickOwner'
                )
            )
            MERGE dbo.DraftPicks WITH (HOLDLOCK) AS target
            USING DraftPickPayload AS source
                ON target.DraftId = source.DraftId
                AND target.PickNo = source.PickNo
            WHEN MATCHED THEN
                UPDATE SET
                    DraftSlot = source.DraftSlot,
                    IsKeeperJson = source.IsKeeperJson,
                    MetadataJson = source.MetadataJson,
                    PickedBy = source.PickedBy,
                    PlayerId = source.PlayerId,
                    ReactionsJson = source.ReactionsJson,
                    RosterId = source.RosterId,
                    Round = source.Round,
                    OriginalPickOwner = source.OriginalPickOwner,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    DraftId, PickNo, DraftSlot, IsKeeperJson, MetadataJson,
                    PickedBy, PlayerId, ReactionsJson, RosterId, Round,
                    OriginalPickOwner, ModifiedDateUTC
                )
                VALUES
                (
                    source.DraftId, source.PickNo, source.DraftSlot,
                    source.IsKeeperJson, source.MetadataJson, source.PickedBy,
                    source.PlayerId, source.ReactionsJson, source.RosterId,
                    source.Round, source.OriginalPickOwner, SYSUTCDATETIME()
                );
            """;

        var payload = picks.Select(pick => new
        {
            pick.DraftId,
            pick.PickNo,
            pick.DraftSlot,
            IsKeeperJson = pick.IsKeeper?.GetRawText(),
            MetadataJson = SerializeJson(pick.Metadata),
            pick.PickedBy,
            pick.PlayerId,
            ReactionsJson = pick.Reactions?.GetRawText(),
            pick.RosterId,
            pick.Round,
            pick.OriginalPickOwner
        });

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@DraftPicksJson", System.Data.SqlDbType.NVarChar, -1).Value =
            JsonSerializer.Serialize(payload);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string? SerializeJson<T>(T? value) =>
        value is null ? null : JsonSerializer.Serialize(value);

    private static object DbValue(object? value) => value ?? DBNull.Value;
}
