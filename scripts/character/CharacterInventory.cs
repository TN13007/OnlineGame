using System;
using System.Collections.Generic;
using System.Text;
using Godot;

/// <summary>
/// Owns the Character's four shared carried-item slots, stack quantities and selected entry.
/// Weapon and objective behavior remain with their respective runtime owners.
/// </summary>
public partial class CharacterInventory : Node2D
{
    public const int SlotCapacity = 4;
    // The objective Bomb is a single match-wide instance, not a firearm type.
    public const string BombInstanceId = "objective_bomb";

    private sealed class Entry
    {
        public InventoryItemDefinition Definition { get; }
        public string InstanceId { get; }
        public int Quantity { get; set; }
        public IInventoryItemRuntime? Runtime { get; }

        public Entry(InventoryItemDefinition definition, string instanceId, int quantity, IInventoryItemRuntime? runtime)
        {
            Definition = definition;
            InstanceId = instanceId;
            Quantity = quantity;
            Runtime = runtime;
        }
    }

    private readonly List<Entry> _items = new();
    private readonly Dictionary<string, Entry> _itemsByInstanceId = new(StringComparer.Ordinal);
    private string _selectedItemInstanceId = string.Empty;
    private bool _initialized;
    private CharacterBody2D? _owner;
    private Node2D? _itemRuntimes;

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

    public void Initialize(CharacterBody2D owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_initialized)
        {
            return;
        }

        Node2D? itemRuntimes = GetNodeOrNull<Node2D>("ItemRuntimes");
        if (itemRuntimes is null)
        {
            GD.PushError($"CharacterInventory at {GetPath()} requires an ItemRuntimes child.");
            return;
        }

        _owner = owner;
        _itemRuntimes = itemRuntimes;

        foreach (Node child in itemRuntimes.GetChildren())
        {
            if (child is not IInventoryItemRuntime runtime)
            {
                continue;
            }

            InventoryItemDefinition definition = runtime.ItemDefinition;
            if (string.IsNullOrWhiteSpace(runtime.InstanceId)
                || definition is null
                || string.IsNullOrWhiteSpace(definition.ItemId)
                || string.IsNullOrWhiteSpace(definition.DisplayName))
            {
                GD.PushError($"Inventory runtime '{child.GetPath()}' requires a valid definition and stable InstanceId.");
                continue;
            }

            if (!definition.TryValidate(out string error))
            {
                GD.PushError($"Inventory runtime '{child.GetPath()}' has an invalid item definition: {error}");
                continue;
            }

            if (child is ICharacterOwnedItemRuntime playerOwnedRuntime)
            {
                playerOwnedRuntime.Initialize(owner);
            }

            if (!TryAddInstance(definition, runtime.InstanceId, runtime))
            {
                GD.PushError($"CharacterInventory at {GetPath()} could not add runtime instance '{runtime.InstanceId}'.");
            }
        }

