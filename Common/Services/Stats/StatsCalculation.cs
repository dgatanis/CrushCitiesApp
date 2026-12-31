using Shared.Models;

namespace Shared.Services;

public static class StatsCalculation
{
    public static TeamStatsResult CalculateTeamStats(
        StatsDashboardModel dashboard,
        IEnumerable<StatsSeasonByRecordResultModel> seasonRecordRows,
        IEnumerable<MatchupModel> matchups,
        IEnumerable<StatsTradeResultModel> trades,
        IEnumerable<StatsPlayoffBracketResultModel> playoffBrackets,
        IEnumerable<LeagueModel> leagues)
    {
        var seasonRecords = seasonRecordRows.ToList();
        var matchupRows = matchups.ToList();
        var tradeRows = trades.ToList();
        var playoffRows = playoffBrackets.ToList();
        var leagueRows = leagues.ToList();
        var headToHead = CalculateHeadToHead(matchupRows);

        return new TeamStatsResult(
            GetChampionshipCounts(playoffRows),
            GetFinalsAppearances(playoffRows),
            GetPlayoffAppearances(playoffRows),
            GetLastPlaceFinishes(seasonRecords, leagueRows),
            GetMostTradedWith(tradeRows),
            GetTradeCounts(tradeRows),
            dashboard.MostLowScoringWeeks.ToDictionary(row => row.RosterId, row => row.ScoringWeeks),
            dashboard.MostHighScoringWeeks.ToDictionary(row => row.RosterId, row => row.ScoringWeeks),
            headToHead.MostLossesAgainst,
            headToHead.MostWinsAgainst,
            headToHead.Records,
            GetEndOfSeasonFinishes(seasonRecords, leagueRows));
    }

    public static Dictionary<string, SeasonRecord> BuildRecordsBySeason(
        IEnumerable<StatsSeasonByRecordResultModel> rows)
    {
        var recordsBySeason = new Dictionary<string, SeasonRecord>();

        foreach (var seasonGroup in rows.GroupBy(row => row.Season))
        {
            var seasonRecord = new SeasonRecord(seasonGroup.Key);
            foreach (var weekGroup in seasonGroup.GroupBy(row => row.Week))
            {
                var weekRecord = new WeekRecord(weekGroup.Key);
                foreach (var row in weekGroup)
                {
                    weekRecord.ByRoster[row.RosterId] = new Record
                    {
                        Wins = row.Wins,
                        Losses = row.Losses,
                        Ties = row.Ties,
                        PointsFor = row.PointsFor.ToString("0.00")
                    };
                }

                seasonRecord.WeeksByNumber[weekGroup.Key] = weekRecord;
            }

            recordsBySeason[seasonGroup.Key] = seasonRecord;
        }

        return recordsBySeason;
    }

    public static int? GetWinnerRosterId(IEnumerable<MatchupModel> teams)
    {
        var ordered = teams.OrderByDescending(team => team.Points).ToList();
        if (ordered.Count == 0)
        {
            return null;
        }

        var topPoints = ordered[0].Points;
        return ordered.Count(team => team.Points == topPoints) > 1
            ? null
            : ordered[0].RosterId;
    }

    private static Dictionary<int, int> GetChampionshipCounts(
        IEnumerable<StatsPlayoffBracketResultModel> playoffBrackets)
    {
        var counts = new Dictionary<int, int>{};

        foreach (var bracket in playoffBrackets.Where(IsFinalsMatch))
        {
            var winnerId = bracket.WinnerId!.Value;
            counts[winnerId] = counts.GetValueOrDefault(winnerId) + 1;
        }

        return counts;
    }

    private static Dictionary<int, int> GetFinalsAppearances(
        IEnumerable<StatsPlayoffBracketResultModel> playoffBrackets)
    {
        var counts = new Dictionary<int, int>{};

        foreach (var bracket in playoffBrackets.Where(IsFinalsMatch))
        {
            var winnerId = bracket.WinnerId!.Value;
            var loserId = bracket.LoserId!.Value;
            counts[winnerId] = counts.GetValueOrDefault(winnerId) + 1;
            counts[loserId] = counts.GetValueOrDefault(loserId) + 1;
        }

        return counts;
    }

    private static Dictionary<int, int> GetPlayoffAppearances(
        IEnumerable<StatsPlayoffBracketResultModel> playoffBrackets)
    {
        var counts = new Dictionary<int, int>{};

        foreach (var seasonGroup in playoffBrackets
                     .Where(bracket => !string.IsNullOrWhiteSpace(bracket.Season))
                     .GroupBy(bracket => bracket.Season))
        {
            var rosterIds = new HashSet<int>();
            foreach (var bracket in seasonGroup.Where(bracket => bracket.WinnerId.HasValue))
            {
                if (bracket.Team1.HasValue)
                {
                    rosterIds.Add(bracket.Team1.Value);
                }

                if (bracket.Team2.HasValue)
                {
                    rosterIds.Add(bracket.Team2.Value);
                }
            }

            foreach (var rosterId in rosterIds)
            {
                counts[rosterId] = counts.GetValueOrDefault(rosterId) + 1;
            }
        }

        return counts;
    }

