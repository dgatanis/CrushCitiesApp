using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class PlayersFunctionsAPI(HttpClient http) : IPlayersFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<PlayerLiteModel>> GetPlayersAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<PlayerLiteModel>>("players", cancellationToken)
            ?? throw new InvalidOperationException("The players response from Azure Functions was empty.");
    }
}
