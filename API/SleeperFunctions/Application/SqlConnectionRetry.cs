using Microsoft.Data.SqlClient;

namespace SleeperFunctions.Application;

internal static class SqlConnectionRetry
{
    private const int MaxAttempts = 9;
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(15)
    ];

    public static async Task OpenAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await connection.OpenAsync(cancellationToken);
                return;
            }
            catch (SqlException exception) when (exception.IsTransient && attempt < MaxAttempts)
            {
                connection.Close();
                var delayIndex = Math.Min(attempt - 1, RetryDelays.Length - 1);
                await Task.Delay(RetryDelays[delayIndex], cancellationToken);
            }
        }
    }
}
