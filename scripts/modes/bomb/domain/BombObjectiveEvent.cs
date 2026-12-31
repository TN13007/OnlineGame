/// <summary>
/// Fact/result emitted by BombObjectiveRuntime after an objective operation or simulation step.
/// This is distinct from BombObjectivePhase: progress/cancellation can occur without a phase change.
/// </summary>
public enum BombObjectiveEvent
{
    None = 0, PlantProgressed = 1, PlantCancelled = 2, BombPlanted = 3,
    DefuseProgressed = 4, DefuseCancelled = 5, BombDefused = 6,
    BombDetonated = 7, BombDropped = 8, BombPickedUp = 9,
    BombSpawned = 10, BombReset = 11
}
