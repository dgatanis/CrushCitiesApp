using Microsoft.Data.SqlClient;

namespace SleeperFunctions.Application;

internal static class CurrentLeagueResolver
{
    private const string CurrentLeagueName = "Crush Cities";

    public static async Task<string> GetCurrentLeagueIdAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var season = await GetLatestNFLStateSeasonAsync(connectionString, cancellationToken);
        if (string.IsNullOrWhiteSpace(season))
        {
            throw new InvalidOperationException(
                "No valid season was found in dbo.NFLState. Run the NFL state sync before synchronizing league data.");
        }

        var currentLeagues = await GetCurrentLeagueIdsAsync(connectionString, season, cancellationToken);

        if (currentLeagues.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected one '{CurrentLeagueName}' league in dbo.Leagues for season '{season}', but found {currentLeagues.Count}.");
        }

        var leagueId = currentLeagues[0];
        if (string.IsNullOrWhiteSpace(leagueId))
        {
            throw new InvalidOperationException(
                $"The '{CurrentLeagueName}' league in dbo.Leagues has no ID for season '{season}'.");
        }

        return leagueId;
    }

    private static async Task<List<string?>> GetCurrentLeagueIdsAsync(
        string connectionString,
        string season,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT LeagueId
            FROM dbo.Leagues
            WHERE Season = @Season
                AND LTRIM(RTRIM(Name)) = @LeagueName;
            """;

        var leagueIds = new List<string?>();
        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Season", System.Data.SqlDbType.NVarChar, 20).Value = season;
        command.Parameters.Add("@LeagueName", System.Data.SqlDbType.NVarChar, 200).Value = CurrentLeagueName;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            leagueIds.Add(reader.IsDBNull(0) ? null : reader.GetString(0));
        }

        return leagueIds;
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
}
