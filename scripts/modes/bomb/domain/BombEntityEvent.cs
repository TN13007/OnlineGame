/// <summary>
/// Facts emitted after the Bomb entity has committed the corresponding state transition.
/// Actor identity is a stable MatchPlayerId and never a network PeerId.
/// </summary>
public enum BombEntityEvent
{
    BombSpawned = 0,
    BombPickedUp = 1,
    BombDropped = 2,
    PlantCancelled = 3,
    BombPlanted = 4,
    DefuseCancelled = 5,
    BombDefused = 6,
    BombExploded = 7,
    BombReset = 8
}
