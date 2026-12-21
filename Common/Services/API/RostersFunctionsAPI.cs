using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class RostersFunctionsAPI(HttpClient http) : IRostersFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<RostersModel>> GetRostersAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<RostersModel>>("rosters", cancellationToken)
            ?? throw new InvalidOperationException("The rosters response from Azure Functions was empty.");
    }
}
