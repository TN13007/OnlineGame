/// <summary>
/// Maps persistent teams to physical spawn sides and swaps them after three played rounds.
/// </summary>
public sealed class SideRotation
{
    public const int RoundsPerSide = 3;

    private int _teamASpawnSide;
    private int _roundsOnCurrentSide;

    public void Reset()
    {
        _teamASpawnSide = 0;
        _roundsOnCurrentSide = 0;
    }

    public int GetSpawnSide(int teamId)
    {
        return teamId == 0 ? _teamASpawnSide : 1 - _teamASpawnSide;
    }

    public bool RecordPlayedRound()
    {
        _roundsOnCurrentSide++;
        if (_roundsOnCurrentSide < RoundsPerSide)
        {
            return false;
        }

        _teamASpawnSide = 1 - _teamASpawnSide;
        _roundsOnCurrentSide = 0;
        return true;
    }
}
