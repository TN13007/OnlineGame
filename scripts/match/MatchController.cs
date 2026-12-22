using Godot;

/// <summary>
/// Coordinates match score, side rotation and the match-winning condition.
/// </summary>
public partial class MatchController : Node
{
    private readonly MatchScore _score = new();
    private readonly SideRotation _sideRotation = new();
    private readonly MatchResult _result = new();
    private MatchRoster? _roster;

    public int TeamAScore => _score.TeamAScore;
    public int TeamBScore => _score.TeamBScore;
    public bool HasRoster => _roster is not null;
    public int MatchPlayerCount => _roster?.Count ?? 0;
    public MatchRoster? Roster => _roster;

    public bool PrepareMatchStart()
    {
        if (_roster is not null)
        {
            return false;
        }

        _score.Reset();
        _sideRotation.Reset();
        return true;
    }

    public bool CommitMatchStart(MatchRoster candidateRoster)
    {
        if (candidateRoster is null || _roster is not null)
        {
            return false;
        }

        _roster = candidateRoster;
        return true;
    }

    public void EndMatch()
    {
        _roster = null;
    }

    public void ResetSession()
    {
        EndMatch();
        _score.Reset();
        _sideRotation.Reset();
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

    public bool RecordRoundResult(int winnerTeam)
    {
        _score.RecordRound(winnerTeam);
        _sideRotation.RecordPlayedRound();
        return _result.IsComplete(_score.TeamAScore, _score.TeamBScore);
    }

    public int GetSpawnSide(int teamId)
    {
        return _sideRotation.GetSpawnSide(teamId);
    }
}
