/// <summary>
/// Determines whether either team has reached the match-winning score.
/// </summary>
public sealed class MatchResult
{
    public int WinningScore { get; set; } = 7;

    public bool IsComplete(int teamAScore, int teamBScore)
    {
        return teamAScore >= WinningScore || teamBScore >= WinningScore;
    }
}
