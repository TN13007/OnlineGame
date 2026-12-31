using System.Numerics;

/// <summary>
/// Canonical mutable objective facts for one active Bomb Round.
/// BombObjectiveRuntime owns every transition and is the only intended mutator.
/// </summary>
public sealed class BombObjectiveState
{
    public BombObjectivePhase Phase { get; internal set; } = BombObjectivePhase.Inactive;
    public int? CarrierMatchPlayerId { get; internal set; }
    public int? ActiveInteractorMatchPlayerId { get; internal set; }
    public Vector2 BombPosition { get; internal set; }
    public double PlantProgressSeconds { get; internal set; }
    public double DefuseProgressSeconds { get; internal set; }
    public double FuseRemainingSeconds { get; internal set; }
    public int SuccessfulPlantCount { get; internal set; }

    internal void Reset()
    {
        Phase = BombObjectivePhase.Inactive;
        CarrierMatchPlayerId = null;
        ActiveInteractorMatchPlayerId = null;
        BombPosition = Vector2.Zero;
        PlantProgressSeconds = 0.0;
        DefuseProgressSeconds = 0.0;
        FuseRemainingSeconds = 0.0;
        SuccessfulPlantCount = 0;
    }
}

/// <summary>
/// Finite lifecycle phases owned by BombObjectiveState.
/// Progress and cancellation results are not phases.
/// </summary>
public enum BombObjectivePhase
{
    Inactive = 0, Carried = 1, Dropped = 2, Planting = 3,
    Planted = 4, Defusing = 5, Defused = 6, Detonated = 7
}
