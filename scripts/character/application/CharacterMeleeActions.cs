using System.Collections.Generic;
using Godot;

/// <summary>
/// Coordinates the selected melee capability and correlates local predicted attacks.
/// It does not own Inventory membership or network sender validation.
/// </summary>
public sealed class CharacterMeleeActions
{
    private readonly CharacterInventory _inventory;
    private readonly Dictionary<long, IMeleeAction> _pendingAttacks = new();

    public CharacterMeleeActions(CharacterInventory inventory)
    {
        _inventory = inventory;
    }

    public bool HasSelectedMeleeAction => TryGetSelectedAction(out _);

    public bool PredictAttack(long attackId, Vector2 origin, Vector2 direction)
    {
        if (attackId <= 0
            || _pendingAttacks.ContainsKey(attackId)
            || !TryGetSelectedAction(out IMeleeAction? action)
            || !action!.PredictAttack(attackId, origin, direction))
        {
            return false;
        }

        _pendingAttacks.Add(attackId, action);
        return true;
    }

    public MeleeAttackResult ResolveAuthoritativeAttack(
        Vector2 origin,
        Vector2 direction,
        int sourceMatchPlayerId)
    {
        return TryGetSelectedAction(out IMeleeAction? action)
            ? action!.ResolveAuthoritativeAttack(origin, direction, sourceMatchPlayerId)
            : MeleeAttackResult.NotPerformed;
    }

    public void ConfirmAttack(long attackId, MeleeAttackResult result)
    {
        if (!_pendingAttacks.Remove(attackId, out IMeleeAction? action) || !IsRuntimeAvailable(action))
        {
            return;
        }

        action!.ConfirmAttack(attackId, result);
    }

    public void ShowRemoteAttack(string instanceId, Vector2 origin, MeleeAttackResult result)
    {
        if (_inventory.TryGetRuntime(instanceId, out IInventoryItemRuntime? runtime)
            && runtime is IMeleeAction action
            && IsRuntimeAvailable(action))
        {
            action.ShowRemoteAttack(origin, result);
        }
    }

    public void RejectAttack(long attackId)
    {
        if (_pendingAttacks.Remove(attackId, out IMeleeAction? action)
            && action is not null
            && IsRuntimeValid(action))
        {
            action.RejectAttack(attackId);
        }
    }

    public void HandleInventoryChanged()
    {
        List<long>? staleAttackIds = null;

        foreach (KeyValuePair<long, IMeleeAction> pendingAttack in _pendingAttacks)
        {
            if (IsRuntimeAvailable(pendingAttack.Value))
            {
                continue;
            }

            if (IsRuntimeValid(pendingAttack.Value))
            {
                pendingAttack.Value.RejectAttack(pendingAttack.Key);
            }

            staleAttackIds ??= new List<long>();
            staleAttackIds.Add(pendingAttack.Key);
        }

        if (staleAttackIds is null)
        {
            return;
        }

        foreach (long attackId in staleAttackIds)
        {
            _pendingAttacks.Remove(attackId);
        }
    }

    public void ResetForRound()
    {
        foreach (KeyValuePair<long, IMeleeAction> pendingAttack in _pendingAttacks)
        {
            if (IsRuntimeValid(pendingAttack.Value))
            {
                pendingAttack.Value.RejectAttack(pendingAttack.Key);
            }
        }

        _pendingAttacks.Clear();
    }

    private bool TryGetSelectedAction(out IMeleeAction? action)
    {
        action = null;
        if (!_inventory.TryGetRuntime(_inventory.SelectedItemInstanceId, out IInventoryItemRuntime? runtime)
            || runtime is not IMeleeAction candidate
            || !IsRuntimeAvailable(candidate))
        {
            return false;
        }

        action = candidate;
        return true;
    }

    private bool IsRuntimeAvailable(IMeleeAction action)
    {
        return action is IInventoryItemRuntime runtime
            && _inventory.TryGetRuntime(runtime.InstanceId, out IInventoryItemRuntime? current)
            && ReferenceEquals(current, runtime)
            && IsRuntimeValid(action);
    }

    private static bool IsRuntimeValid(IMeleeAction action)
    {
        return action is not GodotObject godotObject || GodotObject.IsInstanceValid(godotObject);
    }
}
