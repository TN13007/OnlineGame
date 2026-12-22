using System;
using System.Collections.Generic;

/// <summary>
/// Immutable Match-scoped gameplay configuration. Room DTOs are converted into this snapshot
/// when Match start is committed; runtimes never read mutable Lobby configuration.
/// </summary>
public sealed class MatchRuleset
{
    public const string BombGameModeId = "bomb";

    public string GameModeId { get; }
    public string MapId { get; }
    public MatchTimingRules Timing { get; }
    public PlayerLifeRules Life { get; }
    public AbilityRules Abilities { get; }
    public MatchScoringRules Scoring { get; }
    public RoleAssignmentRules RoleAssignment { get; }
    public BombObjectiveRules? Bomb { get; }

    public MatchRuleset(
        string gameModeId,
        string mapId,
        MatchTimingRules timing,
        PlayerLifeRules life,
        AbilityRules abilities,
        MatchScoringRules scoring,
        RoleAssignmentRules roleAssignment,
        BombObjectiveRules? bomb = null)
    {
        if (string.IsNullOrWhiteSpace(gameModeId))
        {
            throw new ArgumentException("GameModeId is required.", nameof(gameModeId));
        }

        if (string.IsNullOrWhiteSpace(mapId))
        {
            throw new ArgumentException("MapId is required.", nameof(mapId));
        }

        GameModeId = gameModeId;
        MapId = mapId;
        Timing = timing ?? throw new ArgumentNullException(nameof(timing));
        Life = life ?? throw new ArgumentNullException(nameof(life));
        Abilities = abilities ?? throw new ArgumentNullException(nameof(abilities));
        Scoring = scoring ?? throw new ArgumentNullException(nameof(scoring));
        RoleAssignment = roleAssignment ?? throw new ArgumentNullException(nameof(roleAssignment));

        if (Scoring.RoundsPerSideSwitch != RoleAssignment.RoundsPerSwitch)
        {
            throw new ArgumentException(
                "CombatRole and physical SpawnSide must use the same side-switch interval.",
                nameof(roleAssignment));
        }

        if (string.Equals(GameModeId, BombGameModeId, StringComparison.Ordinal)
            && bomb is null)
        {
            throw new ArgumentException("The Bomb Game Mode requires Bomb objective settings.", nameof(bomb));
        }

        Bomb = bomb;
    }

    /// <summary>
    /// Creates the first Bomb preset. A Room-level round-time value overrides the 100-second
    /// Bomb preset; pass null only when no Room override is present.
    /// </summary>
    public static MatchRuleset CreateBombPreset(
        string mapId,
        int startingAttackerTeamId,
        int? roomRoundTimeSeconds = null,
        PlayerLifeRules? life = null,
        AbilityRules? abilities = null)
    {
        int resolvedRoundSeconds = roomRoundTimeSeconds ?? 100;
        MatchTimingRules timing = new(
            prepareDurationSeconds: 20,
            roundDurationSeconds: resolvedRoundSeconds,
            resultDurationSeconds: 2);

        return new MatchRuleset(
            BombGameModeId,
            mapId,
            timing,
            life ?? new PlayerLifeRules(livesPerRound: 1, allowRespawn: false, allowRevive: false),
            abilities ?? AbilityRules.Empty,
            new MatchScoringRules(
                winningScore: 7,
                pointsPerWin: 1,
                pointsPerDraw: 0,
                roundsPerSideSwitch: 3),
            new RoleAssignmentRules(startingAttackerTeamId, roundsPerSwitch: 3),
            BombObjectiveRules.Default);
    }
}

public sealed class MatchTimingRules
{
    public double PrepareDurationSeconds { get; }
    public double RoundDurationSeconds { get; }
    public double ResultDurationSeconds { get; }

    public MatchTimingRules(
        double prepareDurationSeconds,
        double roundDurationSeconds,
        double resultDurationSeconds)
    {
        PrepareDurationSeconds = RequirePositiveFinite(prepareDurationSeconds, nameof(prepareDurationSeconds));
        RoundDurationSeconds = RequirePositiveFinite(roundDurationSeconds, nameof(roundDurationSeconds));
        ResultDurationSeconds = RequirePositiveFinite(resultDurationSeconds, nameof(resultDurationSeconds));
    }

    private static double RequirePositiveFinite(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Duration must be finite and greater than zero.");
        }

        return value;
    }
}

public sealed class PlayerLifeRules
{
    public int LivesPerRound { get; }
    public bool AllowRespawn { get; }
    public bool AllowRevive { get; }

    public PlayerLifeRules(int livesPerRound, bool allowRespawn, bool allowRevive)
    {
        if (livesPerRound < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(livesPerRound));
        }

        LivesPerRound = livesPerRound;
        AllowRespawn = allowRespawn;
        AllowRevive = allowRevive;
    }
}

