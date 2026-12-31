using System;
using Godot;

/// <summary>
/// Match-scoped composition of roster identity, MatchRuntime and MatchEconomyRuntime.
/// MatchRuntime remains the single source of truth for score, played rounds, role and side rotation.
/// </summary>
public partial class MatchController : Node, ISessionResettable
{
    private MatchRoster? _roster;
    private MatchRuntime? _runtime;
    private MatchEconomyRuntime? _economy;
    private int _lastTeamAScore;
    private int _lastTeamBScore;
    private int _lastPlayedRounds;
    private int? _lastWinningTeamId;

    [Export(PropertyHint.Enum, "Team A,Team B")]
    public int StartingAttackerTeamId { get; set; } = 0;

    public int TeamAScore => _runtime?.TeamAScore ?? _lastTeamAScore;
    public int TeamBScore => _runtime?.TeamBScore ?? _lastTeamBScore;
    public int PlayedRounds => _runtime?.PlayedRounds ?? _lastPlayedRounds;
    public int? WinningTeamId => _runtime?.WinningTeamId ?? _lastWinningTeamId;
    public bool IsComplete => _runtime?.IsComplete ?? _lastWinningTeamId is not null;
    public bool HasRoster => _roster is not null;
    public int MatchPlayerCount => _roster?.Count ?? 0;
    public MatchRoster? Roster => _roster;
    public MatchRuntime? Runtime => _runtime;
    public MatchEconomyRuntime? Economy => _economy;
    public MatchRuleset? Ruleset => _runtime?.Ruleset;

    public bool PrepareMatchStart(MatchRuleset ruleset)
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        if (_roster is not null || _runtime is not null || _economy is not null)
        {
            return false;
        }

        _lastTeamAScore = 0;
        _lastTeamBScore = 0;
        _lastPlayedRounds = 0;
        _lastWinningTeamId = null;

        _runtime = new MatchRuntime(ruleset);
        return true;
    }

    public bool CommitMatchStart(MatchRoster candidateRoster)
    {
        if (candidateRoster is null || _roster is not null || _runtime is null || _economy is not null)
        {
            return false;
        }

        MatchEconomyRuntime economy = new(candidateRoster);
        _roster = candidateRoster;
        _economy = economy;
        return true;
    }

    public void EndMatch()
    {
        if (_runtime is not null)
        {
            // Preserve the completed scoreboard for post-match UI, logs and acceptance checks.
            // Runtime and roster ownership still end here; no active Match remains.
            _lastTeamAScore = _runtime.TeamAScore;
            _lastTeamBScore = _runtime.TeamBScore;
            _lastPlayedRounds = _runtime.PlayedRounds;
            _lastWinningTeamId = _runtime.WinningTeamId;
        }

        _roster = null;
        _runtime = null;
        _economy = null;
    }

    public void ResetSession()
    {
        EndMatch();
        _lastTeamAScore = 0;
        _lastTeamBScore = 0;
        _lastPlayedRounds = 0;
        _lastWinningTeamId = null;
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
            && _runtime.TryCommitRoundResult(result);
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
        return RecordRoundResult(result) && IsComplete;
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
