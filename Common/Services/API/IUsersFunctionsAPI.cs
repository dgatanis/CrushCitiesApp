using Shared.Models;

namespace Shared.Services;

public interface IUsersFunctionsAPI
{
    Task<List<UsersModel>> GetUsersAsync(CancellationToken cancellationToken = default);
}