        _initialized = true;
        Entry? defaultEntry = FindFirstRuntimeItem() ?? (_items.Count > 0 ? _items[0] : null);
        if (defaultEntry is not null)
        {
            TrySelectItem(defaultEntry.InstanceId);
        }
    }

    /// <summary>
    /// Adds one non-stackable item instance. ItemId may repeat; InstanceId may not.
    /// </summary>
    public bool TryAddInstance(
        InventoryItemDefinition definition,
        string instanceId,
        IInventoryItemRuntime? runtime = null,
        bool notifyChanged = true)
    {
        if (definition is null
            || !definition.TryValidate(out _)
            || definition.MaxStack != 1
            || string.IsNullOrWhiteSpace(instanceId))
        {
            return false;
        }

        if (runtime is not null
            && (!string.Equals(runtime.InstanceId, instanceId, StringComparison.Ordinal)
                || !ReferenceEquals(runtime.ItemDefinition, definition)))
        {
            return false;
        }

        if (_itemsByInstanceId.ContainsKey(instanceId) || !HasFreeSlot)
        {
            return false;
        }

        Entry entry = new(definition, instanceId, 1, runtime);
        _items.Add(entry);
        _itemsByInstanceId.Add(instanceId, entry);
        if (!_itemsByInstanceId.ContainsKey(SelectedItemInstanceId))
        {
            if (notifyChanged)
            {
                SelectedItemInstanceId = instanceId;
            }
            else
            {
                _selectedItemInstanceId = instanceId;
            }
        }
        else if (notifyChanged)
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    /// <summary>
    /// Adds a runtime-backed item to this Character and registers its Inventory entry.
    /// Notifications can be deferred until a coordinating transaction commits.
    /// </summary>
    internal bool TryAddRuntimeNode(Node runtimeNode, bool notifyChanged)
    {
        if (!_initialized
            || _owner is null
            || !GodotObject.IsInstanceValid(_owner)
            || _itemRuntimes is null
            || !GodotObject.IsInstanceValid(_itemRuntimes)
            || runtimeNode is null
            || runtimeNode.GetParent() is not null
            || runtimeNode is not IInventoryItemRuntime runtime
            || runtime.ItemDefinition is null
            || runtimeNode is not ICharacterOwnedItemRuntime ownedRuntime)
        {
            return false;
        }

        _itemRuntimes.AddChild(runtimeNode);
        ownedRuntime.Initialize(_owner);
        if (TryAddInstance(runtime.ItemDefinition, runtime.InstanceId, runtime, notifyChanged))
        {
            return true;
        }

        _itemRuntimes.RemoveChild(runtimeNode);
        runtimeNode.QueueFree();
        return false;
    }

    /// <summary>
    /// Publishes one Inventory change after a coordinated multi-owner operation commits.
    /// </summary>
    internal void NotifyInventoryChanged()
    {
        InventoryChanged?.Invoke();
    }

    /// <summary>
    /// Adds stackable units, filling existing stacks before using free slots.
    /// acceptedQuantity reports the exact amount accepted when the Inventory is full.
    /// </summary>
    public bool TryAddQuantity(
        InventoryItemDefinition definition,
        int quantity,
        out int acceptedQuantity,
        bool notifyChanged = true)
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
            if (entry.Runtime is not null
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
            if (notifyChanged)
            {
                SelectedItemInstanceId = _items[0].InstanceId;
            }
            else
            {
                _selectedItemInstanceId = _items[0].InstanceId;
            }
        }
        else if (notifyChanged)
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    public bool TryRemoveQuantity(string instanceId, int quantity, bool notifyChanged = true)
    {
        if (quantity <= 0
            || !_itemsByInstanceId.TryGetValue(instanceId, out Entry? entry)
            || quantity > entry.Quantity)
        {
            return false;
        }

        if (quantity == entry.Quantity)
        {
            return RemoveItem(instanceId, notifyChanged);
        }

        entry.Quantity -= quantity;
        if (notifyChanged)
        {
            InventoryChanged?.Invoke();
        }
        return true;
    }

    public bool RemoveItem(string instanceId, bool notifyChanged = true)
    {
        if (!_itemsByInstanceId.Remove(instanceId, out Entry? entry))
        {
            return false;
        }

        _items.Remove(entry);
        if (string.Equals(SelectedItemInstanceId, instanceId, StringComparison.Ordinal))
        {
            Entry? fallback = FindFirstRuntimeItem() ?? (_items.Count > 0 ? _items[0] : null);
            string fallbackId = fallback?.InstanceId ?? string.Empty;
            if (notifyChanged)
            {
                SelectedItemInstanceId = fallbackId;
            }
            else
            {
                _selectedItemInstanceId = fallbackId;
            }
        }
        else if (notifyChanged)
        {
            InventoryChanged?.Invoke();
        }

        return true;
    }

    public bool AddBombItem()
    {
        if (BombDefinition is not InventoryItemDefinition definition)
        {
            GD.PushError("CharacterInventory requires an assigned BombDefinition.");
            return false;
        }

        if (!definition.TryValidate(out string error))
        {
            GD.PushError($"CharacterInventory has an invalid BombDefinition: {error}");
            return false;
        }

        if (definition.MaxStack != 1)
        {
            GD.PushError("CharacterInventory requires BombDefinition.MaxStack to be 1.");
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
        Entry? defaultEntry = FindFirstRuntimeItem() ?? (_items.Count > 0 ? _items[0] : null);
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

    public InventoryItemDefinition? GetDefinitionAt(int index)
    {
        return index >= 0 && index < _items.Count ? _items[index].Definition : null;
    }

    public string GetInstanceIdAt(int index)
    {
        return index >= 0 && index < _items.Count ? _items[index].InstanceId : string.Empty;
    }

    public int GetQuantity(string instanceId)
    {
        return _itemsByInstanceId.TryGetValue(instanceId, out Entry? entry) ? entry.Quantity : 0;
    }

    /// <summary>
    /// Resolves the authored definition for a carried entry without exposing its private Entry object.
    /// </summary>
    public bool TryGetItemDefinition(string instanceId, out InventoryItemDefinition? definition)
    {
        if (_itemsByInstanceId.TryGetValue(instanceId, out Entry? entry))
        {
            definition = entry.Definition;
            return true;
        }

        definition = null;
        return false;
    }

    /// <summary>
    /// Resolves a carried runtime by its stable entry identity without exposing Inventory internals.
    /// </summary>
    internal bool TryGetRuntime(string instanceId, out IInventoryItemRuntime? runtime)
    {
        if (_itemsByInstanceId.TryGetValue(instanceId, out Entry? entry)
            && entry.Runtime is not null)
        {
            runtime = entry.Runtime;
            return true;
        }

        runtime = null;
        return false;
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

    private Entry? GetSelectedEntry()
    {
        return _itemsByInstanceId.TryGetValue(SelectedItemInstanceId, out Entry? entry) ? entry : null;
    }

    private Entry? FindFirstRuntimeItem()
    {
        return _items.Find(item => item.Runtime is not null);
    }

    private Entry? FindByItemId(string itemId)
    {
        return _items.Find(item => string.Equals(item.Definition.ItemId, itemId, StringComparison.Ordinal));
    }
}
