using Godot;

/// <summary>
/// Match-scoped composition of roster identity and the engine-independent MatchRuntime.
/// MatchRuntime is the single source of truth for scoring, played-round count, role and side rotation.
/// </summary>
public partial class MatchController : Node
{
    private MatchRoster? _roster;
    private MatchRuntime? _runtime;

    [Export(PropertyHint.Enum, "Team A,Team B")]
    public int StartingAttackerTeamId { get; set; } = 0;

    public int TeamAScore => _runtime?.TeamAScore ?? 0;
    public int TeamBScore => _runtime?.TeamBScore ?? 0;
    public int PlayedRounds => _runtime?.PlayedRounds ?? 0;
    public int? WinningTeamId => _runtime?.WinningTeamId;
    public bool IsComplete => _runtime?.IsComplete ?? false;
    public bool HasRoster => _roster is not null;
    public int MatchPlayerCount => _roster?.Count ?? 0;
    public MatchRoster? Roster => _roster;
    public MatchRuntime? Runtime => _runtime;
    public MatchRuleset? Ruleset => _runtime?.Ruleset;

    public bool PrepareMatchStart(MatchRuleset? ruleset = null)
    {
        if (_roster is not null || _runtime is not null)
        {
            return false;
        }

        MatchRuleset resolvedRuleset = ruleset
            ?? MatchRuleset.CreateBombPreset("test_arena", StartingAttackerTeamId);
        _runtime = new MatchRuntime(resolvedRuleset);
        return true;
    }

    public bool CommitMatchStart(MatchRoster candidateRoster)
    {
        if (candidateRoster is null || _roster is not null || _runtime is null)
        {
            return false;
        }

        _roster = candidateRoster;
        return true;
    }

    public void EndMatch()
    {
        _roster = null;
        _runtime = null;
    }

    public void ResetSession()
    {
        EndMatch();
    }

    public bool TryMarkForfeited(int matchPlayerId)
    {
        return _roster is not null && _roster.TryMarkForfeited(matchPlayerId);
    }

    public bool IsForfeited(int matchPlayerId)
    {
        return _roster?.IsForfeited(matchPlayerId) ?? false;
    }

    public bool TryGetMatchPlayerId(int peerId, out int matchPlayerId)
    {
        matchPlayerId = 0;
        return _roster is not null
            && _roster.TryGetMatchPlayerId(peerId, out matchPlayerId);
    }

    public bool TryGetPeerId(int matchPlayerId, out int peerId)
    {
        peerId = 0;
        return _roster is not null
            && _roster.TryGetPeerId(matchPlayerId, out peerId);
    }

    public bool TryRebindPeerId(int previousPeerId, int newPeerId)
    {
        return _roster is not null
            && _roster.TryRebindPeerId(previousPeerId, newPeerId);
    }

    public bool RecordRoundResult(RoundResult result)
    {
        return _runtime is not null
            && _runtime.TryCommitRoundResult(result)
            && _runtime.IsComplete;
    }

    /// <summary>
    /// Compatibility overload for simple elimination-only callers. Bomb gameplay uses the typed
    /// RoundResult overload so result reason and sequence are preserved.
    /// </summary>
    public bool RecordRoundResult(int winnerTeam)
    {
        if (_runtime is null)
        {
            return false;
        }

        int roundIndex = _runtime.PlayedRounds + 1;
        RoundResult result = winnerTeam is 0 or 1
            ? RoundResult.TeamWin(roundIndex, winnerTeam, RoundOutcomeReason.TeamCannotContinue)
            : RoundResult.Draw(roundIndex, RoundOutcomeReason.BothTeamsCannotContinue);
        return RecordRoundResult(result);
    }

    public int GetSpawnSide(int teamId)
    {
        return _runtime?.GetSpawnSide(teamId) ?? teamId;
    }

    public CombatRole GetCombatRole(int teamId)
    {
        return _runtime?.GetCombatRole(teamId)
            ?? (teamId == StartingAttackerTeamId ? CombatRole.Attacker : CombatRole.Defender);
    }
}
