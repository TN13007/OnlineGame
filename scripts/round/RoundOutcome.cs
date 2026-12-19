/// <summary>
/// Resolves a round from the number of living players on each team.
/// A timeout with both teams alive is a draw in this first playable slice.
/// </summary>
public sealed class RoundOutcome
{
    public const int Draw = -1;

    public int Resolve(int teamAAlive, int teamBAlive)
    {
        if (teamAAlive <= 0 && teamBAlive > 0)
        {
            return 1;
        }

        if (teamBAlive <= 0 && teamAAlive > 0)
        {
            return 0;
        }

        return Draw;
    }
}
