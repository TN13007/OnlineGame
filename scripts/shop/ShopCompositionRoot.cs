using System;
using Godot;

/// <summary>
/// Scene-owned Shop composition root. Main only owns this root node; this root resolves and wires
/// Shop dependencies without adding Shop-specific calls or subscriptions to Main.
/// </summary>
public partial class ShopCompositionRoot : Control
{
    private ShopNetwork? _shopNetwork;
    private ShopViewController? _shopView;
    private bool _initialized;

    public override void _Ready()
    {
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;
        MouseFilter = MouseFilterEnum.Ignore;
        OffsetLeft = 0.0f;
        OffsetTop = 0.0f;
        OffsetRight = 0.0f;
        OffsetBottom = 0.0f;
        Callable.From(InitializeComposition).CallDeferred();
    }

    public override void _ExitTree()
    {
        _shopView?.Unsubscribe();
        _shopNetwork?.Unsubscribe();
    }

    private void InitializeComposition()
    {
        if (_initialized || !GodotObject.IsInstanceValid(this))
        {
            return;
        }

        Node mainRoot = GetParent()?.GetParent()
            ?? throw new InvalidOperationException("ShopCompositionRoot must be a child of Main/CanvasLayer.");

        MatchController matchController = mainRoot.GetNode<MatchController>("MatchController");
        RoundController roundController = mainRoot.GetNode<RoundController>("RoundController");
        GameState gameState = mainRoot.GetNode<GameState>("GameState");
        MatchCharacterManager characterManager = mainRoot.GetNode<MatchCharacterManager>("MatchCharacterManager");
        NetworkConnection networkConnection = mainRoot.GetNode<NetworkConnection>("NetworkConnection");
        MatchEconomyNetwork economyNetwork = mainRoot.GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");

        WeaponCatalog? weaponCatalog = GD.Load<WeaponCatalog>("res://resources/weapons/weapon_catalog.tres");
        PackedScene? firearmRuntimeScene = GD.Load<PackedScene>("res://scenes/items/hitscan_weapon.tscn");
        if (weaponCatalog is null || firearmRuntimeScene is null)
        {
            GD.PushError("[Shop] Could not load WeaponCatalog or the shared hitscan runtime scene.");
            return;
        }

        ShopPurchaseCoordinator coordinator = new(
            matchController,
            roundController,
            gameState,
            characterManager,
            networkConnection,
            economyNetwork,
            weaponCatalog,
            firearmRuntimeScene);

        ShopNetwork shopNetwork = new() { Name = "ShopNetwork" };
        _shopNetwork = shopNetwork;
        AddChild(shopNetwork);
        shopNetwork.Initialize(
            coordinator,
            roundController,
            networkConnection,
            economyNetwork,
            characterManager);

        ShopViewController shopView = new() { Name = "ShopViewController" };
        _shopView = shopView;
        AddChild(shopView);
        shopView.Initialize(
            coordinator,
            shopNetwork,
            economyNetwork,
            roundController,
            characterManager,
            networkConnection);

        _initialized = true;
    }
}
