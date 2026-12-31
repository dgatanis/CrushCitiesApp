using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class MatchupsFunctionsAPI(HttpClient http) : IMatchupsFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<MatchupModel>> GetMatchupsAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<MatchupModel>>("matchups", cancellationToken)
            ?? throw new InvalidOperationException("The matchups response from Azure Functions was empty.");
    }

    public async Task<List<MatchupModel>> GetAllMatchupsAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<MatchupModel>>("matchups?includeAll=true", cancellationToken)
            ?? throw new InvalidOperationException("The matchups response from Azure Functions was empty.");
    }
}
