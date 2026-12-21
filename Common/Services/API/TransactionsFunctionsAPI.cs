using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class TransactionsFunctionsAPI(HttpClient http) : ITransactionsFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<TransactionsModel>> GetTransactionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<TransactionsModel>>("transactions", cancellationToken)
            ?? throw new InvalidOperationException("The transactions response from Azure Functions was empty.");
    }
}
