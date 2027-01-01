using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Local-only Shop presentation. It reads authoritative projections and submits purchase intent;
/// all eligibility, price and transaction decisions are repeated by the Host.
/// </summary>
public partial class ShopViewController : Control
{
    private ShopPurchaseCoordinator? _coordinator;
    private ShopNetwork? _shopNetwork;
    private MatchEconomyNetwork? _economyNetwork;
    private RoundController? _roundController;
    private MatchCharacterManager? _characterManager;
    private NetworkConnection? _networkConnection;
    private CharacterController? _shopLockedCharacter;
    private Button? _openButton;
    private PanelContainer? _panel;
    private Label? _countdownLabel;
    private Label? _cashLabel;
    private Label? _inventoryLabel;
    private Label? _statusLabel;
    private readonly Dictionary<string, Button> _purchaseButtons = new(StringComparer.Ordinal);
    private string? _pendingRequestId;
    private string? _pendingItemId;
    private int _pendingMatchEpoch;
    private bool _panelOpen;
    private bool _retryPendingPurchase;
    private double _refreshElapsed;
    private bool _initialized;
    private const double RefreshIntervalSeconds = 0.1;

    public void Initialize(
        ShopPurchaseCoordinator coordinator,
        ShopNetwork shopNetwork,
        MatchEconomyNetwork economyNetwork,
        RoundController roundController,
        MatchCharacterManager characterManager,
        NetworkConnection networkConnection)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _shopNetwork = shopNetwork ?? throw new ArgumentNullException(nameof(shopNetwork));
        _economyNetwork = economyNetwork ?? throw new ArgumentNullException(nameof(economyNetwork));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));

        BuildView();
        _shopNetwork.PurchaseResultReceived += HandlePurchaseResult;
        _roundController.PhaseChanged += HandlePhaseChanged;
        _characterManager.CharacterEliminated += HandleCharacterEliminated;
        _networkConnection.StateChanged += HandleNetworkStateChanged;
        _initialized = true;
        RefreshView();
    }

    public void Unsubscribe()
    {
        SetPanelOpen(false);
        if (_shopNetwork is not null)
        {
            _shopNetwork.PurchaseResultReceived -= HandlePurchaseResult;
        }

        if (_roundController is not null)
        {
            _roundController.PhaseChanged -= HandlePhaseChanged;
        }

        if (_characterManager is not null)
        {
            _characterManager.CharacterEliminated -= HandleCharacterEliminated;
        }

        if (_networkConnection is not null)
        {
            _networkConnection.StateChanged -= HandleNetworkStateChanged;
        }

        _pendingRequestId = null;
        _pendingItemId = null;
        _pendingMatchEpoch = 0;
        _retryPendingPurchase = false;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!_initialized || inputEvent is not InputEventKey keyEvent
            || !keyEvent.Pressed || keyEvent.Echo)
        {
            return;
        }

        if (keyEvent.Keycode == Key.B)
        {
            SetPanelOpen(!_panelOpen);
        }
        else if (keyEvent.Keycode == Key.Escape && _panelOpen)
        {
            SetPanelOpen(false);
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (!_initialized)
        {
            return;
        }

        _refreshElapsed += delta;
        if (_refreshElapsed < RefreshIntervalSeconds)
        {
            return;
        }

        _refreshElapsed = 0.0;
        if (_retryPendingPurchase
            && _pendingRequestId is not null
            && _pendingItemId is not null
            && _shopNetwork?.IsReady == true)
        {
            if (_shopNetwork.CurrentMatchEpoch != _pendingMatchEpoch)
            {
                // Do not replay a transaction from an ended Match into a new Match.
                _pendingRequestId = null;
                _pendingItemId = null;
                _pendingMatchEpoch = 0;
                _retryPendingPurchase = false;
                if (_statusLabel is not null)
                {
                    _statusLabel.Text = "The previous Match ended; the pending purchase was cancelled.";
                }
            }
            else if (_coordinator?.CanOpenShop() == true)
            {
                _retryPendingPurchase = false;
                if (!_shopNetwork.SubmitPurchase(_pendingRequestId, _pendingItemId))
                {
                    _retryPendingPurchase = true;
                }
            }
        }

        if (_panelOpen)
        {
            RefreshView();
        }
        else
        {
            RefreshAvailability();
        }
    }

    private void BuildView()
    {
        AnchorLeft = 0.0f;
        AnchorTop = 0.0f;
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;
        OffsetLeft = 0.0f;
        OffsetTop = 0.0f;
        OffsetRight = 0.0f;
        OffsetBottom = 0.0f;
        MouseFilter = MouseFilterEnum.Ignore;

        Button openButton = new()
        {
            Text = "Shop",
            CustomMinimumSize = new Vector2(118, 38),
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -134,
            OffsetRight = -16,
            OffsetTop = 16,
            OffsetBottom = 54,
            MouseFilter = MouseFilterEnum.Stop
        };
        _openButton = openButton;
        openButton.Pressed += TogglePanel;
        AddChild(openButton);

        PanelContainer panel = new()
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -245,
            OffsetRight = 245,
            OffsetTop = -280,
            OffsetBottom = 280,
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _panel = panel;
        AddChild(panel);

        VBoxContainer layout = new()
        {
            CustomMinimumSize = new Vector2(470, 520)
        };
        layout.AddThemeConstantOverride("separation", 8);
        panel.AddChild(layout);

        HBoxContainer heading = new();
        layout.AddChild(heading);
        Label title = new()
        {
            Text = "Prepare Shop",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        heading.AddChild(title);
        Button closeButton = new() { Text = "Close" };
        closeButton.Pressed += () => SetPanelOpen(false);
        heading.AddChild(closeButton);

        Label countdownLabel = new();
        _countdownLabel = countdownLabel;
        layout.AddChild(countdownLabel);

        Label cashLabel = new();
        _cashLabel = cashLabel;
        layout.AddChild(cashLabel);

        Label inventoryLabel = new()
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _inventoryLabel = inventoryLabel;
        layout.AddChild(inventoryLabel);

        HSeparator separator = new();
        layout.AddChild(separator);

        Label itemsHeader = new() { Text = "Available firearms" };
        layout.AddChild(itemsHeader);

        ScrollContainer scroll = new()
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        layout.AddChild(scroll);
        VBoxContainer itemList = new();
        scroll.AddChild(itemList);

        if (_coordinator is not null)
        {
            foreach (FirearmDefinition definition in _coordinator.PurchasableFirearms)
            {
                string itemId = definition.ItemId;
                Button button = new()
                {
                    CustomMinimumSize = new Vector2(430, 42),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                button.Pressed += () => RequestPurchase(itemId);
                itemList.AddChild(button);
                _purchaseButtons.Add(itemId, button);
            }
        }

        Label statusLabel = new()
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, 38)
        };
        _statusLabel = statusLabel;
        layout.AddChild(statusLabel);
    }

    private void TogglePanel()
    {
        SetPanelOpen(!_panelOpen);
    }

    private void SetPanelOpen(bool open)
    {
        if (_panel is null)
        {
            return;
        }

        if (open)
        {
            if (_panelOpen
                || _coordinator is null
                || !_coordinator.CanOpenShop()
                || !_coordinator.TryGetLocalCharacter(out CharacterController? character)
                || character is null
                || character.IsInputBlockedBy(CharacterInputBlocker.PauseMenu))
            {
                return;
            }

            _shopLockedCharacter = character;
            character.SetLocalInputBlocked(CharacterInputBlocker.Shop, true);
            _panelOpen = true;
            _panel.Visible = true;
        }
        else
        {
            _panelOpen = false;
            _panel.Visible = false;
            if (_shopLockedCharacter is not null
                && GodotObject.IsInstanceValid(_shopLockedCharacter))
            {
                _shopLockedCharacter.SetLocalInputBlocked(CharacterInputBlocker.Shop, false);
            }

            _shopLockedCharacter = null;
        }

        RefreshAvailability();
        if (_panelOpen)
        {
            RefreshView();
        }
    }

    private bool CanOpenShopLocally()
    {
        if (_coordinator is null
            || !_coordinator.CanOpenShop()
            || !_coordinator.TryGetLocalCharacter(out CharacterController? character)
            || character is null)
        {
            return false;
        }

        return !character.IsInputBlockedBy(CharacterInputBlocker.PauseMenu);
    }

    private void HandleCharacterEliminated(int matchPlayerId, CharacterController character)
    {
        if (ReferenceEquals(character, _shopLockedCharacter))
        {
            SetPanelOpen(false);
        }
    }

    private void HandleNetworkStateChanged(NetworkConnection.ConnectionState state)
    {
        if (state != NetworkConnection.ConnectionState.Connected)
        {
            SetPanelOpen(false);
        }

        if (state == NetworkConnection.ConnectionState.Connected && _pendingRequestId is not null)
        {
            _retryPendingPurchase = true;
        }
        else if (state == NetworkConnection.ConnectionState.Disconnected)
        {
            _pendingRequestId = null;
            _pendingItemId = null;
            _pendingMatchEpoch = 0;
            _retryPendingPurchase = false;
        }

        RefreshAvailability();
    }

    private void RequestPurchase(string itemId)
    {
        if (_pendingRequestId is not null || _shopNetwork is null)
        {
            return;
        }

        string requestId = Guid.NewGuid().ToString("N");
        _pendingRequestId = requestId;
        _pendingItemId = itemId;
        _pendingMatchEpoch = _shopNetwork.CurrentMatchEpoch;
        if (_statusLabel is not null)
        {
            _statusLabel.Text = "Sending purchase request...";
        }

        RefreshPurchaseButtons();
        if (!_shopNetwork.SubmitPurchase(requestId, itemId))
        {
            bool reconnecting = _networkConnection?.State is
                NetworkConnection.ConnectionState.Connecting or
                NetworkConnection.ConnectionState.Reconnecting;
            if (reconnecting)
            {
                _retryPendingPurchase = true;
            }
            else
            {
                _pendingRequestId = null;
                _pendingItemId = null;
                _pendingMatchEpoch = 0;
                if (_statusLabel is not null)
                {
                    _statusLabel.Text = "Shop connection is not ready. Try again.";
                }
            }

            RefreshPurchaseButtons();
        }
    }

    private void HandlePurchaseResult(ShopPurchaseResult result)
    {
        if (_pendingRequestId is null
            || !string.Equals(_pendingRequestId, result.RequestId, StringComparison.Ordinal))
        {
            return;
        }

        _pendingRequestId = null;
        _pendingItemId = null;
        _pendingMatchEpoch = 0;
        _retryPendingPurchase = false;
        if (_statusLabel is not null)
        {
            _statusLabel.Text = result.Success
                ? $"Purchased {result.DisplayName} for ${result.Price:N0}."
                : GetFailureMessage(result.Failure);
        }

        RefreshView();
    }

    private void HandlePhaseChanged(GameState.RoundPhase phase)
    {
        if (phase != GameState.RoundPhase.Prepare)
        {
            SetPanelOpen(false);
            bool recoveringConnection = _networkConnection?.State is
                NetworkConnection.ConnectionState.Connecting or
                NetworkConnection.ConnectionState.Reconnecting;
            if (!recoveringConnection)
            {
                _pendingRequestId = null;
                _pendingItemId = null;
                _pendingMatchEpoch = 0;
                _retryPendingPurchase = false;
            }

            if (_statusLabel is not null)
            {
                _statusLabel.Text = "Shop closed.";
            }
        }

        RefreshAvailability();
    }

    private void RefreshAvailability()
    {
        if (_openButton is null || _panel is null || _coordinator is null)
        {
            return;
        }

        if (_panelOpen && !CanOpenShopLocally())
        {
            SetPanelOpen(false);
            return;
        }

        _openButton.Visible = !_panelOpen && CanOpenShopLocally();
    }

    private void RefreshView()
    {
        if (!_panelOpen
            || _coordinator is null
            || _economyNetwork is null
            || _roundController is null
            || _openButton is null
            || _panel is null)
        {
            return;
        }

        _openButton.Visible = false;
        double remaining = _coordinator.GetPrepareSecondsRemaining();
        if (_countdownLabel is not null)
        {
            _countdownLabel.Text = $"Prepare time remaining: {remaining:0.0}s";
        }

        if (_cashLabel is not null)
        {
            _cashLabel.Text = _economyNetwork.TryGetLocalBalance(out long balance)
                ? $"Cash: ${balance:N0}"
                : "Cash: unavailable";
        }

        if (_coordinator.TryGetLocalCharacter(out CharacterController? character)
            && character is not null
            && _inventoryLabel is not null)
        {
            _inventoryLabel.Text = BuildInventorySummary(character.Inventory);
        }
        else if (_inventoryLabel is not null)
        {
            _inventoryLabel.Text = "Inventory: unavailable";
        }

        RefreshPurchaseButtons();
    }

    private void RefreshPurchaseButtons()
    {
        if (_coordinator is null)
        {
            return;
        }

        foreach ((string itemId, Button button) in _purchaseButtons)
        {
            FirearmDefinition definition = FindDefinition(itemId);
            ShopPurchaseFailure failure = _coordinator.GetLocalPurchaseAvailability(itemId);
            bool pending = _pendingRequestId is not null;
            bool networkReady = _shopNetwork?.IsReady == true;
            string buttonText = $"{definition.DisplayName} — ${definition.ShopPrice:N0}";
            if (!pending && !networkReady)
            {
                buttonText += " (Synchronizing)";
            }
            else if (!pending && failure != ShopPurchaseFailure.None)
            {
                buttonText += " (" + GetFailureMessage(failure) + ")";
            }

            button.Text = buttonText;
            button.Disabled = pending || !networkReady || failure != ShopPurchaseFailure.None;
        }
    }

    private FirearmDefinition FindDefinition(string itemId)
    {
        foreach (FirearmDefinition definition in _coordinator!.PurchasableFirearms)
        {
            if (string.Equals(definition.ItemId, itemId, StringComparison.Ordinal))
            {
                return definition;
            }
        }

        throw new InvalidOperationException($"Shop UI references unknown item '{itemId}'.");
    }

    private static string BuildInventorySummary(CharacterInventory inventory)
    {
        System.Text.StringBuilder summary = new();
        summary.Append("Inventory: ")
            .Append(inventory.UsedSlots)
            .Append('/')
            .Append(CharacterInventory.SlotCapacity)
            .Append(" slots");

        for (int index = 0; index < CharacterInventory.SlotCapacity; index++)
        {
            InventoryItemDefinition? definition = inventory.GetDefinitionAt(index);
            summary.Append("\n")
                .Append(index + 1)
                .Append(". ");

            if (definition is null)
            {
                summary.Append("Empty");
                continue;
            }

            string instanceId = inventory.GetInstanceIdAt(index);
            int quantity = inventory.GetQuantity(instanceId);
            summary.Append(definition.DisplayName);
            if (quantity > 1)
            {
                summary.Append(" x").Append(quantity);
            }

            if (inventory.BombDefinition is not null
                && string.Equals(definition.ItemId, inventory.BombDefinition.ItemId, StringComparison.Ordinal))
            {
                summary.Append(" (Objective Bomb)");
            }
        }

        summary.Append("\nFree slots: ").Append(inventory.FreeSlots);
        return summary.ToString();
    }

    private static string GetFailureMessage(ShopPurchaseFailure failure)
    {
        return failure switch
        {
            ShopPurchaseFailure.RequestInvalid => "Invalid purchase request.",
            ShopPurchaseFailure.MatchInactive => "The Match is no longer active.",
            ShopPurchaseFailure.PlayerNotEligible => "Your Player is not eligible to purchase.",
            ShopPurchaseFailure.PrepareClosed => "The Prepare purchase window has closed.",
            ShopPurchaseFailure.ItemUnavailable => "This item is unavailable.",
            ShopPurchaseFailure.InsufficientFunds => "Not enough cash.",
            ShopPurchaseFailure.InventoryFull => "Inventory is full.",
            ShopPurchaseFailure.RuntimeCreationFailed => "The item could not be added. No cash was charged.",
            ShopPurchaseFailure.RequestIdReused => "This request ID was already used for another item.",
            ShopPurchaseFailure.RateLimited => "Too many purchase requests. Try again shortly.",
            _ => "Purchase failed."
        };
    }
}
