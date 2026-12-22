/// <summary>
/// Authoritative elimination state for one stable MatchPlayer identity in the current Round.
/// </summary>
public sealed class RoundParticipantState
{
    public RoundParticipantState(int matchPlayerId)
    {
        if (matchPlayerId <= 0)
        {
            throw new System.ArgumentOutOfRangeException(nameof(matchPlayerId));
        }

        MatchPlayerId = matchPlayerId;
    }

    public int MatchPlayerId { get; }
    public bool IsEliminated { get; private set; }

    public bool TryEliminate()
    {
        if (IsEliminated)
        {
            return false;
        }

        IsEliminated = true;
        return true;
    }

    public bool ResetForPrepare()
    {
        if (!IsEliminated)
        {
            return false;
        }

        IsEliminated = false;
        return true;
    }
}
