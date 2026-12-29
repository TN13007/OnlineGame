using System;
using System.Collections.Generic;
using System.Text;
using Godot;

/// <summary>
/// Owns the Player's four shared carried-item slots, stack quantities and selected entry.
/// Weapon and objective behavior remain with their respective runtime owners.
/// </summary>
public partial class PlayerInventory : Node2D
{
    public const int SlotCapacity = 4;
    // The objective Bomb is a single match-wide instance, not a firearm type.
    public const string BombInstanceId = "objective_bomb";

    private sealed class Entry
    {
        public InventoryItemDefinition Definition { get; }
        public string InstanceId { get; }
        public int Quantity { get; set; }
        public IUsableItem? UsableItem { get; }

        public Entry(InventoryItemDefinition definition, string instanceId, int quantity, IUsableItem? usableItem)
        {
            Definition = definition;
            InstanceId = instanceId;
            Quantity = quantity;
            UsableItem = usableItem;
        }
    }

    private readonly List<Entry> _items = new();
    private readonly Dictionary<string, Entry> _itemsByInstanceId = new(StringComparer.Ordinal);
    private readonly Dictionary<long, IUsableItem> _pendingShots = new();
    private string _selectedItemInstanceId = string.Empty;
    private bool _initialized;

    [Export]
    public InventoryItemDefinition? BombDefinition { get; set; }

