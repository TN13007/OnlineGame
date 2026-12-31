using System.Numerics;

/// <summary>Canonical state of one objective Bomb entity for the active Round.</summary>
public sealed class BombEntityState
{
    public BombEntityPhase Phase { get; internal set; } = BombEntityPhase.Inactive;
    public int? CarrierMatchPlayerId { get; internal set; }
    public int? ActiveInteractorMatchPlayerId { get; internal set; }
    public Vector2 BombPosition { get; internal set; }
    public double PlantProgressSeconds { get; internal set; }
    public double DefuseProgressSeconds { get; internal set; }
    public double FuseRemainingSeconds { get; internal set; }
    public int SuccessfulPlantCount { get; internal set; }

    internal void Reset()
    {
        Phase = BombEntityPhase.Inactive;
        CarrierMatchPlayerId = null;
        ActiveInteractorMatchPlayerId = null;
        BombPosition = Vector2.Zero;
        PlantProgressSeconds = 0.0;
        DefuseProgressSeconds = 0.0;
        FuseRemainingSeconds = 0.0;
        SuccessfulPlantCount = 0;
    }
}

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
