using System;

/// <summary>
/// Frozen Bomb Mode configuration composed from shared Match rules and Bomb-only objective rules.
/// The shared Match runtime receives only MatchRules; Bomb receives ObjectiveRules.
/// </summary>
public sealed class BombModeRuleset
{
    public const string GameModeId = "bomb";

    public MatchRuleset MatchRules { get; }
    public BombObjectiveRules ObjectiveRules { get; }

    public BombModeRuleset(MatchRuleset matchRules, BombObjectiveRules objectiveRules)
    {
        MatchRules = matchRules ?? throw new ArgumentNullException(nameof(matchRules));
        ObjectiveRules = objectiveRules ?? throw new ArgumentNullException(nameof(objectiveRules));

        if (!string.Equals(MatchRules.GameModeId, GameModeId, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"BombModeRuleset requires GameModeId '{GameModeId}'.",
                nameof(matchRules));
        }
    }

    /// <summary>
    /// Creates the first Bomb preset. Room timing overrides the Bomb defaults while the resolved
    /// values are frozen into MatchRules for the lifetime of the Match.
    /// </summary>
    public static BombModeRuleset CreatePreset(
        string mapId,
        int startingAttackerTeamId,
        int? roomRoundTimeSeconds = null,
        double prepareDurationSeconds = 20.0,
        double resultDurationSeconds = 2.0,
        PlayerLifeRules? life = null,
        AbilityRules? abilities = null,
        BombObjectiveRules? objectiveRules = null)
    {
        int resolvedRoundSeconds = roomRoundTimeSeconds ?? 100;
        MatchRuleset matchRules = new(
            gameModeId: GameModeId,
            mapId: mapId,
            timing: new MatchTimingRules(
                prepareDurationSeconds,
                resolvedRoundSeconds,
                resultDurationSeconds),
            life: life ?? new PlayerLifeRules(
                livesPerRound: 1,
                allowRespawn: false,
                allowRevive: false),
            abilities: abilities ?? AbilityRules.Empty,
            scoring: new MatchScoringRules(
                winningScore: 7,
                pointsPerWin: 1,
                pointsPerDraw: 0,
                roundsPerSideSwitch: 3),
            roleAssignment: new RoleAssignmentRules(
                startingAttackerTeamId,
                roundsPerSwitch: 3));

        return new BombModeRuleset(
            matchRules,
            objectiveRules ?? BombObjectiveRules.Default);
    }
}
