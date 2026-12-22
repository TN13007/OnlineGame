using System;

/// <summary>
/// Engine-independent Match application runtime. It consumes each sequential RoundResult once,
/// applies scoring and exposes the current physical side and CombatRole assignments.
/// </summary>
public sealed class MatchRuntime
{
    private readonly MatchRuleset _ruleset;
    private int _teamAScore;
    private int _teamBScore;
    private int _playedRounds;
    private int? _winningTeamId;

    public MatchRuntime(MatchRuleset ruleset)
    {
        _ruleset = ruleset ?? throw new ArgumentNullException(nameof(ruleset));
    }

    public MatchRuleset Ruleset => _ruleset;
    public int TeamAScore => _teamAScore;
    public int TeamBScore => _teamBScore;
    public int PlayedRounds => _playedRounds;
    public int? WinningTeamId => _winningTeamId;
    public bool IsComplete => _winningTeamId is not null;

    public bool TryCommitRoundResult(RoundResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (IsComplete || result.RoundIndex != _playedRounds + 1)
        {
            return false;
        }

        if (result.WinningTeamId == 0)
        {
            _teamAScore += _ruleset.Scoring.PointsPerWin;
        }
        else if (result.WinningTeamId == 1)
        {
            _teamBScore += _ruleset.Scoring.PointsPerWin;
        }
        else
        {
            _teamAScore += _ruleset.Scoring.PointsPerDraw;
            _teamBScore += _ruleset.Scoring.PointsPerDraw;
        }

        _playedRounds++;
        if (_teamAScore >= _ruleset.Scoring.WinningScore)
        {
            _winningTeamId = 0;
        }
        else if (_teamBScore >= _ruleset.Scoring.WinningScore)
        {
            _winningTeamId = 1;
        }

        return true;
    }

    public int GetSpawnSide(int teamId)
    {
        ValidateTeamId(teamId);
        bool shouldSwap = (_playedRounds / _ruleset.Scoring.RoundsPerSideSwitch) % 2 == 1;
        return shouldSwap ? 1 - teamId : teamId;
    }

    public CombatRole GetCombatRole(int teamId)
    {
        return _ruleset.RoleAssignment.GetCombatRole(teamId, _playedRounds);
    }

    public void Reset()
    {
        _teamAScore = 0;
        _teamBScore = 0;
        _playedRounds = 0;
        _winningTeamId = null;
    }

    private static void ValidateTeamId(int teamId)
    {
        if (teamId is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }
    }
}
