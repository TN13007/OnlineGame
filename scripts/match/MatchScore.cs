/// <summary>
/// Stores the score earned by each persistent team identity.
/// </summary>
public sealed class MatchScore
{
    public int TeamAScore { get; private set; }
    public int TeamBScore { get; private set; }

    public void Reset()
    {
        TeamAScore = 0;
        TeamBScore = 0;
    }

    public void RecordRound(int winnerTeam)
    {
        if (winnerTeam == 0)
        {
            TeamAScore++;
        }
        else if (winnerTeam == 1)
        {
            TeamBScore++;
        }
    }
}