    private static bool IsFinalsMatch(StatsPlayoffBracketResultModel bracket) =>
        bracket.Round == 3
        && bracket.PlacementGame == 1
        && bracket.WinnerId.HasValue
        && bracket.LoserId.HasValue;

    private static Dictionary<int, int> GetLastPlaceFinishes(
        IReadOnlyCollection<StatsSeasonByRecordResultModel> seasonRecordRows,
        IReadOnlyCollection<LeagueModel> leagues)
    {
        var counts = new Dictionary<int, int>{};
        var playoffStartBySeason = GetPlayoffStartBySeason(leagues);

        foreach (var seasonGroup in seasonRecordRows.GroupBy(row => row.Season))
        {
            if (!playoffStartBySeason.TryGetValue(seasonGroup.Key, out var playoffStart)
                || playoffStart <= 1)
            {
                continue;
            }

            var bottomTeam = seasonGroup
                .Where(row => row.Week == playoffStart - 1)
                .OrderBy(row => row.Wins)
                .ThenBy(row => row.PointsFor)
                .FirstOrDefault();
            if (bottomTeam is not null)
            {
                counts[bottomTeam.RosterId] = counts.GetValueOrDefault(bottomTeam.RosterId) + 1;
            }
        }

        return counts;
    }

    private static Dictionary<int, int> GetMostTradedWith(IEnumerable<StatsTradeResultModel> trades)
    {
        var tradeCountsByPair = new Dictionary<(int Roster1, int Roster2), int>();
        foreach (var trade in trades)
        {
            if (trade.ConsenterIds.Count < 2)
            {
                continue;
            }

            var consenters = trade.ConsenterIds.Distinct().OrderBy(id => id).ToList();
            for (var first = 0; first < consenters.Count - 1; first++)
            {
                for (var second = first + 1; second < consenters.Count; second++)
                {
                    var pair = (consenters[first], consenters[second]);
                    tradeCountsByPair[pair] = tradeCountsByPair.GetValueOrDefault(pair) + 1;
                }
            }
        }

        var partnersByRoster = new Dictionary<int, Dictionary<int, int>>();
        foreach (var pair in tradeCountsByPair)
        {
            AddTradePartner(partnersByRoster, pair.Key.Roster1, pair.Key.Roster2, pair.Value);
            AddTradePartner(partnersByRoster, pair.Key.Roster2, pair.Key.Roster1, pair.Value);
        }

        return partnersByRoster.ToDictionary(
            roster => roster.Key,
            roster => roster.Value.OrderByDescending(partner => partner.Value).First().Key);
    }

    private static void AddTradePartner(
        Dictionary<int, Dictionary<int, int>> partnersByRoster,
        int rosterId,
        int partnerRosterId,
        int count)
    {
        if (!partnersByRoster.TryGetValue(rosterId, out var partners))
        {
            partners = new Dictionary<int, int>();
            partnersByRoster[rosterId] = partners;
        }

        partners[partnerRosterId] = count;
    }

    private static Dictionary<int, int> GetTradeCounts(IEnumerable<StatsTradeResultModel> trades)
    {
        var counts = new Dictionary<int, int>();
        foreach (var trade in trades)
        {
            foreach (var rosterId in trade.ConsenterIds)
            {
                counts[rosterId] = counts.GetValueOrDefault(rosterId) + 1;
            }
        }

        return counts;
    }

    private static (Dictionary<int, int> MostLossesAgainst, Dictionary<int, int> MostWinsAgainst,
        Dictionary<(int RosterId, int OpponentRosterId), HeadToHeadRecord> Records)
        CalculateHeadToHead(IEnumerable<MatchupModel> matchups)
    {
        var lossesByRoster = new Dictionary<int, Dictionary<int, int>>();
        var winsByRoster = new Dictionary<int, Dictionary<int, int>>();
        var records = new Dictionary<(int RosterId, int OpponentRosterId), HeadToHeadRecord>();

        foreach (var group in matchups
                     .Where(matchup => matchup.MatchupId.HasValue)
                     .GroupBy(matchup => new
                     {
                         matchup.LeagueId,
                         matchup.Season,
                         matchup.Week,
                         matchup.MatchupId
                     }))
        {
            var teams = group.ToList();
            if (teams.Count < 2)
            {
                continue;
            }

            var winnerId = GetWinnerRosterId(teams);
            if (!winnerId.HasValue)
            {
                if (teams.Count == 2 && teams[0].RosterId != teams[1].RosterId)
                {
                    AddHeadToHeadResult(records, teams[0].RosterId, teams[1].RosterId, ties: 1);
                    AddHeadToHeadResult(records, teams[1].RosterId, teams[0].RosterId, ties: 1);
                }

                continue;
            }

            foreach (var loser in teams.Where(team => team.RosterId != winnerId.Value))
            {
                IncrementNestedCount(lossesByRoster, loser.RosterId, winnerId.Value);
                IncrementNestedCount(winsByRoster, winnerId.Value, loser.RosterId);
                AddHeadToHeadResult(records, winnerId.Value, loser.RosterId, wins: 1);
                AddHeadToHeadResult(records, loser.RosterId, winnerId.Value, losses: 1);
            }
        }

        return (GetMostFrequentOpponent(lossesByRoster), GetMostFrequentOpponent(winsByRoster), records);
    }

