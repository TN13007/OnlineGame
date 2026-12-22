using System.Numerics;

/// <summary>
/// Current objective state for one Bomb Round. Only BombObjectiveRuntime mutates it.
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

public enum BombObjectivePhase
{
    Inactive = 0,
    Carried = 1,
    Dropped = 2,
    Planting = 3,
    Planted = 4,
    Defusing = 5,
    Defused = 6,
    Detonated = 7
}

public enum BombObjectiveEvent
{
    None = 0,
    PlantProgressed = 1,
    PlantCancelled = 2,
    BombPlanted = 3,
    DefuseProgressed = 4,
    DefuseCancelled = 5,
    BombDefused = 6,
    BombDetonated = 7,
    BombDropped = 8,
    BombPickedUp = 9
}

/// <summary>
/// A source-neutral, Host-validated snapshot for one interaction participant.
/// Position/zone/range booleans are facts supplied by the Arena adapter, never trusted from a client.
/// </summary>
public readonly struct BombActorSnapshot
{
    public int MatchPlayerId { get; }
    public CombatRole Role { get; }
    public bool IsAlive { get; }
    public bool IsConnected { get; }
    public Vector2 Position { get; }
    public bool IsStationary { get; }
    public bool IsInsideBombSite { get; }
    public bool IsNearBomb { get; }
    public bool IsOverDroppedBomb { get; }
    public bool IsHoldingInteract { get; }
    public bool IsSwitchingWeapon { get; }

    public BombActorSnapshot(
        int matchPlayerId,
        CombatRole role,
        bool isAlive,
        bool isConnected,
        Vector2 position,
        bool isStationary,
        bool isInsideBombSite,
        bool isNearBomb,
        bool isOverDroppedBomb,
        bool isHoldingInteract,
        bool isSwitchingWeapon = false)
    {
        MatchPlayerId = matchPlayerId;
        Role = role;
        IsAlive = isAlive;
        IsConnected = isConnected;
        Position = position;
        IsStationary = isStationary;
        IsInsideBombSite = isInsideBombSite;
        IsNearBomb = isNearBomb;
        IsOverDroppedBomb = isOverDroppedBomb;
        IsHoldingInteract = isHoldingInteract;
        IsSwitchingWeapon = isSwitchingWeapon;
    }

    public bool HasValidIdentity => MatchPlayerId > 0;

    public bool HasFinitePosition =>
        float.IsFinite(Position.X) && float.IsFinite(Position.Y);
}
