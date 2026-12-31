using System;
using Godot;

/// <summary>
/// Projects the local Character's Health, Inventory and wallet into the Match HUD.
/// It never mutates gameplay state or owns the underlying Character components.
/// </summary>
public sealed class MatchHudController : IDisposable
{
    private readonly RoomLobby _roomLobby;
    private readonly MatchCharacterManager _characterManager;
    private readonly MatchEconomyNetwork _economyNetwork;
    private readonly PanelContainer _matchHudPanel;
    private readonly Label _healthLabel;
    private readonly Label _moneyLabel;
    private readonly PanelContainer _inventoryBar;
    private readonly Label _inventoryLabel;
    private CharacterController? _localCharacter;
    private CharacterHealth? _localCharacterHealth;
    private bool _attached;

    public MatchHudController(
        RoomLobby roomLobby,
        MatchCharacterManager characterManager,
        MatchEconomyNetwork economyNetwork,
        PanelContainer matchHudPanel,
        Label healthLabel,
        Label moneyLabel,
        PanelContainer inventoryBar,
        Label inventoryLabel)
    {
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _economyNetwork = economyNetwork ?? throw new ArgumentNullException(nameof(economyNetwork));
        _matchHudPanel = matchHudPanel ?? throw new ArgumentNullException(nameof(matchHudPanel));
        _healthLabel = healthLabel ?? throw new ArgumentNullException(nameof(healthLabel));
        _moneyLabel = moneyLabel ?? throw new ArgumentNullException(nameof(moneyLabel));
        _inventoryBar = inventoryBar ?? throw new ArgumentNullException(nameof(inventoryBar));
        _inventoryLabel = inventoryLabel ?? throw new ArgumentNullException(nameof(inventoryLabel));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _roomLobby.RoomChanged += Refresh;
        _characterManager.CharacterChanged += Refresh;
        _characterManager.CharacterInventoryChanged += OnCharacterInventoryChanged;
        _economyNetwork.LocalBalanceChanged += OnLocalBalanceChanged;
        _attached = true;

        Refresh();
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
        _roomLobby.RoomChanged -= Refresh;
        _characterManager.CharacterChanged -= Refresh;
        _characterManager.CharacterInventoryChanged -= OnCharacterInventoryChanged;
        _economyNetwork.LocalBalanceChanged -= OnLocalBalanceChanged;
        DetachLocalCharacter();
        _attached = false;
    }

    public void Refresh()
    {
        CharacterController? localCharacter = null;
        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character) && character.ControlBinding.IsLocalOwner)
            {
                localCharacter = character;
                break;
            }
        }

        if (_localCharacter != localCharacter)
        {
            DetachLocalCharacter();
            _localCharacter = localCharacter;
            if (_localCharacter is not null)
            {
                _localCharacter.SetAvatarHealthLabelVisible(false);
                _localCharacterHealth = _localCharacter.GetNodeOrNull<CharacterHealth>("Health");
                if (_localCharacterHealth is not null)
                {
                    _localCharacterHealth.HealthValueChanged += OnHealthValueChanged;
                }
            }
        }

        RefreshHudValues();
    }

    private void OnCharacterInventoryChanged(CharacterController character)
    {
        if (character == _localCharacter)
        {
            RefreshHudValues();
        }
    }

    private void OnMatchActiveChanged(bool active)
    {
        Refresh();
    }

    private void OnLocalBalanceChanged()
    {
        RefreshHudValues();
    }

    private void OnHealthValueChanged(int currentHealth, int maximumHealth)
    {
        RefreshHudValues();
    }

    private void RefreshHudValues()
    {
        bool showPlayerHud = _roomLobby.IsMatchActive
            && _localCharacter is not null
            && GodotObject.IsInstanceValid(_localCharacter);
        bool showHealth = showPlayerHud
            && _localCharacter!.IsAlive
            && _localCharacterHealth is not null
            && GodotObject.IsInstanceValid(_localCharacterHealth);

        _matchHudPanel.Visible = showPlayerHud;
        _healthLabel.Visible = showHealth;
        _moneyLabel.Visible = showPlayerHud;
        _inventoryBar.Visible = showHealth;
        if (!showPlayerHud)
        {
            return;
        }

        if (showHealth)
        {
            _healthLabel.Text =
                $"HP {_localCharacterHealth!.CurrentHealth}/{_localCharacterHealth.MaximumHealth}";
            _inventoryLabel.Text = _localCharacter!.Inventory.GetHudText();
        }

        _moneyLabel.Text = _economyNetwork.TryGetLocalBalance(out long balance)
            ? "Cash $" + balance.ToString("N0")
            : "Cash —";
    }

    private void DetachLocalCharacter()
    {
        if (_localCharacterHealth is not null && GodotObject.IsInstanceValid(_localCharacterHealth))
        {
            _localCharacterHealth.HealthValueChanged -= OnHealthValueChanged;
        }

        if (_localCharacter is not null && GodotObject.IsInstanceValid(_localCharacter))
        {
            _localCharacter.SetAvatarHealthLabelVisible(true);
        }

        _localCharacterHealth = null;
        _localCharacter = null;
    }
}