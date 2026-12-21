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
        const string sql = """
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC;
            """;

        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        var season = await command.ExecuteScalarAsync(cancellationToken);
        return season as string;
    }

    private static async Task UpsertLeaguesAsync(
        SqlConnection connection,
        IReadOnlyCollection<LeagueModel> leagues,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH LeaguePayload AS
            (
                SELECT
                    LeagueId,
                    Name,
                    Status,
                    MetadataJson,
                    SettingsJson,
                    Avatar,
                    CompanyId,
                    Shard,
                    Season,
                    SeasonType,
                    Sport,
                    ScoringSettingsJson,
                    LastMessageId,
                    LastAuthorAvatar,
                    LastAuthorDisplayName,
                    DraftId,
                    LastAuthorId,
                    LastAuthorIsBot,
                    LastMessageAttachment,
                    LastMessageTextMap,
                    LastMessageTime,
                    LastPinnedMessageId,
                    LastReadId,
                    PreviousLeagueId,
                    BracketId,
                    BracketOverridesId,
                    GroupId,
                    LoserBracketId,
                    LoserBracketOverridesId,
                    RosterPositionsJson,
                    TotalRosters
                FROM OPENJSON(@LeaguesJson)
                WITH
                (
                    LeagueId NVARCHAR(64) '$.league_id',
                    Name NVARCHAR(200) '$.name',
                    Status NVARCHAR(50) '$.status',
                    MetadataJson NVARCHAR(MAX) '$.metadata' AS JSON,
                    SettingsJson NVARCHAR(MAX) '$.settings' AS JSON,
                    Avatar NVARCHAR(500) '$.avatar',
                    CompanyId NVARCHAR(100) '$.company_id',
                    Shard INT '$.shard',
                    Season NVARCHAR(20) '$.season',
                    SeasonType NVARCHAR(50) '$.season_type',
                    Sport NVARCHAR(50) '$.sport',
                    ScoringSettingsJson NVARCHAR(MAX) '$.scoring_settings' AS JSON,
                    LastMessageId NVARCHAR(100) '$.last_message_id',
                    LastAuthorAvatar NVARCHAR(500) '$.last_author_avatar',
                    LastAuthorDisplayName NVARCHAR(200) '$.last_author_display_name',
                    DraftId NVARCHAR(64) '$.draft_id',
                    LastAuthorId NVARCHAR(64) '$.last_author_id',
                    LastAuthorIsBot BIT '$.last_author_is_bot',
                    LastMessageAttachment NVARCHAR(MAX) '$.last_message_attachment',
                    LastMessageTextMap NVARCHAR(MAX) '$.last_message_text_map',
                    LastMessageTime BIGINT '$.last_message_time',
                    LastPinnedMessageId NVARCHAR(100) '$.last_pinned_message_id',
                    LastReadId NVARCHAR(100) '$.last_read_id',
                    PreviousLeagueId NVARCHAR(64) '$.previous_league_id',
                    BracketId BIGINT '$.bracket_id',
                    BracketOverridesId BIGINT '$.bracket_overrides_id',
                    GroupId BIGINT '$.group_id',
                    LoserBracketId BIGINT '$.loser_bracket_id',
                    LoserBracketOverridesId BIGINT '$.loser_bracket_overrides_id',
                    RosterPositionsJson NVARCHAR(MAX) '$.roster_positions' AS JSON,
                    TotalRosters INT '$.total_rosters'
                )
            )
            MERGE dbo.Leagues WITH (HOLDLOCK) AS target
            USING LeaguePayload AS source
                ON target.LeagueId = source.LeagueId
            WHEN MATCHED THEN
                UPDATE SET
                    Name = source.Name,
                    Status = source.Status,
                    MetadataJson = source.MetadataJson,
                    SettingsJson = source.SettingsJson,
                    Avatar = source.Avatar,
                    CompanyId = source.CompanyId,
                    Shard = source.Shard,
                    Season = source.Season,
                    SeasonType = source.SeasonType,
                    Sport = source.Sport,
                    ScoringSettingsJson = source.ScoringSettingsJson,
                    LastMessageId = source.LastMessageId,
                    LastAuthorAvatar = source.LastAuthorAvatar,
                    LastAuthorDisplayName = source.LastAuthorDisplayName,
                    DraftId = source.DraftId,
                    LastAuthorId = source.LastAuthorId,
                    LastAuthorIsBot = source.LastAuthorIsBot,
                    LastMessageAttachment = source.LastMessageAttachment,
                    LastMessageTextMap = source.LastMessageTextMap,
                    LastMessageTime = source.LastMessageTime,
                    LastPinnedMessageId = source.LastPinnedMessageId,
                    LastReadId = source.LastReadId,
                    PreviousLeagueId = source.PreviousLeagueId,
                    BracketId = source.BracketId,
                    BracketOverridesId = source.BracketOverridesId,
                    GroupId = source.GroupId,
                    LoserBracketId = source.LoserBracketId,
                    LoserBracketOverridesId = source.LoserBracketOverridesId,
                    RosterPositionsJson = source.RosterPositionsJson,
                    TotalRosters = source.TotalRosters,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    LeagueId, Name, Status, MetadataJson, SettingsJson, Avatar,
                    CompanyId, Shard, Season, SeasonType, Sport, ScoringSettingsJson,
                    LastMessageId, LastAuthorAvatar, LastAuthorDisplayName, DraftId,
                    LastAuthorId, LastAuthorIsBot, LastMessageAttachment,
                    LastMessageTextMap, LastMessageTime, LastPinnedMessageId,
                    LastReadId, PreviousLeagueId, BracketId, BracketOverridesId,
                    GroupId, LoserBracketId, LoserBracketOverridesId,
                    RosterPositionsJson, TotalRosters, ModifiedDateUTC
                )
                VALUES
                (
                    source.LeagueId, source.Name, source.Status, source.MetadataJson,
                    source.SettingsJson, source.Avatar, source.CompanyId, source.Shard,
                    source.Season, source.SeasonType, source.Sport, source.ScoringSettingsJson,
                    source.LastMessageId, source.LastAuthorAvatar, source.LastAuthorDisplayName,
                    source.DraftId, source.LastAuthorId, source.LastAuthorIsBot,
                    source.LastMessageAttachment, source.LastMessageTextMap, source.LastMessageTime,
                    source.LastPinnedMessageId, source.LastReadId, source.PreviousLeagueId,
                    source.BracketId, source.BracketOverridesId, source.GroupId,
                    source.LoserBracketId, source.LoserBracketOverridesId,
                    source.RosterPositionsJson, source.TotalRosters, SYSUTCDATETIME()
                );
            """;

        var json = JsonSerializer.Serialize(leagues);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@LeaguesJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

}
