using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Validates and commits one Host-authoritative purchase across Match Economy and Character Inventory.
/// It does not own either state, the Round clock, or network transport.
/// </summary>
public sealed class ShopPurchaseCoordinator
{
    private readonly MatchController _matchController;
    private readonly RoundController _roundController;
    private readonly GameState _gameState;
    private readonly MatchCharacterManager _characterManager;
    private readonly NetworkConnection _networkConnection;
    private readonly MatchEconomyNetwork _economyNetwork;
    private readonly PackedScene _firearmRuntimeScene;
    private readonly Dictionary<string, FirearmDefinition> _purchasableFirearms =
        new(StringComparer.Ordinal);
    private readonly IReadOnlyList<FirearmDefinition> _catalogItems;

    public ShopPurchaseCoordinator(
        MatchController matchController,
        RoundController roundController,
        GameState gameState,
        MatchCharacterManager characterManager,
        NetworkConnection networkConnection,
        MatchEconomyNetwork economyNetwork,
        WeaponCatalog weaponCatalog,
        PackedScene firearmRuntimeScene)
    {
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _economyNetwork = economyNetwork ?? throw new ArgumentNullException(nameof(economyNetwork));
        _firearmRuntimeScene = firearmRuntimeScene ?? throw new ArgumentNullException(nameof(firearmRuntimeScene));
        ArgumentNullException.ThrowIfNull(weaponCatalog);

        if (!weaponCatalog.TryValidate(out string catalogError))
        {
            throw new ArgumentException($"Shop requires a valid WeaponCatalog: {catalogError}", nameof(weaponCatalog));
        }

        List<FirearmDefinition> saleItems = new();
        foreach (WeaponDefinition definition in weaponCatalog.Definitions)
        {
            if (definition is not FirearmDefinition firearm
                || firearm.ShopPrice <= 0
                || firearm.MaxStack != 1
                || firearm.IsPermanent)
            {
                continue;
            }

            _purchasableFirearms.Add(firearm.ItemId, firearm);
            saleItems.Add(firearm);
        }

        _catalogItems = saleItems.AsReadOnly();
    }

    public IReadOnlyList<FirearmDefinition> PurchasableFirearms => _catalogItems;

    /// <summary>
    /// Resolves the local Player's current Character for the Shop UI.
    /// </summary>
    public bool TryGetLocalCharacter(out CharacterController? character)
    {
        character = null;
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_networkConnection.Multiplayer.HasMultiplayerPeer())
        {
            return false;
        }

