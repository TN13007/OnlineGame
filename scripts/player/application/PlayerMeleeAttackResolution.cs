using Godot;

/// <summary>
/// Atomic Player-facing result for one authoritative melee attempt. It keeps the
/// selected runtime identity and the origin used for the Host query together.
/// </summary>
public readonly struct PlayerMeleeAttackResolution
{
    public string WeaponInstanceId { get; }
    public Vector2 Origin { get; }
    public MeleeAttackResult Result { get; }

    public PlayerMeleeAttackResolution(
        string weaponInstanceId,
        Vector2 origin,
        MeleeAttackResult result)
    {
        WeaponInstanceId = weaponInstanceId;
        Origin = origin;
        Result = result;
    }
}
