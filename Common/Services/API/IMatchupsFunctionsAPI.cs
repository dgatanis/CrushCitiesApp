using Shared.Models;

namespace Shared.Services;

public interface IMatchupsFunctionsAPI
{
    Task<List<MatchupModel>> GetMatchupsAsync(CancellationToken cancellationToken = default);
}
