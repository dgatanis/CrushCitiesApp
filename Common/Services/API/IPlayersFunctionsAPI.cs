using Shared.Models;

namespace Shared.Services;

public interface IPlayersFunctionsAPI
{
    Task<List<PlayerLiteModel>> GetPlayersAsync(CancellationToken cancellationToken = default);
}
