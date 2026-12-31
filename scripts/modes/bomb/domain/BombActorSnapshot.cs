using System.Numerics;

/// <summary>
/// Immutable engine-independent actor facts sampled by the Host for one Bomb objective step.
/// Contains no Character, Godot node, PeerId, Match controller or transport reference.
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
    public bool IsHoldingInteract { get; }

    public BombActorSnapshot(
        int matchPlayerId, CombatRole role, bool isAlive, bool isConnected,
        Vector2 position, bool isStationary, bool isInsideBombSite,
        bool isNearBomb, bool isHoldingInteract)
    {
        MatchPlayerId = matchPlayerId;
        Role = role;
        IsAlive = isAlive;
        IsConnected = isConnected;
        Position = position;
        IsStationary = isStationary;
        IsInsideBombSite = isInsideBombSite;
        IsNearBomb = isNearBomb;
        IsHoldingInteract = isHoldingInteract;
    }

    public bool HasValidIdentity => MatchPlayerId > 0;
    public bool HasFinitePosition => float.IsFinite(Position.X) && float.IsFinite(Position.Y);
}
