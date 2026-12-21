using Shared.Models;

namespace Shared.Services;

public interface IDraftsFunctionsAPI
{
    Task<DraftsDatabaseResultModel> GetDraftDataAsync(CancellationToken cancellationToken = default);
}
