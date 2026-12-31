/// <summary>
/// Identifies the outcome of an objective operation or simulation step.
/// The runtime returns it to its caller and publishes selected committed transitions through EventEmitted.
/// Progress/cancellation outcomes are operation facts, not lifecycle phases.
/// </summary>
public enum BombObjectiveEvent
{
    None = 0, PlantProgressed = 1, PlantCancelled = 2, BombPlanted = 3,
    DefuseProgressed = 4, DefuseCancelled = 5, BombDefused = 6,
    BombDetonated = 7, BombDropped = 8, BombPickedUp = 9,
    BombSpawned = 10, BombReset = 11
}
