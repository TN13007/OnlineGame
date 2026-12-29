using Godot;

/// <summary>
/// Minimal contract for an equipped item with predicted presentation and authoritative use.
/// </summary>
public interface IUsableItem
{
    string ItemId { get; }
    string DisplayName { get; }
    string InstanceId { get; }
    InventoryItemDefinition ItemDefinition { get; }
    bool IsAutomatic { get; }
    void Initialize(CharacterBody2D owner);
    bool PredictShot(long shotId, Vector2 origin, Vector2 direction);
    ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction, int sourceMatchPlayerId);
    void ConfirmShot(long shotId, ShotResult result);
    void ShowRemoteShot(Vector2 origin, ShotResult result);
    void RejectShot(long shotId);
}