        int localPeerId = _networkConnection.Multiplayer.GetUniqueId();
        return _characterManager.TryGetCharacterByPeerId(localPeerId, out character)
            && character is not null
            && GodotObject.IsInstanceValid(character)
            && character.ControlBinding.IsLocalOwner
            && character.IsOwnedAndConnectedBy(localPeerId)
            && character.IsAlive;
    }

    /// <summary>
    /// Returns whether the local Player may open the Shop during the existing Prepare window.
    /// </summary>
    public bool CanOpenShop()
    {
        return TryGetLocalCharacter(out _)
            && IsPrepareWindowOpen();
    }

    public double GetPrepareSecondsRemaining()
    {
        if (_roundController.CurrentPhase != GameState.RoundPhase.Prepare)
        {
            return 0.0;
        }

        return Math.Max(0.0, _roundController.PrepareDurationSeconds - _gameState.PhaseElapsedSeconds);
    }

    /// <summary>
    /// Reports the local UI's current purchase availability without mutating either owner.
    /// The Host repeats every check when it receives the request.
    /// </summary>
    public ShopPurchaseFailure GetLocalPurchaseAvailability(string itemId)
    {
        if (!TryGetLocalCharacter(out CharacterController? character) || character is null)
        {
            return ShopPurchaseFailure.PlayerNotEligible;
        }

        if (!IsPrepareWindowOpen())
        {
            return ShopPurchaseFailure.PrepareClosed;
        }

        if (!_purchasableFirearms.TryGetValue(itemId, out FirearmDefinition? definition) || definition is null)
        {
            return ShopPurchaseFailure.ItemUnavailable;
        }

        if (!_economyNetwork.TryGetLocalBalance(out long balance) || balance < definition.ShopPrice)
        {
            return ShopPurchaseFailure.InsufficientFunds;
        }

        if (character.Inventory.FreeSlots <= 0)
        {
            return ShopPurchaseFailure.InventoryFull;
        }

        return ShopPurchaseFailure.None;
    }

    /// <summary>
    /// Resolves a transport sender to a stable MatchPlayerId before a request enters the idempotency cache.
    /// </summary>
    public bool TryResolveMatchPlayerId(int senderPeerId, out int matchPlayerId)
    {
        matchPlayerId = 0;
        return senderPeerId > 0
            && _matchController.HasRoster
            && !_matchController.IsComplete
            && _matchController.TryGetMatchPlayerId(senderPeerId, out matchPlayerId)
            && _matchController.TryGetPeerId(matchPlayerId, out int currentPeerId)
            && currentPeerId == senderPeerId
            && !_matchController.IsForfeited(matchPlayerId);
    }

    /// <summary>
    /// Captures current Shop-priced firearms from Host Character inventories for a peer snapshot.
    /// </summary>
    public IReadOnlyList<ShopPurchasedItem> BuildPurchaseInventorySnapshot()
    {
        List<ShopPurchasedItem> snapshot = new();
        if (!_matchController.HasRoster
            || _matchController.IsComplete
            || _matchController.Roster is not MatchRoster roster)
        {
            return snapshot;
        }

        foreach (MatchPlayer matchPlayer in roster.Players)
        {
            int matchPlayerId = matchPlayer.MatchPlayerId;
            if (_matchController.IsForfeited(matchPlayerId)
                || !_matchController.TryGetPeerId(matchPlayerId, out int ownerPeerId)
                || !_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character)
                || character is null
                || !GodotObject.IsInstanceValid(character))
            {
                continue;
            }

            CharacterInventory inventory = character.Inventory;
            for (int slot = 0; slot < inventory.UsedSlots; slot++)
            {
                InventoryItemDefinition? definition = inventory.GetDefinitionAt(slot);
                if (definition is not FirearmDefinition firearm || firearm.ShopPrice <= 0)
                {
                    continue;
                }

                string instanceId = inventory.GetInstanceIdAt(slot);
                if (!string.IsNullOrWhiteSpace(instanceId))
                {
                    snapshot.Add(new ShopPurchasedItem(matchPlayerId, ownerPeerId, firearm.ItemId, instanceId));
                }
            }
        }

        return snapshot.AsReadOnly();
    }
    public bool TryGetCurrentPeerId(int matchPlayerId, out int peerId)
    {
        return _matchController.TryGetPeerId(matchPlayerId, out peerId) && peerId > 0;
    }

    /// <summary>
    /// Validates the sender and current Prepare window, then adds one Host-created firearm and debits
    /// the exact authored price. Inventory notifications are deferred until both mutations commit.
    /// </summary>
    public ShopPurchaseResult TryPurchase(int senderPeerId, string requestId, string itemId)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 64 || string.IsNullOrWhiteSpace(itemId))
        {
            return ShopPurchaseResult.Rejected(
                requestId ?? string.Empty,
                0,
                ShopPurchaseFailure.RequestInvalid,
                itemId ?? string.Empty);
        }

        if (!_networkConnection.IsServer)
        {
            return ShopPurchaseResult.Rejected(requestId, 0, ShopPurchaseFailure.MatchInactive, itemId);
        }

        if (!TryResolveEligiblePlayer(
                senderPeerId,
                out int matchPlayerId,
                out CharacterController? character,
                out ShopPurchaseFailure eligibilityFailure)
            || character is null)
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                eligibilityFailure,
                itemId);
        }

        if (!IsPrepareWindowOpen())
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.PrepareClosed,
                itemId,
                usedSlots: character.Inventory.UsedSlots);
        }

        if (!_purchasableFirearms.TryGetValue(itemId, out FirearmDefinition? definition)
            || definition is null
            || !definition.TryValidate(out _)
            || definition.ShopPrice <= 0
            || definition.MaxStack != 1
            || definition.IsPermanent)
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.ItemUnavailable,
                itemId,
                usedSlots: character.Inventory.UsedSlots);
        }

        CharacterInventory inventory = character.Inventory;
        if (inventory.FreeSlots <= 0)
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.InventoryFull,
                definition.ItemId,
                definition.DisplayName,
                definition.ShopPrice,
                inventory.UsedSlots);
        }

        if (_matchController.Economy is not MatchEconomyRuntime economy
            || !economy.TryGetBalance(matchPlayerId, out long balance)
            || balance < definition.ShopPrice)
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.InsufficientFunds,
                definition.ItemId,
                definition.DisplayName,
                definition.ShopPrice,
                inventory.UsedSlots);
        }

        string instanceId = Guid.NewGuid().ToString("N");
        HitscanWeapon runtime = _firearmRuntimeScene.Instantiate<HitscanWeapon>();
        runtime.Definition = definition;
        runtime.InstanceId = instanceId;
        runtime.Name = $"Purchased_{instanceId}";

        if (!inventory.TryAddRuntimeNode(runtime, notifyChanged: false))
        {
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.RuntimeCreationFailed,
                definition.ItemId,
                definition.DisplayName,
                definition.ShopPrice,
                inventory.UsedSlots);
        }

        if (!economy.TrySpend(matchPlayerId, definition.ShopPrice))
        {
            inventory.RemoveItem(instanceId, notifyChanged: false);
            runtime.QueueFree();
            return ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.InsufficientFunds,
                definition.ItemId,
                definition.DisplayName,
                definition.ShopPrice,
                inventory.UsedSlots);
        }

        inventory.NotifyInventoryChanged();
        return ShopPurchaseResult.Purchased(
            requestId,
            matchPlayerId,
            definition.ItemId,
            definition.DisplayName,
            definition.ShopPrice,
            instanceId,
            inventory.UsedSlots);
    }

    /// <summary>
    /// Reconciles one replicated Character's Shop-priced firearms against the latest Host snapshot.
    /// Items outside the Shop catalog (pistol, dagger, objective and utilities) remain owned by their
    /// existing Inventory lifecycle.
    /// </summary>
    public bool ApplyPurchaseInventorySnapshot(int ownerPeerId, IReadOnlyCollection<ShopPurchasedItem> snapshot)
    {
        if (ownerPeerId <= 0
            || snapshot is null
            || !_characterManager.TryGetCharacterByPeerId(ownerPeerId, out CharacterController? character)
            || character is null
            || !GodotObject.IsInstanceValid(character)
            || character.ControlBinding.OwnerPeerId != ownerPeerId)
        {
            return false;
        }

        Dictionary<string, FirearmDefinition> expectedItems = new(StringComparer.Ordinal);
        foreach (ShopPurchasedItem item in snapshot)
        {
            if (item.OwnerPeerId != ownerPeerId
                || string.IsNullOrWhiteSpace(item.InstanceId)
                || !_purchasableFirearms.TryGetValue(item.ItemId, out FirearmDefinition? definition)
                || definition is null
                || !expectedItems.TryAdd(item.InstanceId, definition))
            {
                return false;
            }
        }

        CharacterInventory inventory = character.Inventory;
        List<string> itemsToRemove = new();
        HashSet<string> existingShopItems = new(StringComparer.Ordinal);
        for (int slot = 0; slot < inventory.UsedSlots; slot++)
        {
            InventoryItemDefinition? currentDefinition = inventory.GetDefinitionAt(slot);
            if (currentDefinition is not FirearmDefinition currentFirearm || currentFirearm.ShopPrice <= 0)
            {
                continue;
            }

            string currentInstanceId = inventory.GetInstanceIdAt(slot);
            if (!expectedItems.TryGetValue(currentInstanceId, out FirearmDefinition? expectedDefinition))
            {
                itemsToRemove.Add(currentInstanceId);
                continue;
            }

            if (!ReferenceEquals(currentDefinition, expectedDefinition))
            {
                return false;
            }

            existingShopItems.Add(currentInstanceId);
        }

        int additionsRequired = expectedItems.Count - existingShopItems.Count;
        if (additionsRequired > inventory.FreeSlots + itemsToRemove.Count)
        {
            return false;
        }

        bool changed = false;
        foreach (string instanceId in itemsToRemove)
        {
            inventory.TryGetRuntime(instanceId, out IInventoryItemRuntime? existingRuntime);
            if (!inventory.RemoveItem(instanceId, notifyChanged: false))
            {
                return false;
            }

            if (existingRuntime is Node runtimeNode && GodotObject.IsInstanceValid(runtimeNode))
            {
                runtimeNode.QueueFree();
            }

            changed = true;
        }

        foreach (KeyValuePair<string, FirearmDefinition> item in expectedItems)
        {
            if (existingShopItems.Contains(item.Key))
            {
                continue;
            }

            HitscanWeapon runtime = _firearmRuntimeScene.Instantiate<HitscanWeapon>();
            runtime.Definition = item.Value;
            runtime.InstanceId = item.Key;
            runtime.Name = $"Purchased_{item.Key}";
            if (!inventory.TryAddRuntimeNode(runtime, notifyChanged: false))
            {
                return false;
            }

            changed = true;
        }

        if (changed)
        {
            inventory.NotifyInventoryChanged();
        }

        return true;
    }

    private bool TryResolveEligiblePlayer(
        int senderPeerId,
        out int matchPlayerId,
        out CharacterController? character,
        out ShopPurchaseFailure failure)
    {
        matchPlayerId = 0;
        character = null;
        failure = ShopPurchaseFailure.PlayerNotEligible;

        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_networkConnection.Multiplayer.HasMultiplayerPeer()
            || !_matchController.HasRoster
            || _matchController.IsComplete
            || _matchController.Runtime is null
            || !TryResolveMatchPlayerId(senderPeerId, out matchPlayerId)
            || !_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? resolvedCharacter)
            || resolvedCharacter is null
            || !GodotObject.IsInstanceValid(resolvedCharacter))
        {
            return false;
        }

        CharacterController activeCharacter = resolvedCharacter;
        if (!activeCharacter.IsOwnedAndConnectedBy(senderPeerId) || !activeCharacter.IsAlive)
        {
            return false;
        }

        character = activeCharacter;
        failure = ShopPurchaseFailure.None;
        return true;
    }
    private bool IsPrepareWindowOpen()
    {
        return _roundController.CurrentPhase == GameState.RoundPhase.Prepare
            && double.IsFinite(_gameState.PhaseElapsedSeconds)
            && _gameState.PhaseElapsedSeconds < _roundController.PrepareDurationSeconds;
    }
}
