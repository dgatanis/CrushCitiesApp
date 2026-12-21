using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Models;

namespace SleeperFunctions.Application;

public sealed class UserSyncService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<UserSyncService> logger)
{
    private const string ServiceName = "UserSyncService";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<UserSyncService> _logger = logger;

    public async Task<(string LeagueId, int UserCount)> SyncUsersAsync(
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

            var path = $"league/{Uri.EscapeDataString(targetLeagueId)}/users";
            using var response = await client.GetAsync(path, cancellationToken);
            response.EnsureSuccessStatusCode();

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (JsonNode.Parse(responseBody) is not JsonArray usersJson)
            {
                throw new JsonException($"Sleeper's user response for league '{targetLeagueId}' was not a JSON array.");
            }

            foreach (var userJson in usersJson)
            {
                if (userJson is not JsonObject userObject)
                {
                    throw new JsonException($"Sleeper returned an invalid user entry for league '{targetLeagueId}'.");
                }

                if (userObject["is_owner"] is null)
                {
                    userObject["is_owner"] = false;
                }
            }

            var users = JsonSerializer.Deserialize<List<UsersModel>>(usersJson.ToJsonString())
                ?? throw new JsonException($"Sleeper's user response for league '{targetLeagueId}' was empty.");

            foreach (var user in users)
            {
                if (user is null || string.IsNullOrWhiteSpace(user.UserId))
                {
                    throw new JsonException($"Sleeper returned a user without an ID for league '{targetLeagueId}'.");
                }

                user.LeagueId = targetLeagueId;
            }

            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await UpsertUsersAsync(connection, users, cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Successfully synchronized {users.Count} users for league '{targetLeagueId}' to dbo.Users.",
                cancellationToken);

            return (targetLeagueId, users.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "User synchronization failed.");

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                try
                {
                    await CommonLogService.InsertLogAsync(
                        connectionString,
                        ServiceName,
                        $"Failed to synchronize users for league '{targetLeagueId ?? "current"}' to dbo.Users.{Environment.NewLine}{exception}",
                        CancellationToken.None);
                }
                catch (Exception loggingException)
                {
                    _logger.LogError(loggingException, "Failed to write the UserSyncService error log to dbo.CommonLogs.");
                }
            }

            throw;
        }
    }

    private static async Task UpsertUsersAsync(
        SqlConnection connection,
        IReadOnlyCollection<UsersModel> users,
        CancellationToken cancellationToken)
    {
        const string sql = """
            ;WITH UserPayload AS
            (
                SELECT
                    LeagueId,
                    UserId,
                    Avatar,
                    DisplayName,
                    IsBot,
                    IsOwner,
                    MetadataJson,
                    SettingsJson
                FROM OPENJSON(@UsersJson)
                WITH
                (
                    LeagueId NVARCHAR(64) '$.league_id',
                    UserId NVARCHAR(64) '$.user_id',
                    Avatar NVARCHAR(500) '$.avatar',
                    DisplayName NVARCHAR(200) '$.display_name',
                    IsBot BIT '$.is_bot',
                    IsOwner BIT '$.is_owner',
                    MetadataJson NVARCHAR(MAX) '$.metadata' AS JSON,
                    SettingsJson NVARCHAR(MAX) '$.settings' AS JSON
                )
            )
            MERGE dbo.Users WITH (HOLDLOCK) AS target
            USING UserPayload AS source
                ON target.LeagueId = source.LeagueId
                AND target.UserId = source.UserId
            WHEN MATCHED THEN
                UPDATE SET
                    Avatar = source.Avatar,
                    DisplayName = source.DisplayName,
                    IsBot = source.IsBot,
                    IsOwner = source.IsOwner,
                    MetadataJson = source.MetadataJson,
                    SettingsJson = source.SettingsJson,
                    ModifiedDateUTC = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT
                (
                    LeagueId, UserId, Avatar, DisplayName, IsBot, IsOwner,
                    MetadataJson, SettingsJson, ModifiedDateUTC
                )
                VALUES
                (
                    source.LeagueId, source.UserId, source.Avatar, source.DisplayName,
                    source.IsBot, source.IsOwner, source.MetadataJson, source.SettingsJson,
                    SYSUTCDATETIME()
                );
            """;

        var json = JsonSerializer.Serialize(users);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@UsersJson", System.Data.SqlDbType.NVarChar, -1).Value = json;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

}
