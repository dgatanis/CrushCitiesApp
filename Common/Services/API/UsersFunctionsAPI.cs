using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class UsersFunctionsAPI(HttpClient http) : IUsersFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<List<UsersModel>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<UsersModel>>("users", cancellationToken)
            ?? throw new InvalidOperationException("The users response from Azure Functions was empty.");
    }
}