    [Export]
    public string SelectedItemInstanceId
    {
        get => _selectedItemInstanceId;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_selectedItemInstanceId, next, StringComparison.Ordinal))
            {
                return;
            }

            _selectedItemInstanceId = next;
            InventoryChanged?.Invoke();
        }
    }

    public event Action? InventoryChanged;

    public int UsedSlots => _items.Count;
    public int FreeSlots => SlotCapacity - UsedSlots;
    public bool HasFreeSlot => FreeSlots > 0;
    public bool HasBombItem => BombDefinition is not null
        && FindByItemId(BombDefinition.ItemId) is not null;
    public bool IsBombSelected => BombDefinition is not null
        && GetSelectedEntry()?.Definition.ItemId == BombDefinition.ItemId;
    public bool IsSelectedAutomatic => GetSelectedEntry()?.UsableItem?.IsAutomatic == true;

    public void Initialize(CharacterBody2D owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_initialized)
        {
            return;
        }

        Node2D? weapons = GetNodeOrNull<Node2D>("Weapons");
        if (weapons is null)
        {
            GD.PushError($"PlayerInventory at {GetPath()} requires a Weapons child.");
            return;
        }

        foreach (Node child in weapons.GetChildren())
        {
            if (child is not IUsableItem weapon)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(weapon.InstanceId)
                || string.IsNullOrWhiteSpace(weapon.ItemId)
                || string.IsNullOrWhiteSpace(weapon.DisplayName))
            {
                GD.PushError($"Inventory weapon '{child.GetPath()}' requires a valid definition and stable InstanceId.");
                continue;
            }

            if (!weapon.ItemDefinition.TryValidate(out string error))
            {
                GD.PushError($"Inventory weapon '{child.GetPath()}' has an invalid definition: {error}");
                continue;
            }

            weapon.Initialize(owner);
            if (!TryAddInstance(weapon.ItemDefinition, weapon.InstanceId, weapon))
            {
                GD.PushError($"PlayerInventory at {GetPath()} could not add weapon instance '{weapon.InstanceId}'.");
            }
        }

        _initialized = true;
        Entry? defaultEntry = FindFirstWeapon() ?? (_items.Count > 0 ? _items[0] : null);
        if (defaultEntry is not null)
        {
            TrySelectItem(defaultEntry.InstanceId);
        }
    }

    /// <summary>
    /// Adds one non-stackable item instance. ItemId may repeat; InstanceId may not.
    /// </summary>
    public bool TryAddInstance(InventoryItemDefinition definition, string instanceId, IUsableItem? usableItem = null)
    {
        if (definition is null
            || !definition.TryValidate(out _)
            || definition.MaxStack != 1
            || string.IsNullOrWhiteSpace(instanceId))
        {
            return false;
        }

        if (usableItem is not null
            && (!string.Equals(usableItem.InstanceId, instanceId, StringComparison.Ordinal)
                || !ReferenceEquals(usableItem.ItemDefinition, definition)))
        {
            return false;
        }

        if (_itemsByInstanceId.ContainsKey(instanceId) || !HasFreeSlot)
        {
            return false;
        }

        Entry entry = new(definition, instanceId, 1, usableItem);
        _items.Add(entry);
        _itemsByInstanceId.Add(instanceId, entry);
        if (!_itemsByInstanceId.ContainsKey(SelectedItemInstanceId))
        {
            SelectedItemInstanceId = instanceId;
        }
        else
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    /// <summary>
    /// Adds stackable units, filling existing stacks before using free slots.
    /// acceptedQuantity reports the exact amount accepted when the Inventory is full.
    /// </summary>
    public bool TryAddQuantity(InventoryItemDefinition definition, int quantity, out int acceptedQuantity)
    {
        acceptedQuantity = 0;
        if (definition is null
            || quantity <= 0
            || !definition.TryValidate(out _)
            || definition.MaxStack <= 1)
        {
            return false;
        }

        foreach (Entry entry in _items)
        {
            if (string.Equals(entry.Definition.ItemId, definition.ItemId, StringComparison.Ordinal)
                && !ReferenceEquals(entry.Definition, definition))
            {
                return false;
            }
        }

        int remaining = quantity;
        foreach (Entry entry in _items)
        {
            if (entry.UsableItem is not null
                || !ReferenceEquals(entry.Definition, definition)
                || entry.Quantity >= definition.MaxStack)
            {
                continue;
            }

            int amount = Math.Min(remaining, definition.MaxStack - entry.Quantity);
            entry.Quantity += amount;
            acceptedQuantity += amount;
            remaining -= amount;
            if (remaining == 0)
            {
                break;
            }
        }

        while (remaining > 0 && HasFreeSlot)
        {
            int stackQuantity = Math.Min(remaining, definition.MaxStack);
            string instanceId;
            do
            {
                instanceId = Guid.NewGuid().ToString("N");
            }
            while (_itemsByInstanceId.ContainsKey(instanceId));

            Entry entry = new(definition, instanceId, stackQuantity, null);
            _items.Add(entry);
            _itemsByInstanceId.Add(instanceId, entry);
            acceptedQuantity += stackQuantity;
            remaining -= stackQuantity;
        }

        if (acceptedQuantity <= 0)
        {
            return false;
        }

        if (!_itemsByInstanceId.ContainsKey(SelectedItemInstanceId) && _items.Count > 0)
        {
            SelectedItemInstanceId = _items[0].InstanceId;
        }
        else
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    public bool TryRemoveQuantity(string instanceId, int quantity)
    {
        if (quantity <= 0
            || !_itemsByInstanceId.TryGetValue(instanceId, out Entry? entry)
            || quantity > entry.Quantity)
        {
            return false;
        }

        if (quantity == entry.Quantity)
        {
            return RemoveItem(instanceId);
        }

        entry.Quantity -= quantity;
        InventoryChanged?.Invoke();
        return true;
    }

    public bool RemoveItem(string instanceId)
    {
        if (!_itemsByInstanceId.Remove(instanceId, out Entry? entry))
        {
            return false;
        }

        _items.Remove(entry);
        foreach (long shotId in new List<long>(_pendingShots.Keys))
        {
            if (ReferenceEquals(_pendingShots[shotId], entry.UsableItem))
            {
                _pendingShots.Remove(shotId);
            }
        }

        if (string.Equals(SelectedItemInstanceId, instanceId, StringComparison.Ordinal))
        {
            Entry? fallback = FindFirstWeapon() ?? (_items.Count > 0 ? _items[0] : null);
            SelectedItemInstanceId = fallback?.InstanceId ?? string.Empty;
        }
        else
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    public bool AddBombItem()
    {
        if (BombDefinition is not InventoryItemDefinition definition)
        {
            GD.PushError("PlayerInventory requires an assigned BombDefinition.");
            return false;
        }

        if (!definition.TryValidate(out string error))
        {
            GD.PushError($"PlayerInventory has an invalid BombDefinition: {error}");
            return false;
        }

        if (definition.MaxStack != 1)
        {
            GD.PushError("PlayerInventory requires BombDefinition.MaxStack to be 1.");
            return false;
        }

        Entry? carriedBomb = FindByItemId(definition.ItemId);
        if (carriedBomb is not null)
        {
            return string.Equals(carriedBomb.InstanceId, BombInstanceId, StringComparison.Ordinal);
        }

        return TryAddInstance(definition, BombInstanceId);
    }

    public bool RemoveBombItem()
    {
        if (BombDefinition is null)
        {
            return false;
        }

        Entry? bomb = FindByItemId(BombDefinition.ItemId);
        return bomb is not null && RemoveItem(bomb.InstanceId);
    }

    public void ResetForRound()
    {
        RemoveBombItem();
        _pendingShots.Clear();
        Entry? defaultEntry = FindFirstWeapon() ?? (_items.Count > 0 ? _items[0] : null);
        if (defaultEntry is not null)
        {
            TrySelectItem(defaultEntry.InstanceId);
        }
    }

    public bool TrySelectItem(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId) || !_itemsByInstanceId.ContainsKey(instanceId))
        {
            return false;
        }

        SelectedItemInstanceId = instanceId;
        return true;
    }

    public string GetInstanceIdAt(int index)
    {
        return index >= 0 && index < _items.Count ? _items[index].InstanceId : string.Empty;
    }

    public int GetQuantity(string instanceId)
    {
        return _itemsByInstanceId.TryGetValue(instanceId, out Entry? entry) ? entry.Quantity : 0;
    }

    public string GetCycledInstanceId(int direction)
    {
        if (_items.Count == 0 || direction == 0)
        {
            return string.Empty;
        }

        int currentIndex = _items.FindIndex(
            item => string.Equals(item.InstanceId, SelectedItemInstanceId, StringComparison.Ordinal));
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int step = direction > 0 ? 1 : -1;
        int nextIndex = (currentIndex + step + _items.Count) % _items.Count;
        return _items[nextIndex].InstanceId;
    }

    public string GetHudText()
    {
        StringBuilder text = new();
        for (int index = 0; index < _items.Count; index++)
        {
            if (index > 0)
            {
                text.Append("    ");
            }

            Entry item = _items[index];
            bool selected = string.Equals(item.InstanceId, SelectedItemInstanceId, StringComparison.Ordinal);
            if (selected)
            {
                text.Append("▶ ");
            }

            text.Append('[').Append(index + 1).Append("] ").Append(item.Definition.DisplayName);
            if (item.Quantity > 1)
            {
                text.Append(" x").Append(item.Quantity);
            }
        }

        return text.ToString();
    }

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        IUsableItem? weapon = GetSelectedEntry()?.UsableItem;
        if (weapon is null || !weapon.PredictShot(shotId, origin, direction))
        {
            return false;
        }

        _pendingShots[shotId] = weapon;
        return true;
    }

    public ShotResult ResolveAuthoritativeShot(
        Vector2 origin,
        Vector2 direction,
        int sourceMatchPlayerId)
    {
        return GetSelectedEntry()?.UsableItem?.ResolveAuthoritativeShot(
            origin,
            direction,
            sourceMatchPlayerId)
            ?? ShotResult.NotFired;
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        if (_pendingShots.Remove(shotId, out IUsableItem? weapon))
        {
            weapon.ConfirmShot(shotId, result);
        }
    }

    public void ShowRemoteShot(string weaponInstanceId, Vector2 origin, ShotResult result)
    {
        if (_itemsByInstanceId.TryGetValue(weaponInstanceId, out Entry? entry))
        {
            entry.UsableItem?.ShowRemoteShot(origin, result);
        }
    }

    public void RejectShot(long shotId)
    {
        if (_pendingShots.Remove(shotId, out IUsableItem? weapon))
        {
            weapon.RejectShot(shotId);
        }
    }

    private Entry? GetSelectedEntry()
    {
        return _itemsByInstanceId.TryGetValue(SelectedItemInstanceId, out Entry? entry) ? entry : null;
    }

    private Entry? FindFirstWeapon()
    {
        return _items.Find(item => item.UsableItem is not null);
    }

    private Entry? FindByItemId(string itemId)
    {
        return _items.Find(item => string.Equals(item.Definition.ItemId, itemId, StringComparison.Ordinal));
    }
}
