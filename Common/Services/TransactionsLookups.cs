using Shared.Models;

namespace Shared.Services;

public sealed class TransactionsLookups(ITransactionsFunctionsAPI transactionsFunctionsAPI)
{
    private readonly ITransactionsFunctionsAPI _transactionsFunctionsAPI = transactionsFunctionsAPI;
    private IReadOnlyList<TransactionsModel> _transactions = Array.Empty<TransactionsModel>();
    private Task? _loadTask;
    private bool _transactionsLoaded;

    public IReadOnlyList<TransactionsModel> Transactions => _transactions;

    public async Task EnsureLoadedAsync()
    {
        if (_transactionsLoaded)
        {
            return;
        }

        var loadTask = _loadTask ??= LoadTransactionsAsync();
        try
        {
            await loadTask;
        }
        catch
        {
            if (ReferenceEquals(_loadTask, loadTask))
            {
                _loadTask = null;
            }

            throw;
        }
    }

    public IReadOnlyList<TransactionsModel> GetFilteredTransactionsData(string[] types)
    {
        if (types is null || types.Length == 0)
        {
            return Transactions;
        }

        return Transactions
            .Where(transaction => types.Contains(transaction.Type))
            .OrderByDescending(transaction => transaction.Created)
            .ToList();
    }

    private async Task LoadTransactionsAsync()
    {
        _transactions = await _transactionsFunctionsAPI.GetTransactionsAsync();
        _transactionsLoaded = true;
    }
}
