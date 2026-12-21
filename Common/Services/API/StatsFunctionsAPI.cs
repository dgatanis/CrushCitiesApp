using System.Net.Http.Json;
using Shared.Models;

namespace Shared.Services;

public sealed class StatsFunctionsAPI(HttpClient http) : IStatsFunctionsAPI
{
    private readonly HttpClient _http = http;

    public async Task<StatsDashboardModel> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<StatsDashboardModel>("stats", cancellationToken)
            ?? throw new InvalidOperationException("The stats response from Azure Functions was empty.");
    }

    public async Task<List<StatsSeasonByRecordResultModel>> GetSeasonByRecordsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<StatsSeasonByRecordResultModel>>(
                "stats/season-by-record",
                cancellationToken)
            ?? throw new InvalidOperationException("The season-by-record response from Azure Functions was empty.");
    }

    public async Task<List<StatsTradeResultModel>> GetTradeParticipantsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<StatsTradeResultModel>>(
                "stats/trades",
                cancellationToken)
            ?? throw new InvalidOperationException("The trade statistics response from Azure Functions was empty.");
    }

    public async Task<List<StatsPlayoffBracketResultModel>> GetPlayoffBracketsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _http.GetFromJsonAsync<List<StatsPlayoffBracketResultModel>>(
                "stats/playoff-brackets",
                cancellationToken)
            ?? throw new InvalidOperationException("The playoff bracket response from Azure Functions was empty.");
    }
}
