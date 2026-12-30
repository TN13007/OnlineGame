using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns Character-local firearm action routing and shot-prediction correlation.
/// Inventory remains responsible only for carried membership and selection.
/// </summary>
public sealed class CharacterWeaponActions
{
    private readonly CharacterInventory _inventory;
    private readonly Dictionary<long, IFirearmAction> _pendingShots = new();

    public CharacterWeaponActions(CharacterInventory inventory)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
    }

    public bool IsSelectedAutomatic =>
        TryGetSelectedFirearm(out IFirearmAction? firearm) && firearm?.IsAutomatic == true;

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        if (shotId <= 0
            || _pendingShots.ContainsKey(shotId)
            || !TryGetSelectedFirearm(out IFirearmAction? firearm)
            || firearm is null
            || !firearm.PredictShot(shotId, origin, direction))
        {
            return false;
        }

        _pendingShots.Add(shotId, firearm);
        return true;
    }

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction, int sourceMatchPlayerId)
    {
        return TryGetSelectedFirearm(out IFirearmAction? firearm) && firearm is not null
            ? firearm.ResolveAuthoritativeShot(origin, direction, sourceMatchPlayerId)
            : ShotResult.NotFired;
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        if (_pendingShots.Remove(shotId, out IFirearmAction? firearm)
            && firearm is not null
            && IsRuntimeAvailable(firearm))
        {
            firearm.ConfirmShot(shotId, result);
        }
    }

    public void ShowRemoteShot(string weaponInstanceId, Vector2 origin, ShotResult result)
    {
        if (_inventory.TryGetRuntime(weaponInstanceId, out IInventoryItemRuntime? runtime)
            && runtime is IFirearmAction firearm
            && IsRuntimeAvailable(firearm))
        {
            firearm.ShowRemoteShot(origin, result);
        }
    }

    public void RejectShot(long shotId)
    {
        if (_pendingShots.Remove(shotId, out IFirearmAction? firearm)
            && firearm is not null
            && IsRuntimeAvailable(firearm))
        {
            firearm.RejectShot(shotId);
        }
    }

    public void HandleInventoryChanged()
    {
        List<long>? staleShotIds = null;

        foreach (KeyValuePair<long, IFirearmAction> pendingShot in _pendingShots)
        {
            if (IsRuntimeAvailable(pendingShot.Value))
            {
                continue;
            }

            if (IsRuntimeValid(pendingShot.Value))
            {
                pendingShot.Value.RejectShot(pendingShot.Key);
            }

            staleShotIds ??= new List<long>();
            staleShotIds.Add(pendingShot.Key);
        }

        if (staleShotIds is null)
        {
            return;
        }

        foreach (long shotId in staleShotIds)
        {
            _pendingShots.Remove(shotId);
        }
    }

    public void ResetForRound()
    {
        _pendingShots.Clear();
    }

    private bool TryGetSelectedFirearm(out IFirearmAction? firearm)
    {
        if (_inventory.TryGetRuntime(_inventory.SelectedItemInstanceId, out IInventoryItemRuntime? runtime)
            && runtime is IFirearmAction selectedFirearm
            && IsRuntimeValid(selectedFirearm))
        {
            firearm = selectedFirearm;
            return true;
        }

        firearm = null;
        return false;
    }

    private bool IsRuntimeAvailable(IFirearmAction firearm)
    {
        return firearm is IInventoryItemRuntime itemRuntime
            && _inventory.TryGetRuntime(itemRuntime.InstanceId, out IInventoryItemRuntime? currentRuntime)
            && ReferenceEquals(currentRuntime, itemRuntime)
            && IsRuntimeValid(firearm);
    }

    private static bool IsRuntimeValid(IFirearmAction firearm)
    {
        return firearm is not GodotObject godotObject || GodotObject.IsInstanceValid(godotObject);
    }
}
