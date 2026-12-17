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
            await connection.OpenAsync(cancellationToken);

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

            await InsertLogAsync(
                connection,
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
                    await InsertLogAsync(
                        connectionString,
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

    private static async Task InsertLogAsync(
        SqlConnection connection,
        string logs,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.CommonLogs (LogDateUTC, ServiceName, Logs)
            VALUES (GETUTCDATE(), @ServiceName, @Logs);
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@ServiceName", System.Data.SqlDbType.NVarChar, 100).Value = ServiceName;
        command.Parameters.Add("@Logs", System.Data.SqlDbType.NVarChar, -1).Value = logs;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertLogAsync(
        string connectionString,
        string logs,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await InsertLogAsync(connection, logs, cancellationToken);
    }

    private static async Task UpsertBatchAsync(
        SqlConnection connection,
        IReadOnlyCollection<JsonObject> players,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH PlayerPayload AS
            (
                SELECT
                    COALESCE(NULLIF(player.PlayerId, N''), payload.PlayerKey) AS PlayerId,
                    player.SwishId,
                    player.InjuryNotes,
                    player.Number,
                    player.MetadataJson,
                    player.FantasyPositionsJson,
                    player.LastName,
                    player.FantasyDataId,
                    player.StatsId,
                    player.DepthChartOrder,
                    player.BirthState,
                    player.Active,
                    player.OddsjamId,
                    player.HighSchool,
                    player.DepthChartPosition,
                    player.PracticeDescription,
                    player.SearchFullName,
                    player.YearsExp,
                    player.Height,
                    player.NewsUpdated,
                    player.TeamChangedAt,
                    player.RotoworldId,
                    player.Status,
                    player.PlayerShard,
                    player.EspnId,
                    player.BirthDate,
                    player.InjuryStartDate,
                    player.YahooId,
                    player.Team,
                    player.PandascoreId,
                    player.GsisId,
                    player.BirthCountry,
                    player.SearchLastName,
                    player.FullName,
                    player.Weight,
                    player.Sport,
                    player.InjuryStatus,
                    player.RotowireId,
                    player.PracticeParticipation,
                    player.FirstName,
                    player.OptaId,
                    player.SportradarId,
                    player.InjuryBodyPart,
                    player.KalshiId,
                    player.SearchRank,
                    player.Position,
                    player.CompetitionsJson,
                    player.Age,
                    player.Hashtag,
                    player.College,
                    player.SearchFirstName,
                    player.BirthCity
                FROM OPENJSON(@PlayersJson)
                WITH
                (
                    PlayerKey NVARCHAR(64) '$.PlayerKey',
                    PlayerJson NVARCHAR(MAX) '$' AS JSON
                ) AS payload
                CROSS APPLY OPENJSON(payload.PlayerJson)
                WITH
                (
                    PlayerId NVARCHAR(64) '$.player_id',
                    SwishId INT '$.swish_id',
                    InjuryNotes NVARCHAR(MAX) '$.injury_notes',
                    Number INT '$.number',
                    MetadataJson NVARCHAR(MAX) '$.metadata' AS JSON,
                    FantasyPositionsJson NVARCHAR(MAX) '$.fantasy_positions' AS JSON,
                    LastName NVARCHAR(100) '$.last_name',
                    FantasyDataId INT '$.fantasy_data_id',
                    StatsId INT '$.stats_id',
                    DepthChartOrder INT '$.depth_chart_order',
                    BirthState NVARCHAR(100) '$.birth_state',
                    Active BIT '$.active',
                    OddsjamId NVARCHAR(100) '$.oddsjam_id',
                    HighSchool NVARCHAR(200) '$.high_school',
                    DepthChartPosition NVARCHAR(50) '$.depth_chart_position',
                    PracticeDescription NVARCHAR(MAX) '$.practice_description',
                    SearchFullName NVARCHAR(200) '$.search_full_name',
                    YearsExp INT '$.years_exp',
                    Height NVARCHAR(30) '$.height',
                    NewsUpdated BIGINT '$.news_updated',
                    TeamChangedAt BIGINT '$.team_changed_at',
                    RotoworldId INT '$.rotoworld_id',
                    Status NVARCHAR(50) '$.status',
                    PlayerShard NVARCHAR(100) '$.player_shard',
                    EspnId INT '$.espn_id',
                    BirthDate NVARCHAR(50) '$.birth_date',
                    InjuryStartDate NVARCHAR(50) '$.injury_start_date',
                    YahooId INT '$.yahoo_id',
                    Team NVARCHAR(50) '$.team',
                    PandascoreId INT '$.pandascore_id',
                    GsisId NVARCHAR(100) '$.gsis_id',
                    BirthCountry NVARCHAR(100) '$.birth_country',
                    SearchLastName NVARCHAR(100) '$.search_last_name',
                    FullName NVARCHAR(200) '$.full_name',
                    Weight NVARCHAR(30) '$.weight',
                    Sport NVARCHAR(50) '$.sport',
                    InjuryStatus NVARCHAR(50) '$.injury_status',
                    RotowireId INT '$.rotowire_id',
                    PracticeParticipation NVARCHAR(100) '$.practice_participation',
                    FirstName NVARCHAR(100) '$.first_name',
                    OptaId NVARCHAR(100) '$.opta_id',
                    SportradarId NVARCHAR(100) '$.sportradar_id',
                    InjuryBodyPart NVARCHAR(100) '$.injury_body_part',
                    KalshiId NVARCHAR(100) '$.kalshi_id',
                    SearchRank INT '$.search_rank',
                    Position NVARCHAR(50) '$.position',
                    CompetitionsJson NVARCHAR(MAX) '$.competitions' AS JSON,
                    Age INT '$.age',
                    Hashtag NVARCHAR(100) '$.hashtag',
                    College NVARCHAR(200) '$.college',
                    SearchFirstName NVARCHAR(100) '$.search_first_name',
                    BirthCity NVARCHAR(100) '$.birth_city'
                ) AS player
            )
            MERGE dbo.Players WITH (HOLDLOCK) AS target
            USING PlayerPayload AS source
                ON target.PlayerId = source.PlayerId
            WHEN MATCHED THEN
                UPDATE SET
                    SwishId = source.SwishId,
                    InjuryNotes = source.InjuryNotes,
                    Number = source.Number,
                    MetadataJson = source.MetadataJson,
                    FantasyPositionsJson = source.FantasyPositionsJson,
                    LastName = source.LastName,
                    FantasyDataId = source.FantasyDataId,
                    StatsId = source.StatsId,
                    DepthChartOrder = source.DepthChartOrder,
                    BirthState = source.BirthState,
                    Active = source.Active,
                    OddsjamId = source.OddsjamId,
                    HighSchool = source.HighSchool,
                    DepthChartPosition = source.DepthChartPosition,
                    PracticeDescription = source.PracticeDescription,
                    SearchFullName = source.SearchFullName,
                    YearsExp = source.YearsExp,
                    Height = source.Height,
                    NewsUpdated = source.NewsUpdated,
                    TeamChangedAt = source.TeamChangedAt,
                    RotoworldId = source.RotoworldId,
                    Status = source.Status,
                    PlayerShard = source.PlayerShard,
                    EspnId = source.EspnId,
                    BirthDate = source.BirthDate,
                    InjuryStartDate = source.InjuryStartDate,
                    YahooId = source.YahooId,
                    Team = source.Team,
                    PandascoreId = source.PandascoreId,
                    GsisId = source.GsisId,
                    BirthCountry = source.BirthCountry,
                    SearchLastName = source.SearchLastName,
                    FullName = source.FullName,
                    Weight = source.Weight,
                    Sport = source.Sport,
                    InjuryStatus = source.InjuryStatus,
                    RotowireId = source.RotowireId,
                    PracticeParticipation = source.PracticeParticipation,
                    FirstName = source.FirstName,
                    OptaId = source.OptaId,
                    SportradarId = source.SportradarId,
                    InjuryBodyPart = source.InjuryBodyPart,
                    KalshiId = source.KalshiId,
                    SearchRank = source.SearchRank,
                    Position = source.Position,
                    CompetitionsJson = source.CompetitionsJson,
                    Age = source.Age,
                    Hashtag = source.Hashtag,
                    College = source.College,
                    SearchFirstName = source.SearchFirstName,
                    BirthCity = source.BirthCity
            WHEN NOT MATCHED THEN
                INSERT
                (
                    PlayerId, SwishId, InjuryNotes, Number, MetadataJson,
                    FantasyPositionsJson, LastName, FantasyDataId, StatsId,
                    DepthChartOrder, BirthState, Active, OddsjamId, HighSchool,
                    DepthChartPosition, PracticeDescription, SearchFullName,
                    YearsExp, Height, NewsUpdated, TeamChangedAt, RotoworldId,
                    Status, PlayerShard, EspnId, BirthDate, InjuryStartDate,
                    YahooId, Team, PandascoreId, GsisId, BirthCountry,
                    SearchLastName, FullName, Weight, Sport, InjuryStatus,
                    RotowireId, PracticeParticipation, FirstName, OptaId,
                    SportradarId, InjuryBodyPart, KalshiId, SearchRank, Position,
                    CompetitionsJson, Age, Hashtag, College, SearchFirstName, BirthCity
                )
                VALUES
                (
                    source.PlayerId, source.SwishId, source.InjuryNotes, source.Number,
                    source.MetadataJson, source.FantasyPositionsJson, source.LastName,
                    source.FantasyDataId, source.StatsId, source.DepthChartOrder,
                    source.BirthState, source.Active, source.OddsjamId, source.HighSchool,
                    source.DepthChartPosition, source.PracticeDescription, source.SearchFullName,
                    source.YearsExp, source.Height, source.NewsUpdated, source.TeamChangedAt,
                    source.RotoworldId, source.Status, source.PlayerShard, source.EspnId,
                    source.BirthDate, source.InjuryStartDate, source.YahooId, source.Team,
                    source.PandascoreId, source.GsisId, source.BirthCountry, source.SearchLastName,
                    source.FullName, source.Weight, source.Sport, source.InjuryStatus,
                    source.RotowireId, source.PracticeParticipation, source.FirstName, source.OptaId,
                    source.SportradarId, source.InjuryBodyPart, source.KalshiId, source.SearchRank,
                    source.Position, source.CompetitionsJson, source.Age, source.Hashtag,
                    source.College, source.SearchFirstName, source.BirthCity
                );
            """;

        var json = JsonSerializer.Serialize(players);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@PlayersJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
