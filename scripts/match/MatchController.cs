using Godot;

/// <summary>
/// Coordinates match score, side rotation and the match-winning condition.
/// </summary>
public partial class MatchController : Node
{
    private readonly MatchScore _score = new();
    private readonly SideRotation _sideRotation = new();
    private readonly MatchResult _result = new();

    public int TeamAScore => _score.TeamAScore;
    public int TeamBScore => _score.TeamBScore;

    public void StartMatch()
    {
        _score.Reset();
        _sideRotation.Reset();
    }

    public void ResetSession()
    {
        StartMatch();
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
