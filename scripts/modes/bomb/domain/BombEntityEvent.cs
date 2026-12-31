/// <summary>
/// Facts emitted after the Bomb entity has committed the corresponding state transition.
/// Actor identity is a stable MatchPlayerId and never a network PeerId.
/// </summary>
public enum BombEntityEvent
{
    None = 0,
    BombSpawned = 1,
    BombPickedUp = 2,
    BombDropped = 3,
    PlantProgressed = 4,
    PlantCancelled = 5,
    BombPlanted = 6,
    DefuseProgressed = 7,
    DefuseCancelled = 8,
    BombDefused = 9,
    BombExploded = 10,
    BombReset = 11
}
