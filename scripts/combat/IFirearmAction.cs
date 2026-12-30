using Godot;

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
