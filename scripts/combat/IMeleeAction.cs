using Godot;

/// <summary>
/// Capability implemented only by runtimes that perform close-range melee attacks.
/// It is intentionally separate from firearm actions and has no generic item-use method.
/// </summary>
public interface IMeleeAction
{
    bool PredictAttack(long attackId, Vector2 origin, Vector2 direction);
    MeleeAttackResult ResolveAuthoritativeAttack(Vector2 origin, Vector2 direction, int sourceMatchPlayerId);
    void ConfirmAttack(long attackId, MeleeAttackResult result);
    void ShowRemoteAttack(Vector2 origin, MeleeAttackResult result);
    void RejectAttack(long attackId);
}
