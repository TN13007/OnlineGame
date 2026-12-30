using Godot;

/// <summary>
/// Identifies one concrete runtime associated with a carried Inventory entry.
/// It deliberately contains no item-use or weapon-specific action methods.
/// </summary>
public interface IInventoryItemRuntime
{
    InventoryItemDefinition ItemDefinition { get; }
    string InstanceId { get; }
}

/// <summary>
/// Optional initialization capability for a runtime attached to a Player.
/// </summary>
public interface IPlayerOwnedItemRuntime
{
    void Initialize(CharacterBody2D owner);
}

/// <summary>
/// Firearm-specific actions. Other item mechanisms must not implement shot methods.
/// </summary>
public interface IFirearmAction
{
    bool IsAutomatic { get; }
    bool PredictShot(long shotId, Vector2 origin, Vector2 direction);
    ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction, int sourceMatchPlayerId);
    void ConfirmShot(long shotId, ShotResult result);
    void ShowRemoteShot(Vector2 origin, ShotResult result);
    void RejectShot(long shotId);
}
