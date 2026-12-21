using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class DraftsFunctionsAPI(HttpClient http) : IDraftsFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<DraftsDatabaseResultModel> GetDraftDataAsync(
        CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<DraftsDatabaseResultModel>("drafts", cancellationToken)
            ?? throw new InvalidOperationException("The drafts response from Azure Functions was empty.");
    }
}
