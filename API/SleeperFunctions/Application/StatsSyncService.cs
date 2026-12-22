using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SleeperFunctions.Application;

public sealed class StatsSyncService(
    IConfiguration configuration,
    ILogger<StatsSyncService> logger)
{
    private const string ServiceName = "StatsSyncService";

    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<StatsSyncService> _logger = logger;

    public Task<int> RefreshLowestScoringTeamsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LowestScoringTeams", "dbo.RefreshStatsLowestScoringTeams", cancellationToken);

    public Task<int> RefreshTopScoringTeamsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TopScoringTeams", "dbo.RefreshStatsTopScoringTeams", cancellationToken);

    public Task<int> RefreshLowestScoringStartersAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LowestScoringStarters", "dbo.RefreshStatsLowestScoringStarters", cancellationToken);

    public Task<int> RefreshTopScoringStartersAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TopScoringStarters", "dbo.RefreshStatsTopScoringStarters", cancellationToken);

    public Task<int> RefreshMostLowScoringWeeksAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_MostLowScoringWeeks", "dbo.RefreshStatsMostLowScoringWeeks", cancellationToken);

    public Task<int> RefreshMostHighScoringWeeksAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_MostHighScoringWeeks", "dbo.RefreshStatsMostHighScoringWeeks", cancellationToken);

    public Task<int> RefreshLargestMarginsVictoryAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LargestMarginsVictory", "dbo.RefreshStatsLargestMarginsVictory", cancellationToken);

    public Task<int> RefreshTightestMarginsVictoryAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TightestMarginsVictory", "dbo.RefreshStatsTightestMarginsVictory", cancellationToken);

    public Task<int> RefreshAllTimeRecordsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_AllTimeRecords", "dbo.RefreshStatsAllTimeRecords", cancellationToken);

    public Task<int> RefreshSeasonByRecordsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_SeasonByRecord", "dbo.RefreshStatsSeasonByRecord", cancellationToken);

    private async Task<int> RefreshTableAsync(
        string tableName,
        string procedureName,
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
            await using var transaction = connection.BeginTransaction();
            await using var command = StoredProcedureCommand.Create(connection, procedureName, transaction);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is not int rowCount)
            {
                throw new InvalidOperationException(
                    $"The refresh for dbo.{tableName} did not return the inserted row count.");
            }

            await transaction.CommitAsync(cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Refreshed dbo.{tableName} with {rowCount} records.",
                cancellationToken);

            _logger.LogInformation("Refreshed dbo.{TableName} with {RowCount} records.", tableName, rowCount);
            return rowCount;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to refresh dbo.{TableName}.", tableName);

            try
            {
                await CommonLogService.InsertLogAsync(
                    connectionString,
                    ServiceName,
                    $"Failed to refresh dbo.{tableName}.{Environment.NewLine}{exception}",
                    CancellationToken.None);
            }
            catch (Exception loggingException)
            {
                _logger.LogError(loggingException, "Failed to write the stats synchronization error log.");
            }

            throw;
        }
    }
}
