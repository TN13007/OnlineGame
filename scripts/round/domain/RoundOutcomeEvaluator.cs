/// <summary>
/// Resolves Bomb Round outcomes from typed facts. Team viability is supplied by the independent
/// Life/Ability boundary; this evaluator never equates HP == 0 with permanent elimination.
/// </summary>
public sealed class RoundOutcomeEvaluator
{
    /// <param name="playedRoundsBeforeRound">Completed Round count before this Round starts.</param>
    public RoundResult? ResolveBomb(
        int roundIndex,
        int playedRoundsBeforeRound,
        RoleAssignmentRules roleAssignment,
        bool bombIsPlanted,
        bool teamACanContinue,
        bool teamBCanContinue,
        RoundTerminalEvent terminalEvent)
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
                    RoundOutcomeReason.DefendersCannotContinueAfterPlant);
            }

            if (terminalEvent == RoundTerminalEvent.BombDefused)
            {
                return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.BombDefused);
            }

            if (terminalEvent == RoundTerminalEvent.BombDetonated)
            {
                int attackerTeamId = roleAssignment.GetTeamId(
                    CombatRole.Attacker,
                    playedRoundsBeforeRound);
                return RoundResult.TeamWin(roundIndex, attackerTeamId, RoundOutcomeReason.BombDetonated);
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

        if (terminalEvent == RoundTerminalEvent.RoundClockExpired)
        {
            int defenderTeamId = roleAssignment.GetTeamId(
                CombatRole.Defender,
                playedRoundsBeforeRound);
            return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.RoundClockExpired);
        }

        return null;
    }
}
