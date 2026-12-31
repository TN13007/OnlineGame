/// <summary>Lifecycle states of the objective Bomb entity.</summary>
public enum BombEntityPhase
{
    Inactive = 0,
    Dropped = 1,
    Carried = 2,
    Planting = 3,
    Planted = 4,
    Defusing = 5,
    Defused = 6,
    Detonated = 7
}
