using Godot;

/// <summary>
/// Describes whether a weapon use produced a shot and what that shot hit.
/// </summary>
public readonly struct ShotResult
{
    public bool WasFired { get; }
    public bool Hit { get; }
    public bool DamagedTarget { get; }
    public Vector2 HitPosition { get; }
    public Vector2 HitNormal { get; }
    public Vector2 Direction { get; }

    public ShotResult(
        bool wasFired,
        bool hit,
        bool damagedTarget,
        Vector2 hitPosition,
        Vector2 hitNormal,
        Vector2 direction)
    {
        WasFired = wasFired;
        Hit = hit;
        DamagedTarget = damagedTarget;
        HitPosition = hitPosition;
        HitNormal = hitNormal;
        Direction = direction;
    }

    public static ShotResult NotFired => default;
}
