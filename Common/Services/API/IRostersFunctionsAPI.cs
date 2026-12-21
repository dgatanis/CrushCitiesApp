using Shared.Models;

namespace Shared.Services;

public interface IRostersFunctionsAPI
{
    Task<List<RostersModel>> GetRostersAsync(CancellationToken cancellationToken = default);
}
