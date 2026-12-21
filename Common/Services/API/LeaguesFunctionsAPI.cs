using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class LeaguesFunctionsAPI(HttpClient http) : ILeaguesFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<LeagueModel>> GetLeaguesAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<LeagueModel>>("leagues", cancellationToken)
            ?? throw new InvalidOperationException("The leagues response from Azure Functions was empty.");
    }

    public Task<NFLStateModel?> GetNFLStateAsync(CancellationToken cancellationToken = default) =>
        _http.GetFromJsonAsync<NFLStateModel>("nfl-state", cancellationToken);
}
