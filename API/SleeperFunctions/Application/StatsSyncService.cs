using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SleeperFunctions.Application;

public sealed class StatsSyncService(
    IConfiguration configuration,
    ILogger<StatsSyncService> logger)
{
    private const string ServiceName = "StatsSyncService";

    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<StatsSyncService> _logger = logger;

    private const string LowestScoringTeamsSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_LowestScoringTeams;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RankedMatchups AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.RosterId,
                owners.OwnerId,
                m.Points,
                ROW_NUMBER() OVER
                (
                    ORDER BY m.Points ASC, m.Season DESC,
                        TRY_CONVERT(INT, m.Week) DESC, m.LeagueId, m.RosterId
                ) AS RowNumber
            FROM dbo.StatsRelevantMatchups AS m
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = m.RosterId
        )
        INSERT INTO dbo.Stats_LowestScoringTeams
            (LeagueId, Season, Week, RosterId, OwnerId, Points)
        SELECT LeagueId, Season, Week, RosterId, OwnerId, Points
        FROM RankedMatchups
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string TopScoringTeamsSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_TopScoringTeams;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RankedMatchups AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.RosterId,
                owners.OwnerId,
                m.Points,
                ROW_NUMBER() OVER
                (
                    ORDER BY m.Points DESC, m.Season DESC,
                        TRY_CONVERT(INT, m.Week) DESC, m.LeagueId, m.RosterId
                ) AS RowNumber
            FROM dbo.StatsRelevantMatchups AS m
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = m.RosterId
        )
        INSERT INTO dbo.Stats_TopScoringTeams
            (LeagueId, Season, Week, RosterId, OwnerId, Points)
        SELECT LeagueId, Season, Week, RosterId, OwnerId, Points
        FROM RankedMatchups
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string LowestScoringStartersSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_LowestScoringStarters;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RankedStarters AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.RosterId,
                owners.OwnerId,
                starter.PlayerId,
                starter.Points,
                ROW_NUMBER() OVER
                (
                    ORDER BY starter.Points ASC, m.Season DESC,
                        TRY_CONVERT(INT, m.Week) DESC, m.LeagueId, m.RosterId
                ) AS RowNumber
            FROM dbo.StatsRelevantMatchups AS m
            CROSS APPLY
            (
                SELECT TOP (1)
                    playerPoints.[key] AS PlayerId,
                    TRY_CONVERT(FLOAT, playerPoints.[value]) AS Points
                FROM OPENJSON(m.StartersJson) AS starterIds
                INNER JOIN OPENJSON(m.PlayersPointsJson) AS playerPoints
                    ON playerPoints.[key] = starterIds.[value]
                WHERE TRY_CONVERT(FLOAT, playerPoints.[value]) IS NOT NULL
                ORDER BY TRY_CONVERT(FLOAT, playerPoints.[value]) ASC, playerPoints.[key]
            ) AS starter
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = m.RosterId
        )
        INSERT INTO dbo.Stats_LowestScoringStarters
            (LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points)
        SELECT LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points
        FROM RankedStarters
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string TopScoringStartersSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_TopScoringStarters;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RankedStarters AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.RosterId,
                owners.OwnerId,
                starter.PlayerId,
                starter.Points,
                ROW_NUMBER() OVER
                (
                    ORDER BY starter.Points DESC, m.Season DESC,
                        TRY_CONVERT(INT, m.Week) DESC, m.LeagueId, m.RosterId
                ) AS RowNumber
            FROM dbo.StatsRelevantMatchups AS m
            CROSS APPLY
            (
                SELECT TOP (1)
                    playerPoints.[key] AS PlayerId,
                    TRY_CONVERT(FLOAT, playerPoints.[value]) AS Points
                FROM OPENJSON(m.StartersJson) AS starterIds
                INNER JOIN OPENJSON(m.PlayersPointsJson) AS playerPoints
                    ON playerPoints.[key] = starterIds.[value]
                WHERE TRY_CONVERT(FLOAT, playerPoints.[value]) IS NOT NULL
                ORDER BY TRY_CONVERT(FLOAT, playerPoints.[value]) DESC, playerPoints.[key]
            ) AS starter
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = m.RosterId
        )
        INSERT INTO dbo.Stats_TopScoringStarters
            (LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points)
        SELECT LeagueId, Season, Week, RosterId, OwnerId, PlayerId, Points
        FROM RankedStarters
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string MostLowScoringWeeksSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_MostLowScoringWeeks;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RegularSeasonMatchups AS
        (
            SELECT m.LeagueId, m.Season, m.Week, m.RosterId, m.Points
            FROM dbo.StatsRelevantMatchups AS m
            INNER JOIN dbo.Leagues AS l ON l.LeagueId = m.LeagueId
            WHERE TRY_CONVERT(INT, m.Week) <
                TRY_CONVERT(INT, JSON_VALUE(l.SettingsJson, '$.playoff_week_start'))
        ),
        WeeklyExtremes AS
        (
            SELECT LeagueId, Season, Week, MIN(Points) AS ExtremePoints
            FROM RegularSeasonMatchups
            GROUP BY LeagueId, Season, Week
        ),
        ScoringWeeks AS
        (
            SELECT m.RosterId, COUNT(*) AS ScoringWeeks
            FROM RegularSeasonMatchups AS m
            INNER JOIN WeeklyExtremes AS e
                ON e.LeagueId = m.LeagueId
                AND e.Season = m.Season
                AND e.Week = m.Week
                AND e.ExtremePoints = m.Points
            GROUP BY m.RosterId
        ),
        RosterTotals AS
        (
            SELECT
                allRosters.RosterId,
                owners.OwnerId,
                COALESCE(scoringWeeks.ScoringWeeks, 0) AS ScoringWeeks,
                ROW_NUMBER() OVER
                (
                    ORDER BY COALESCE(scoringWeeks.ScoringWeeks, 0) DESC,
                        allRosters.RosterId
                ) AS RowNumber
            FROM (SELECT DISTINCT RosterId FROM dbo.StatsRelevantMatchups) AS allRosters
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = allRosters.RosterId
            LEFT JOIN ScoringWeeks AS scoringWeeks ON scoringWeeks.RosterId = allRosters.RosterId
        )
        INSERT INTO dbo.Stats_MostLowScoringWeeks (RosterId, OwnerId, LowScoringWeeks)
        SELECT RosterId, OwnerId, ScoringWeeks
        FROM RosterTotals
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string MostHighScoringWeeksSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_MostHighScoringWeeks;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RegularSeasonMatchups AS
        (
            SELECT m.LeagueId, m.Season, m.Week, m.RosterId, m.Points
            FROM dbo.StatsRelevantMatchups AS m
            INNER JOIN dbo.Leagues AS l ON l.LeagueId = m.LeagueId
            WHERE TRY_CONVERT(INT, m.Week) <
                TRY_CONVERT(INT, JSON_VALUE(l.SettingsJson, '$.playoff_week_start'))
        ),
        WeeklyExtremes AS
        (
            SELECT LeagueId, Season, Week, MAX(Points) AS ExtremePoints
            FROM RegularSeasonMatchups
            GROUP BY LeagueId, Season, Week
        ),
        ScoringWeeks AS
        (
            SELECT m.RosterId, COUNT(*) AS ScoringWeeks
            FROM RegularSeasonMatchups AS m
            INNER JOIN WeeklyExtremes AS e
                ON e.LeagueId = m.LeagueId
                AND e.Season = m.Season
                AND e.Week = m.Week
                AND e.ExtremePoints = m.Points
            GROUP BY m.RosterId
        ),
        RosterTotals AS
        (
            SELECT
                allRosters.RosterId,
                owners.OwnerId,
                COALESCE(scoringWeeks.ScoringWeeks, 0) AS ScoringWeeks,
                ROW_NUMBER() OVER
                (
                    ORDER BY COALESCE(scoringWeeks.ScoringWeeks, 0) DESC,
                        allRosters.RosterId
                ) AS RowNumber
            FROM (SELECT DISTINCT RosterId FROM dbo.StatsRelevantMatchups) AS allRosters
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = allRosters.RosterId
            LEFT JOIN ScoringWeeks AS scoringWeeks ON scoringWeeks.RosterId = allRosters.RosterId
        )
        INSERT INTO dbo.Stats_MostHighScoringWeeks (RosterId, OwnerId, HighScoringWeeks)
        SELECT RosterId, OwnerId, ScoringWeeks
        FROM RosterTotals
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string LargestMarginsVictorySql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_LargestMarginsVictory;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        OrderedMatchups AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.MatchupId,
                m.RosterId,
                m.Points,
                MAX(m.Points) OVER
                    (PARTITION BY m.LeagueId, m.Season, m.Week, m.MatchupId) AS TopPoints,
                ROW_NUMBER() OVER
                (
                    PARTITION BY m.LeagueId, m.Season, m.Week, m.MatchupId
                    ORDER BY m.Points DESC, m.RosterId
                ) AS ScoreRank
            FROM dbo.StatsRelevantMatchups AS m
            WHERE m.MatchupId IS NOT NULL
        ),
        ScoredMatchups AS
        (
            SELECT
                LeagueId,
                Season,
                Week,
                MatchupId,
                RosterId,
                Points,
                TopPoints,
                TopPoints - COALESCE
                (
                    MAX(CASE WHEN ScoreRank = 2 THEN Points END) OVER
                        (PARTITION BY LeagueId, Season, Week, MatchupId),
                    0
                ) AS Margin
            FROM OrderedMatchups
        ),
        Margins AS
        (
            SELECT LeagueId, Season, Week, MatchupId, RosterId, Points, Margin
            FROM ScoredMatchups
            WHERE Points = TopPoints
        ),
        RankedMargins AS
        (
            SELECT
                margins.LeagueId,
                margins.Season,
                margins.Week,
                margins.MatchupId,
                margins.RosterId,
                owners.OwnerId,
                margins.Points,
                margins.Margin,
                ROW_NUMBER() OVER
                (
                    ORDER BY margins.Margin DESC, margins.Season DESC,
                        TRY_CONVERT(INT, margins.Week) DESC, margins.LeagueId,
                        margins.MatchupId, margins.RosterId
                ) AS RowNumber
            FROM Margins AS margins
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = margins.RosterId
        )
        INSERT INTO dbo.Stats_LargestMarginsVictory
            (LeagueId, Season, Week, MatchupId, RosterId, OwnerId, Points, Margin)
        SELECT LeagueId, Season, Week, MatchupId, RosterId, OwnerId, Points, Margin
        FROM RankedMargins
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string TightestMarginsVictorySql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_TightestMarginsVictory;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        OrderedMatchups AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.MatchupId,
                m.RosterId,
                m.Points,
                MAX(m.Points) OVER
                    (PARTITION BY m.LeagueId, m.Season, m.Week, m.MatchupId) AS TopPoints,
                ROW_NUMBER() OVER
                (
                    PARTITION BY m.LeagueId, m.Season, m.Week, m.MatchupId
                    ORDER BY m.Points DESC, m.RosterId
                ) AS ScoreRank
            FROM dbo.StatsRelevantMatchups AS m
            WHERE m.MatchupId IS NOT NULL
        ),
        ScoredMatchups AS
        (
            SELECT
                LeagueId,
                Season,
                Week,
                MatchupId,
                RosterId,
                Points,
                TopPoints,
                TopPoints - COALESCE
                (
                    MAX(CASE WHEN ScoreRank = 2 THEN Points END) OVER
                        (PARTITION BY LeagueId, Season, Week, MatchupId),
                    0
                ) AS Margin
            FROM OrderedMatchups
        ),
        Margins AS
        (
            SELECT LeagueId, Season, Week, MatchupId, RosterId, Points, Margin
            FROM ScoredMatchups
            WHERE Points = TopPoints
        ),
        RankedMargins AS
        (
            SELECT
                margins.LeagueId,
                margins.Season,
                margins.Week,
                margins.MatchupId,
                margins.RosterId,
                owners.OwnerId,
                margins.Points,
                margins.Margin,
                ROW_NUMBER() OVER
                (
                    ORDER BY margins.Margin ASC, margins.Season DESC,
                        TRY_CONVERT(INT, margins.Week) DESC, margins.LeagueId,
                        margins.MatchupId, margins.RosterId
                ) AS RowNumber
            FROM Margins AS margins
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = margins.RosterId
        )
        INSERT INTO dbo.Stats_TightestMarginsVictory
            (LeagueId, Season, Week, MatchupId, RosterId, OwnerId, Points, Margin)
        SELECT LeagueId, Season, Week, MatchupId, RosterId, OwnerId, Points, Margin
        FROM RankedMargins
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string AllTimeRecordsSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_AllTimeRecords;

        ;WITH CurrentSeason AS
        (
            SELECT TOP (1) Season
            FROM dbo.NFLState
            WHERE TRY_CONVERT(INT, Season) IS NOT NULL
            ORDER BY TRY_CONVERT(INT, Season) DESC
        ),
        CurrentLeague AS
        (
            SELECT TOP (1) l.LeagueId
            FROM dbo.Leagues AS l
            INNER JOIN CurrentSeason AS s ON s.Season = l.Season
            WHERE LTRIM(RTRIM(l.Name)) = N'Crush Cities'
            ORDER BY l.LeagueId DESC
        ),
        CurrentOwners AS
        (
            SELECT r.RosterId, r.OwnerId
            FROM dbo.Rosters AS r
            INNER JOIN CurrentLeague AS l ON l.LeagueId = r.LeagueId
        ),
        RegularSeasonMatchups AS
        (
            SELECT
                m.LeagueId,
                m.Season,
                m.Week,
                m.MatchupId,
                m.RosterId,
                m.Points
            FROM dbo.StatsRelevantMatchups AS m
            INNER JOIN dbo.Leagues AS l ON l.LeagueId = m.LeagueId
            WHERE TRY_CONVERT(INT, m.Week) <
                TRY_CONVERT(INT, JSON_VALUE(l.SettingsJson, '$.playoff_week_start'))
        ),
        MatchupHighScores AS
        (
            SELECT
                *,
                MAX(Points) OVER
                    (PARTITION BY LeagueId, Season, Week, MatchupId) AS TopPoints
            FROM RegularSeasonMatchups
        ),
        MatchupResults AS
        (
            SELECT
                *,
                SUM(CASE WHEN Points = TopPoints THEN 1 ELSE 0 END) OVER
                    (PARTITION BY LeagueId, Season, Week, MatchupId) AS TopTeamCount
            FROM MatchupHighScores
        ),
        RosterSeasonRecords AS
        (
            SELECT
                RosterId,
                SUM(CASE WHEN TopTeamCount = 1 AND Points = TopPoints THEN 1 ELSE 0 END) AS Wins,
                SUM(CASE WHEN TopTeamCount = 1 AND Points <> TopPoints THEN 1 ELSE 0 END) AS Losses,
                SUM(CASE WHEN TopTeamCount > 1 THEN 1 ELSE 0 END) AS Ties
            FROM MatchupResults
            GROUP BY RosterId
        ),
        RankedRecords AS
        (
            SELECT
                records.RosterId,
                owners.OwnerId,
                records.Wins,
                records.Losses,
                records.Ties,
                ROW_NUMBER() OVER (ORDER BY records.Wins DESC, records.RosterId) AS RowNumber
            FROM RosterSeasonRecords AS records
            LEFT JOIN CurrentOwners AS owners ON owners.RosterId = records.RosterId
        )
        INSERT INTO dbo.Stats_AllTimeRecords (RosterId, OwnerId, Wins, Losses, Ties)
        SELECT RosterId, OwnerId, Wins, Losses, Ties
        FROM RankedRecords
        WHERE RowNumber <= 10;

        SELECT @@ROWCOUNT;
        """;

    private const string SeasonByRecordSql = """
        SET NOCOUNT ON;
        DELETE FROM dbo.Stats_SeasonByRecord;

        ;WITH MatchupHighScores AS
        (
            SELECT
                m.Season,
                TRY_CONVERT(INT, m.Week) AS Week,
                m.MatchupId,
                m.RosterId,
                m.Points,
                MAX(m.Points) OVER
                    (PARTITION BY m.Season, TRY_CONVERT(INT, m.Week), m.MatchupId) AS TopPoints
            FROM dbo.StatsRelevantMatchups AS m
            WHERE m.MatchupId IS NOT NULL
                AND TRY_CONVERT(INT, m.Week) IS NOT NULL
        ),
        MatchupResults AS
        (
            SELECT
                *,
                SUM(CASE WHEN Points = TopPoints THEN 1 ELSE 0 END) OVER
                    (PARTITION BY Season, Week, MatchupId) AS TopTeamCount
            FROM MatchupHighScores
        ),
        TeamWeekRecords AS
        (
            SELECT
                Season,
                Week,
                RosterId,
                SUM(CASE WHEN TopTeamCount = 1 AND Points = TopPoints THEN 1 ELSE 0 END) AS Wins,
                SUM(CASE WHEN TopTeamCount = 1 AND Points <> TopPoints THEN 1 ELSE 0 END) AS Losses,
                SUM(CASE WHEN TopTeamCount > 1 THEN 1 ELSE 0 END) AS Ties,
                SUM(Points) AS Points
            FROM MatchupResults
            GROUP BY Season, Week, RosterId
        ),
        SeasonWeeks AS
        (
            SELECT DISTINCT Season, Week
            FROM TeamWeekRecords
        ),
        SeasonRosters AS
        (
            SELECT DISTINCT Season, RosterId
            FROM TeamWeekRecords
        ),
        RosterWeeks AS
        (
            SELECT
                rosters.Season,
                weeks.Week,
                rosters.RosterId
            FROM SeasonRosters AS rosters
            INNER JOIN SeasonWeeks AS weeks
                ON weeks.Season = rosters.Season
        ),
        CumulativeRecords AS
        (
            SELECT
                rosterWeeks.Season,
                rosterWeeks.Week,
                rosterWeeks.RosterId,
                SUM(COALESCE(teamWeeks.Wins, 0)) OVER
                    (PARTITION BY rosterWeeks.Season, rosterWeeks.RosterId
                     ORDER BY rosterWeeks.Week ROWS UNBOUNDED PRECEDING) AS Wins,
                SUM(COALESCE(teamWeeks.Losses, 0)) OVER
                    (PARTITION BY rosterWeeks.Season, rosterWeeks.RosterId
                     ORDER BY rosterWeeks.Week ROWS UNBOUNDED PRECEDING) AS Losses,
                SUM(COALESCE(teamWeeks.Ties, 0)) OVER
                    (PARTITION BY rosterWeeks.Season, rosterWeeks.RosterId
                     ORDER BY rosterWeeks.Week ROWS UNBOUNDED PRECEDING) AS Ties,
                CONVERT(DECIMAL(18, 2), SUM(COALESCE(teamWeeks.Points, 0)) OVER
                    (PARTITION BY rosterWeeks.Season, rosterWeeks.RosterId
                     ORDER BY rosterWeeks.Week ROWS UNBOUNDED PRECEDING)) AS PointsFor
            FROM RosterWeeks AS rosterWeeks
            LEFT JOIN TeamWeekRecords AS teamWeeks
                ON teamWeeks.Season = rosterWeeks.Season
                AND teamWeeks.Week = rosterWeeks.Week
                AND teamWeeks.RosterId = rosterWeeks.RosterId
        )
        INSERT INTO dbo.Stats_SeasonByRecord
            (Season, Week, RosterId, Wins, Losses, Ties, PointsFor)
        SELECT Season, Week, RosterId, Wins, Losses, Ties, PointsFor
        FROM CumulativeRecords;

        SELECT @@ROWCOUNT;
        """;

    public Task<int> RefreshLowestScoringTeamsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LowestScoringTeams", LowestScoringTeamsSql, cancellationToken);

    public Task<int> RefreshTopScoringTeamsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TopScoringTeams", TopScoringTeamsSql, cancellationToken);

    public Task<int> RefreshLowestScoringStartersAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LowestScoringStarters", LowestScoringStartersSql, cancellationToken);

    public Task<int> RefreshTopScoringStartersAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TopScoringStarters", TopScoringStartersSql, cancellationToken);

    public Task<int> RefreshMostLowScoringWeeksAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_MostLowScoringWeeks", MostLowScoringWeeksSql, cancellationToken);

    public Task<int> RefreshMostHighScoringWeeksAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_MostHighScoringWeeks", MostHighScoringWeeksSql, cancellationToken);

    public Task<int> RefreshLargestMarginsVictoryAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_LargestMarginsVictory", LargestMarginsVictorySql, cancellationToken);

    public Task<int> RefreshTightestMarginsVictoryAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_TightestMarginsVictory", TightestMarginsVictorySql, cancellationToken);

    public Task<int> RefreshAllTimeRecordsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_AllTimeRecords", AllTimeRecordsSql, cancellationToken);

    public Task<int> RefreshSeasonByRecordsAsync(CancellationToken cancellationToken = default) =>
        RefreshTableAsync("Stats_SeasonByRecord", SeasonByRecordSql, cancellationToken);

    private async Task<int> RefreshTableAsync(
        string tableName,
        string sql,
        CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DB");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The database connection string is missing. Configure ConnectionStrings__DB in the Function App settings.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await SqlConnectionRetry.OpenAsync(connection, cancellationToken);
            await using var transaction = connection.BeginTransaction();
            await using var command = new SqlCommand(sql, connection, transaction);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is not int rowCount)
            {
                throw new InvalidOperationException(
                    $"The refresh for dbo.{tableName} did not return the inserted row count.");
            }

            await transaction.CommitAsync(cancellationToken);
            await CommonLogService.InsertLogAsync(
                connection,
                ServiceName,
                $"Refreshed dbo.{tableName} with {rowCount} records.",
                cancellationToken);

            _logger.LogInformation("Refreshed dbo.{TableName} with {RowCount} records.", tableName, rowCount);
            return rowCount;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to refresh dbo.{TableName}.", tableName);

            try
            {
                await CommonLogService.InsertLogAsync(
                    connectionString,
                    ServiceName,
                    $"Failed to refresh dbo.{tableName}.{Environment.NewLine}{exception}",
                    CancellationToken.None);
            }
            catch (Exception loggingException)
            {
                _logger.LogError(loggingException, "Failed to write the stats synchronization error log.");
            }

            throw;
        }
    }
}
