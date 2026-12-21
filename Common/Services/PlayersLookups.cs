using Shared.Models;

namespace Shared.Services;

public sealed class PlayersLookups(IPlayersFunctionsAPI playersFunctionsAPI)
{
    private readonly IPlayersFunctionsAPI _playersFunctionsAPI = playersFunctionsAPI;
    private IReadOnlyDictionary<string, PlayerLiteModel> _playerById =
        new Dictionary<string, PlayerLiteModel>();
    private Task? _loadTask;
    private bool _playersLoaded;

    public IReadOnlyDictionary<string, PlayerLiteModel> PlayerById => _playerById;

    public async Task EnsureLoadedAsync()
    {
        if (_playersLoaded)
        {
            return;
        }

        var loadTask = _loadTask ??= LoadPlayersAsync();
        try
        {
            await loadTask;
        }
        catch
        {
            if (ReferenceEquals(_loadTask, loadTask))
            {
                _loadTask = null;
            }

            throw;
        }
    }

    public string GetNFLTeamImageUrl(string? teamAbbreviation)
    {
        if (string.IsNullOrWhiteSpace(teamAbbreviation)
            || string.Equals(teamAbbreviation, "FA", StringComparison.OrdinalIgnoreCase))
        {
            return "/images/question-mark.png";
        }

        return $"https://sleepercdn.com/images/team_logos/nfl/{teamAbbreviation.ToLowerInvariant()}.png";
    }

    private async Task LoadPlayersAsync()
    {
        var players = await _playersFunctionsAPI.GetPlayersAsync();
        _playerById = players
            .Where(player => !string.IsNullOrWhiteSpace(player.PlayerId))
            .ToDictionary(player => player.PlayerId!, player => player);
        _playersLoaded = true;
    }
}
