/// <summary>Terminal events raised by the Bomb entity or by the Round clock.</summary>
public enum BombRoundTerminalEvent
{
    None = 0,
    RoundClockExpired = 1,
    BombDefused = 2,
    BombExploded = 3
}

/// <summary>
/// Resolves Bomb-specific Round outcomes. BombMode owns when this policy is evaluated and emits
/// the returned result through IRoundMode; RoundController alone commits the shared Round result.
/// </summary>
public sealed class BombRoundOutcomeEvaluator
{
    public RoundResult? Resolve(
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
            int defenderTeamId = roleAssignment.GetTeamId(CombatRole.Defender, playedRoundsBeforeRound);
            bool defendersCanContinue = defenderTeamId == 0 ? teamACanContinue : teamBCanContinue;
            if (!defendersCanContinue)
            {
                int attackerTeamId = roleAssignment.GetTeamId(CombatRole.Attacker, playedRoundsBeforeRound);
                return RoundResult.TeamWin(roundIndex, attackerTeamId, RoundOutcomeReason.ObjectiveUncontested);
            }

            if (terminalEvent == BombRoundTerminalEvent.BombDefused)
            {
                return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.ObjectiveSecured);
            }

            if (terminalEvent == BombRoundTerminalEvent.BombExploded)
            {
                int attackerTeamId = roleAssignment.GetTeamId(CombatRole.Attacker, playedRoundsBeforeRound);
                return RoundResult.TeamWin(roundIndex, attackerTeamId, RoundOutcomeReason.ObjectiveFailed);
            }

            return null;
        }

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
            int defenderTeamId = roleAssignment.GetTeamId(CombatRole.Defender, playedRoundsBeforeRound);
            return RoundResult.TeamWin(roundIndex, defenderTeamId, RoundOutcomeReason.RoundClockExpired);
        }

        return null;
    }
}