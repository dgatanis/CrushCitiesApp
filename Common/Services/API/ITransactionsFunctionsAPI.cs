using Shared.Models;

namespace Shared.Services;

public interface ITransactionsFunctionsAPI
{
    Task<List<TransactionsModel>> GetTransactionsAsync(CancellationToken cancellationToken = default);
}
