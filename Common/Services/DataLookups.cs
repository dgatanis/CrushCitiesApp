using Shared.Models;

namespace Shared.Services;

public sealed class DataLookups(
    IRostersFunctionsAPI rostersFunctionsAPI,
    IUsersFunctionsAPI usersFunctionsAPI,
    INormalizer normalizer)
{
    private readonly IRostersFunctionsAPI _rostersFunctionsAPI = rostersFunctionsAPI;
    private readonly IUsersFunctionsAPI _usersFunctionsAPI = usersFunctionsAPI;
    private readonly INormalizer _normalizer = normalizer;
    private readonly Dictionary<int, string> _teamNameByRosterId = new();
    private readonly Dictionary<int, string> _ownerIdByRosterId = new();
    private readonly Dictionary<string, string> _ownerAvatarByUserId = new();
    private readonly Dictionary<(int RosterId, string PlayerId), string> _playerNicknameByRosterId = new();
    private IReadOnlyList<RostersModel> _rosters = Array.Empty<RostersModel>();
    private Task? _loadTeamsTask;
    private bool _teamsLoaded;

    public IReadOnlyList<RostersModel> Rosters => _rosters;

    public async Task LoadTeamsAsync()
    {
        if (_teamsLoaded)
        {
            return;
        }

        var loadTask = _loadTeamsTask ??= LoadTeamsCoreAsync();
        try
        {
            await loadTask;
        }
        catch
        {
            if (ReferenceEquals(_loadTeamsTask, loadTask))
            {
                _loadTeamsTask = null;
            }

            throw;
        }
    }

    public string GetTeamName(int rosterId) =>
        _teamNameByRosterId.TryGetValue(rosterId, out var teamName)
            ? teamName
            : $"Roster {rosterId}";

    public string? GetOwnerId(int rosterId) =>
        _ownerIdByRosterId.TryGetValue(rosterId, out var ownerId) ? ownerId : null;

    public string GetOwnerAvatar(string? ownerId) =>
        !string.IsNullOrWhiteSpace(ownerId)
        && _ownerAvatarByUserId.TryGetValue(ownerId, out var avatar)
            ? avatar
            : "/images/question-mark.png";

    public string GetPlayerNickname(int rosterId, string? playerId) =>
        !string.IsNullOrWhiteSpace(playerId)
        && _playerNicknameByRosterId.TryGetValue((rosterId, playerId), out var nickname)
            ? nickname
            : "";

    private async Task LoadTeamsCoreAsync()
    {
        var rostersTask = _rostersFunctionsAPI.GetRostersAsync();
        var usersTask = _usersFunctionsAPI.GetUsersAsync();
        await Task.WhenAll(rostersTask, usersTask);
        var users = _normalizer.NormalizeUsers(await usersTask);
        var rosters = _normalizer.NormalizeRosters(await rostersTask);
        var usersById = users
            .Where(user => !string.IsNullOrWhiteSpace(user.UserId))
            .ToDictionary(user => user.UserId!, user => user);

        _teamNameByRosterId.Clear();
        _ownerIdByRosterId.Clear();
        _ownerAvatarByUserId.Clear();
        _playerNicknameByRosterId.Clear();
        foreach (var user in usersById.Values)
        {
            var metadataAvatar = user.Metadata?.Avatar;
            var avatar = !string.IsNullOrWhiteSpace(metadataAvatar)
                ? metadataAvatar
                : !string.IsNullOrWhiteSpace(user.Avatar)
                    ? $"https://sleepercdn.com/avatars/thumbs/{user.Avatar}"
                    : "/images/question-mark.png";
            _ownerAvatarByUserId[user.UserId!] = avatar;
        }

        foreach (var roster in rosters)
        {
            if (!string.IsNullOrWhiteSpace(roster.OwnerId))
            {
                _ownerIdByRosterId[roster.RosterId] = roster.OwnerId;
            }

            var teamName = !string.IsNullOrWhiteSpace(roster.OwnerId)
                && usersById.TryGetValue(roster.OwnerId, out var user)
                    ? user.Metadata?.TeamName
                    : null;
            _teamNameByRosterId[roster.RosterId] = string.IsNullOrWhiteSpace(teamName)
                ? $"Roster {roster.RosterId}"
                : teamName;

            if (roster.Metadata is null)
            {
                continue;
            }

            foreach (var metadataEntry in roster.Metadata)
            {
                if (!metadataEntry.Key.StartsWith("p_nick_", StringComparison.Ordinal))
                {
                    continue;
                }

                var playerId = metadataEntry.Key.Substring("p_nick_".Length);
                if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrEmpty(metadataEntry.Value))
                {
                    continue;
                }

                _playerNicknameByRosterId[(roster.RosterId, playerId)] = metadataEntry.Value;
            }
        }

        _rosters = rosters;
        _teamsLoaded = true;
    }
}
