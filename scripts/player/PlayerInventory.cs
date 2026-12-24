using System;
using System.Collections.Generic;
using System.Text;
using Godot;

/// <summary>
/// Owns the Player's carried item list and selected item. Objective and weapon rules stay
/// with their respective owners; this node only projects membership and routes weapon use.
/// </summary>
public partial class PlayerInventory : Node2D
{
    public const string DefaultWeaponItemId = "pistol";
    public const string BombItemId = "bomb";
    public const string BombDisplayName = "Bomb";

    private sealed class Entry
    {
        public string ItemId { get; }
        public string DisplayName { get; }
        public Node2D? PresentationNode { get; }
        public IUsableItem? Weapon { get; }

        public Entry(string itemId, string displayName, Node2D? presentationNode, IUsableItem? weapon)
        {
            ItemId = itemId;
            DisplayName = displayName;
            PresentationNode = presentationNode;
            Weapon = weapon;
        }
    }

    private readonly List<Entry> _items = new();
    private readonly Dictionary<string, Entry> _itemsById = new(StringComparer.Ordinal);
    private readonly Dictionary<long, IUsableItem> _pendingShots = new();
    private string _selectedItemId = DefaultWeaponItemId;
    private bool _initialized;

    [Export]
    public string SelectedItemId
    {
        get => _selectedItemId;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_selectedItemId, next, StringComparison.Ordinal))
            {
                return;
            }

            _selectedItemId = next;
            UpdatePresentation();
            InventoryChanged?.Invoke();
        }
    }

    public event Action? InventoryChanged;

    public int ItemCount => _items.Count;
    public bool HasBombItem => _itemsById.ContainsKey(BombItemId);
    public bool IsBombSelected => string.Equals(SelectedItemId, BombItemId, StringComparison.Ordinal);
    public bool IsSelectedAutomatic => GetSelectedEntry()?.Weapon?.IsAutomatic == true;
    public string SelectedItemDisplayName => GetSelectedEntry()?.DisplayName ?? string.Empty;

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
            if (child is not Node2D weaponNode || child is not IUsableItem weapon)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(weapon.ItemId)
                || string.IsNullOrWhiteSpace(weapon.DisplayName))
            {
                GD.PushError($"Inventory weapon '{weaponNode.GetPath()}' requires a stable ItemId and DisplayName.");
                continue;
            }

            weapon.Initialize(owner);
            if (!TryAddItem(weapon.ItemId, weapon.DisplayName, weaponNode, weapon))
            {
                GD.PushError($"PlayerInventory at {GetPath()} contains duplicate item ID '{weapon.ItemId}'.");
            }
        }

        _initialized = true;
        if (!_itemsById.ContainsKey(SelectedItemId))
        {
            Entry? firstWeapon = FindFirstWeapon();
            SelectedItemId = firstWeapon?.ItemId ?? (_items.Count > 0 ? _items[0].ItemId : string.Empty);
        }
        else
        {
            UpdatePresentation();
        }
    }

    /// <summary>
    /// Adds an item entry without creating or owning its gameplay object.
    /// BombModeController calls this only after its authoritative objective accepts pickup.
    /// </summary>
    public bool TryAddItem(
        string itemId,
        string displayName,
        Node2D? presentationNode = null,
        IUsableItem? weapon = null)
    {
        if (string.IsNullOrWhiteSpace(itemId)
            || string.IsNullOrWhiteSpace(displayName)
            || (weapon is not null && !string.Equals(weapon.ItemId, itemId, StringComparison.Ordinal)))
        {
            return false;
        }

        if (_itemsById.ContainsKey(itemId))
        {
            return true;
        }

        Entry entry = new(itemId, displayName, presentationNode, weapon);
        _items.Add(entry);
        _itemsById.Add(itemId, entry);
        UpdatePresentation();
        InventoryChanged?.Invoke();
        return true;
    }

    public bool RemoveItem(string itemId)
    {
        if (!_itemsById.Remove(itemId, out Entry? entry))
        {
            return false;
        }

        _items.Remove(entry);
        foreach (long shotId in new List<long>(_pendingShots.Keys))
        {
            if (ReferenceEquals(_pendingShots[shotId], entry.Weapon))
            {
                _pendingShots.Remove(shotId);
            }
        }

        if (string.Equals(SelectedItemId, itemId, StringComparison.Ordinal))
        {
            Entry? fallback = FindFirstWeapon() ?? (_items.Count > 0 ? _items[0] : null);
            SelectedItemId = fallback?.ItemId ?? string.Empty;
        }
        else
        {
            UpdatePresentation();
            InventoryChanged?.Invoke();
        }

        return true;
    }

    public bool AddBombItem()
    {
        return TryAddItem(BombItemId, BombDisplayName);
    }

    public bool RemoveBombItem()
    {
        return RemoveItem(BombItemId);
    }

    public void ResetForRound()
    {
        RemoveBombItem();
        _pendingShots.Clear();
        if (_itemsById.ContainsKey(DefaultWeaponItemId))
        {
            TrySelectItem(DefaultWeaponItemId);
        }
        else if (_items.Count > 0)
        {
            TrySelectItem(_items[0].ItemId);
        }
    }

    public bool TrySelectItem(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId) || !_itemsById.ContainsKey(itemId))
        {
            return false;
        }

        SelectedItemId = itemId;
        return true;
    }

    public string GetItemIdAt(int index)
    {
        return index >= 0 && index < _items.Count ? _items[index].ItemId : string.Empty;
    }

    public string GetCycledItemId(int direction)
    {
        if (_items.Count == 0 || direction == 0)
        {
            return string.Empty;
        }

        int currentIndex = _items.FindIndex(
            item => string.Equals(item.ItemId, SelectedItemId, StringComparison.Ordinal));
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int step = direction > 0 ? 1 : -1;
        int nextIndex = (currentIndex + step + _items.Count) % _items.Count;
        return _items[nextIndex].ItemId;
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
            bool selected = string.Equals(item.ItemId, SelectedItemId, StringComparison.Ordinal);
            if (selected)
            {
                text.Append("▶ ");
            }

            text.Append('[').Append(index + 1).Append("] ").Append(item.DisplayName);
        }

        return text.ToString();
    }

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        IUsableItem? weapon = GetSelectedEntry()?.Weapon;
        if (weapon is null || !_itemsById.ContainsKey(SelectedItemId))
        {
            return false;
        }

        if (!weapon.PredictShot(shotId, origin, direction))
        {
            return false;
        }

        _pendingShots[shotId] = weapon;
        return true;
    }

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction)
    {
        return GetSelectedEntry()?.Weapon?.ResolveAuthoritativeShot(origin, direction)
            ?? ShotResult.NotFired;
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        if (_pendingShots.Remove(shotId, out IUsableItem? weapon))
        {
            weapon.ConfirmShot(shotId, result);
        }
    }

    public void ShowRemoteShot(string weaponItemId, Vector2 origin, ShotResult result)
    {
        if (_itemsById.TryGetValue(weaponItemId, out Entry? entry))
        {
            entry.Weapon?.ShowRemoteShot(origin, result);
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
        return _itemsById.TryGetValue(SelectedItemId, out Entry? entry) ? entry : null;
    }

    private Entry? FindFirstWeapon()
    {
        return _items.Find(item => item.Weapon is not null);
    }

    private void UpdatePresentation()
    {
        foreach (Entry entry in _items)
        {
            if (entry.PresentationNode is not null
                && GodotObject.IsInstanceValid(entry.PresentationNode))
            {
                entry.PresentationNode.Visible =
                    string.Equals(entry.ItemId, SelectedItemId, StringComparison.Ordinal);
            }
        }
    }
}
