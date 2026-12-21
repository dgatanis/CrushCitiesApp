using Shared.Models;

namespace Shared.Services;

public interface ILeaguesFunctionsAPI
{
    Task<List<LeagueModel>> GetLeaguesAsync(CancellationToken cancellationToken = default);
    Task<NFLStateModel?> GetNFLStateAsync(CancellationToken cancellationToken = default);
}
