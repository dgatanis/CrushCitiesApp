using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class StatsDashboardModel
{
    [JsonPropertyName("lowestScoringTeams")]
    public List<StatsTeamResultModel> LowestScoringTeams { get; set; } = [];

    [JsonPropertyName("topScoringTeams")]
    public List<StatsTeamResultModel> TopScoringTeams { get; set; } = [];

    [JsonPropertyName("lowestScoringStarters")]
    public List<StatsStarterResultModel> LowestScoringStarters { get; set; } = [];

    [JsonPropertyName("topScoringStarters")]
    public List<StatsStarterResultModel> TopScoringStarters { get; set; } = [];

    [JsonPropertyName("mostLowScoringWeeks")]
    public List<StatsWeekCountResultModel> MostLowScoringWeeks { get; set; } = [];

    [JsonPropertyName("mostHighScoringWeeks")]
    public List<StatsWeekCountResultModel> MostHighScoringWeeks { get; set; } = [];

    [JsonPropertyName("largestMarginsVictory")]
    public List<StatsMarginResultModel> LargestMarginsVictory { get; set; } = [];

    [JsonPropertyName("tightestMarginsVictory")]
    public List<StatsMarginResultModel> TightestMarginsVictory { get; set; } = [];

    [JsonPropertyName("allTimeRecords")]
    public List<StatsAllTimeRecordResultModel> AllTimeRecords { get; set; } = [];
}

public class StatsTeamResultModel
{
    [JsonPropertyName("leagueId")]
    public string LeagueId { get; set; } = "";

    [JsonPropertyName("season")]
    public string Season { get; set; } = "";

    [JsonPropertyName("week")]
    public string Week { get; set; } = "";

    [JsonPropertyName("rosterId")]
    public int RosterId { get; set; }

    [JsonPropertyName("ownerId")]
    public string? OwnerId { get; set; }

    [JsonPropertyName("points")]
    public double Points { get; set; }
}

public sealed class StatsStarterResultModel : StatsTeamResultModel
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = "";
}

public sealed class StatsWeekCountResultModel
{
    [JsonPropertyName("rosterId")]
    public int RosterId { get; set; }

    [JsonPropertyName("ownerId")]
    public string? OwnerId { get; set; }

    [JsonPropertyName("scoringWeeks")]
    public int ScoringWeeks { get; set; }
}

public sealed class StatsMarginResultModel : StatsTeamResultModel
{
    [JsonPropertyName("matchupId")]
    public int MatchupId { get; set; }

    [JsonPropertyName("margin")]
    public double Margin { get; set; }
}

public sealed class StatsAllTimeRecordResultModel
{
    [JsonPropertyName("rosterId")]
    public int RosterId { get; set; }

    [JsonPropertyName("ownerId")]
    public string? OwnerId { get; set; }

    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }

    [JsonPropertyName("ties")]
    public int Ties { get; set; }
}

public sealed class StatsSeasonByRecordResultModel
{
    [JsonPropertyName("season")]
    public string Season { get; set; } = "";

    [JsonPropertyName("week")]
    public int Week { get; set; }

    [JsonPropertyName("rosterId")]
    public int RosterId { get; set; }

    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }

    [JsonPropertyName("ties")]
    public int Ties { get; set; }

    [JsonPropertyName("pointsFor")]
    public decimal PointsFor { get; set; }
}

public sealed class StatsTradeResultModel
{
    [JsonPropertyName("consenterIds")]
    public List<int> ConsenterIds { get; set; } = [];
}

public sealed class StatsPlayoffBracketResultModel
{
    [JsonPropertyName("season")]
    public string Season { get; set; } = "";

    [JsonPropertyName("placementGame")]
    public int? PlacementGame { get; set; }

    [JsonPropertyName("round")]
    public int Round { get; set; }

    [JsonPropertyName("loserId")]
    public int? LoserId { get; set; }

    [JsonPropertyName("winnerId")]
    public int? WinnerId { get; set; }

    [JsonPropertyName("team1")]
    public int? Team1 { get; set; }

    [JsonPropertyName("team2")]
    public int? Team2 { get; set; }
}
