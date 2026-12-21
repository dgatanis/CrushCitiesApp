using Shared.Models;

namespace Shared.Services;

public interface IStatsFunctionsAPI
{
    Task<StatsDashboardModel> GetStatsAsync(CancellationToken cancellationToken = default);
    Task<List<StatsSeasonByRecordResultModel>> GetSeasonByRecordsAsync(CancellationToken cancellationToken = default);
    Task<List<StatsTradeResultModel>> GetTradeParticipantsAsync(CancellationToken cancellationToken = default);
    Task<List<StatsPlayoffBracketResultModel>> GetPlayoffBracketsAsync(CancellationToken cancellationToken = default);
}