[Flags]
public enum AbilityUseWindow
{
    None = 0,
    Prepare = 1,
    Combat = 2,
    Result = 4
}

/// <summary>
/// A Match-level ability policy. Its allowed windows are configured outside Game Mode:
/// Bomb cannot silently disable or narrow an ability enabled by the Match ruleset.
/// </summary>
public sealed class AbilityRule
{
    public string AbilityId { get; }
    public AbilityUseWindow AllowedWindows { get; }

    public AbilityRule(string abilityId, AbilityUseWindow allowedWindows)
    {
        if (string.IsNullOrWhiteSpace(abilityId))
        {
            throw new ArgumentException("AbilityId is required.", nameof(abilityId));
        }

        const AbilityUseWindow validWindows =
            AbilityUseWindow.Prepare | AbilityUseWindow.Combat | AbilityUseWindow.Result;

        if (allowedWindows == AbilityUseWindow.None
            || (allowedWindows & ~validWindows) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(allowedWindows));
        }

        AbilityId = abilityId;
        AllowedWindows = allowedWindows;
    }

    public bool IsAllowedIn(AbilityUseWindow window)
    {
        int windowValue = (int)window;
        int allowedValue = (int)AllowedWindows;
        return windowValue != 0
            && (windowValue & (windowValue - 1)) == 0
            && (allowedValue & windowValue) != 0;
    }
}

/// <summary>
/// Immutable allow-list of Match abilities and their allowed lifecycle windows.
/// </summary>
public sealed class AbilityRules
{
    private readonly Dictionary<string, AbilityRule> _rulesById;

    public static AbilityRules Empty => new(Array.Empty<AbilityRule>());

    public AbilityRules(IEnumerable<AbilityRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rulesById = new Dictionary<string, AbilityRule>(StringComparer.Ordinal);

        foreach (AbilityRule rule in rules)
        {
            ArgumentNullException.ThrowIfNull(rule);
            if (!_rulesById.TryAdd(rule.AbilityId, rule))
            {
                throw new ArgumentException(
                    $"Duplicate ability rule '{rule.AbilityId}'.",
                    nameof(rules));
            }
        }
    }

    public bool IsEnabled(string abilityId)
    {
        return !string.IsNullOrWhiteSpace(abilityId)
            && _rulesById.ContainsKey(abilityId);
    }

    public bool CanUseIn(string abilityId, AbilityUseWindow window)
    {
        return !string.IsNullOrWhiteSpace(abilityId)
            && _rulesById.TryGetValue(abilityId, out AbilityRule? rule)
            && rule.IsAllowedIn(window);
    }

    public IReadOnlyCollection<AbilityRule> GetRules()
    {
        return Array.AsReadOnly(new List<AbilityRule>(_rulesById.Values).ToArray());
    }
}

public sealed class MatchScoringRules
{
    public int WinningScore { get; }
    public int PointsPerWin { get; }
    public int PointsPerDraw { get; }
    public int RoundsPerSideSwitch { get; }

    public MatchScoringRules(
        int winningScore,
        int pointsPerWin,
        int pointsPerDraw,
        int roundsPerSideSwitch)
    {
        if (winningScore < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(winningScore));
        }

        if (pointsPerWin < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pointsPerWin));
        }

        if (pointsPerDraw < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pointsPerDraw));
        }

        if (roundsPerSideSwitch < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundsPerSideSwitch));
        }

        WinningScore = winningScore;
        PointsPerWin = pointsPerWin;
        PointsPerDraw = pointsPerDraw;
        RoundsPerSideSwitch = roundsPerSideSwitch;
    }
}

public sealed class RoleAssignmentRules
{
    public int StartingAttackerTeamId { get; }
    public int RoundsPerSwitch { get; }

    public RoleAssignmentRules(int startingAttackerTeamId, int roundsPerSwitch)
    {
        if (startingAttackerTeamId is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(startingAttackerTeamId));
        }

        if (roundsPerSwitch < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundsPerSwitch));
        }

        StartingAttackerTeamId = startingAttackerTeamId;
        RoundsPerSwitch = roundsPerSwitch;
    }

    /// <param name="playedRounds">Number of completed Rounds before the next Round starts.</param>
    public CombatRole GetCombatRole(int teamId, int playedRounds)
    {
        if (teamId is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }

        if (playedRounds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(playedRounds));
        }

        bool rolesSwapped = (playedRounds / RoundsPerSwitch) % 2 == 1;
        bool startsAsAttacker = teamId == StartingAttackerTeamId;
        return startsAsAttacker != rolesSwapped
            ? CombatRole.Attacker
            : CombatRole.Defender;
    }

    public int GetTeamId(CombatRole role, int playedRounds)
    {
        if (role is not CombatRole.Attacker and not CombatRole.Defender)
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        return role == GetCombatRole(0, playedRounds) ? 0 : 1;
    }
}
