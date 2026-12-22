/// <summary>
/// Terminal facts emitted by the Bomb objective. These remain inside the Bomb Mode boundary.
/// </summary>
public enum BombRoundTerminalEvent
{
    None = 0,
    RoundClockExpired = 1,
    BombDefused = 2,
    BombDetonated = 3
}

/// <summary>
/// Resolves Bomb Mode Round outcomes from typed facts. Team viability is supplied by the independent
/// Life/Ability boundary; this evaluator never equates HP == 0 with permanent elimination.
/// </summary>
public sealed class BombRoundOutcomeEvaluator
{
    /// <param name="playedRoundsBeforeRound">Completed Round count before this Round starts.</param>
    public RoundResult? ResolveBomb(
        int roundIndex,
        int playedRoundsBeforeRound,
        RoleAssignmentRules roleAssignment,
        bool bombIsPlanted,
        bool teamACanContinue,
        bool teamBCanContinue,
        BombRoundTerminalEvent terminalEvent)
    {
        if (roundIndex < 1)
        {
            throw new System.ArgumentOutOfRangeException(nameof(roundIndex));
        }

        if (playedRoundsBeforeRound < 0)
        {
            throw new System.ArgumentOutOfRangeException(nameof(playedRoundsBeforeRound));
        }

        System.ArgumentNullException.ThrowIfNull(roleAssignment);
        if (!System.Enum.IsDefined(terminalEvent))
        {
            throw new System.ArgumentOutOfRangeException(nameof(terminalEvent));
        }

        if (bombIsPlanted)
        {
            int defenderTeamId = roleAssignment.GetTeamId(
                CombatRole.Defender,
                playedRoundsBeforeRound);
            bool defendersCanContinue = defenderTeamId == 0
                ? teamACanContinue
                : teamBCanContinue;

            // Once planted, the attacker team no longer needs to survive. However, if no
            // Defender can continue, the objective is impossible to defuse and Attackers win now.
            if (!defendersCanContinue)
            {
                int attackerTeamId = roleAssignment.GetTeamId(
                    CombatRole.Attacker,
                    playedRoundsBeforeRound);
                return RoundResult.TeamWin(
                    roundIndex,
                    attackerTeamId,
                    RoundOutcomeReason.ObjectiveUncontested);
            }

            if (terminalEvent == BombRoundTerminalEvent.BombDefused)
            {
                return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.ObjectiveSecured);
            }

            if (terminalEvent == BombRoundTerminalEvent.BombDetonated)
            {
                int attackerTeamId = roleAssignment.GetTeamId(
                    CombatRole.Attacker,
                    playedRoundsBeforeRound);
                return RoundResult.TeamWin(roundIndex, attackerTeamId, RoundOutcomeReason.ObjectiveFailed);
            }

            return null;
        }

        // Pre-plant team-viability resolution has priority over plant/timer facts.
        if (!teamACanContinue && !teamBCanContinue)
        {
            return RoundResult.Draw(roundIndex, RoundOutcomeReason.BothTeamsCannotContinue);
        }

        if (!teamACanContinue)
        {
            return RoundResult.TeamWin(roundIndex, 1, RoundOutcomeReason.TeamCannotContinue);
        }

        if (!teamBCanContinue)
        {
            return RoundResult.TeamWin(roundIndex, 0, RoundOutcomeReason.TeamCannotContinue);
        }

        if (terminalEvent == BombRoundTerminalEvent.RoundClockExpired)
        {
            int defenderTeamId = roleAssignment.GetTeamId(
                CombatRole.Defender,
                playedRoundsBeforeRound);
            return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.RoundClockExpired);
        }

        return null;
    }
}
