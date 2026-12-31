using System.Numerics;

/// <summary>Read-only view of the canonical state owned by one BombEntity.</summary>
public interface IBombEntityState
{
    BombEntityPhase Phase { get; }
    int? CarrierMatchPlayerId { get; }
    int? ActiveInteractorMatchPlayerId { get; }
    Vector2 BombPosition { get; }
    double PlantProgressSeconds { get; }
    double DefuseProgressSeconds { get; }
    double FuseRemainingSeconds { get; }
    int SuccessfulPlantCount { get; }
}
