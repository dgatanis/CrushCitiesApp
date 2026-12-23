using Microsoft.Data.SqlClient;

namespace SleeperFunctions.Application;

internal static class SqlConnectionRetry
{
    private static readonly SqlRetryLogicBaseProvider RetryProvider =
        SqlConfigurableRetryFactory.CreateExponentialRetryProvider(
            new SqlRetryLogicOption
            {
                NumberOfTries = 8,
                DeltaTime = TimeSpan.FromSeconds(2),
                MaxTimeInterval = TimeSpan.FromSeconds(10)
            });

    public static async Task OpenAsync(SqlConnection connection, CancellationToken cancellationToken)
    {

        connection.RetryLogicProvider = RetryProvider;

        try
        {
            await connection.OpenAsync(cancellationToken);
            return;
        }
        catch
        {
            throw;
        }
    }
}
