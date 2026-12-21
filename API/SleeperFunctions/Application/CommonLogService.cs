using Microsoft.Data.SqlClient;

namespace SleeperFunctions.Application;

public static class CommonLogService
{
    public static async Task InsertLogAsync(
        SqlConnection connection,
        string serviceName,
        string logs,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.CommonLogs (LogDateUTC, ServiceName, Logs)
            VALUES (GETUTCDATE(), @ServiceName, @Logs);
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@ServiceName", System.Data.SqlDbType.NVarChar, 100).Value = serviceName;
        command.Parameters.Add("@Logs", System.Data.SqlDbType.NVarChar, -1).Value = logs;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task InsertLogAsync(
        string connectionString,
        string serviceName,
        string logs,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
        await InsertLogAsync(connection, serviceName, logs, cancellationToken);
    }
}