    private static void AddHeadToHeadResult(
        Dictionary<(int RosterId, int OpponentRosterId), HeadToHeadRecord> records,
        int rosterId,
        int opponentId,
        int wins = 0,
        int losses = 0,
        int ties = 0)
    {
        var key = (rosterId, opponentId);
        var current = records.GetValueOrDefault(key);
        records[key] = new HeadToHeadRecord(current.Wins + wins, current.Losses + losses, current.Ties + ties);
    }

    private static void IncrementNestedCount(
        Dictionary<int, Dictionary<int, int>> counts,
        int rosterId,
        int opponentId)
    {
        if (!counts.TryGetValue(rosterId, out var opponentCounts))
        {
            opponentCounts = new Dictionary<int, int>();
            counts[rosterId] = opponentCounts;
        }

        opponentCounts[opponentId] = opponentCounts.GetValueOrDefault(opponentId) + 1;
    }

    private static Dictionary<int, int> GetMostFrequentOpponent(
        Dictionary<int, Dictionary<int, int>> counts) =>
        counts.ToDictionary(
            roster => roster.Key,
            roster => roster.Value.OrderByDescending(opponent => opponent.Value).First().Key);

    private static List<(string Season, Dictionary<int, int>)> GetEndOfSeasonFinishes(
        IReadOnlyCollection<StatsSeasonByRecordResultModel> seasonRecordRows,
        IReadOnlyCollection<LeagueModel> leagues)
    {
        var finishes = new List<(string Season, Dictionary<int, int>)>();
        var playoffStartBySeason = GetPlayoffStartBySeason(leagues);

        foreach (var seasonGroup in seasonRecordRows.GroupBy(row => row.Season))
        {
            if (!playoffStartBySeason.TryGetValue(seasonGroup.Key, out var playoffStart)
                || playoffStart <= 0)
            {
                continue;
            }

            var latestWeek = seasonGroup
                .Where(row => row.Week < playoffStart)
                .Select(row => row.Week)
                .DefaultIfEmpty(0)
                .Max();
            if (latestWeek == 0)
            {
                continue;
            }

            var ranks = seasonGroup
                .Where(row => row.Week == latestWeek)
                .OrderByDescending(row => row.Wins)
                .ThenByDescending(row => row.PointsFor)
                .Select((row, index) => new { Rank = index + 1, row.RosterId })
                .ToDictionary(row => row.Rank, row => row.RosterId);

            if (ranks.Count > 0)
            {
                finishes.Add((seasonGroup.Key, ranks));
            }
        }

        return finishes;
    }

    private static Dictionary<string, int> GetPlayoffStartBySeason(IEnumerable<LeagueModel> leagues) =>
        leagues
            .Where(league => !string.IsNullOrWhiteSpace(league.Season)
                && league.Settings is not null)
            .GroupBy(league => league.Season!)
            .ToDictionary(group => group.Key, group => group.First().Settings!.PlayoffWeekStart);
}

public sealed record TeamStatsResult(
    IReadOnlyDictionary<int, int> ChampionshipCountByRosterId,
    IReadOnlyDictionary<int, int> FinalsAppearancesByRosterId,
    IReadOnlyDictionary<int, int> PlayoffAppearancesByRosterId,
    IReadOnlyDictionary<int, int> LastPlaceFinishesByRosterId,
    IReadOnlyDictionary<int, int> MostTradedWithRosterId,
    IReadOnlyDictionary<int, int> TradeCountsByRosterId,
    IReadOnlyDictionary<int, int> LowScoringWeeksByRosterId,
    IReadOnlyDictionary<int, int> HighScoringWeeksByRosterId,
    IReadOnlyDictionary<int, int> MostLossesAgainstRosterId,
    IReadOnlyDictionary<int, int> MostWinsAgainstRosterId,
    IReadOnlyDictionary<(int RosterId, int OpponentRosterId), HeadToHeadRecord> HeadToHeadRecords,
    IReadOnlyList<(string Season, Dictionary<int, int>)> EndOfSeasonFinishes);

public readonly record struct HeadToHeadRecord(int Wins, int Losses, int Ties);
