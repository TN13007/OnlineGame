using Godot;

/// <summary>Result of one authoritative melee attempt. A performed attack may miss or be blocked.</summary>
public readonly struct MeleeAttackResult
{
    public bool WasPerformed { get; }
    public bool Hit { get; }
    public bool DamagedTarget { get; }
    public Vector2 HitPosition { get; }
    public Vector2 HitNormal { get; }
    public Vector2 Direction { get; }

    public MeleeAttackResult(
        bool wasPerformed,
        bool hit,
        bool damagedTarget,
        Vector2 hitPosition,
        Vector2 hitNormal,
        Vector2 direction)
    {
        WasPerformed = wasPerformed;
        Hit = hit;
        DamagedTarget = damagedTarget;
        HitPosition = hitPosition;
        HitNormal = hitNormal;
        Direction = direction;
    }

    public static MeleeAttackResult NotPerformed => default;
}
