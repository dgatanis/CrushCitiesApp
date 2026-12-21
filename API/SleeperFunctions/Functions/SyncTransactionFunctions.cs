using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SleeperFunctions.Application;

namespace SleeperFunctions.Functions;

public class SyncTransactionFunctions(
    TransactionsSyncService transactionsSyncService,
    ILogger<SyncTransactionFunctions> logger)
{
    private readonly TransactionsSyncService _transactionsSyncService = transactionsSyncService;
    private readonly ILogger<SyncTransactionFunctions> _logger = logger;

    [Function("SyncTransactionsToDatabase")]
    public async Task SyncTransactionsToDatabase(
        [TimerTrigger("0 0 0,17 * * *")] TimerInfo timerInfo,
        CancellationToken cancellationToken)
    {
        var (leagueId, week, transactionCount) =
            await _transactionsSyncService.SyncCurrentWeekAsync(cancellationToken);
        _logger.LogInformation(
            "Synchronized {TransactionCount} transactions for league {LeagueId}, week {Week}, to dbo.Transactions.",
            transactionCount,
            leagueId,
            week);
    }
}