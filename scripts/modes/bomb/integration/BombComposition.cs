using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Composes the scene-owned Bomb Mode and Bomb Network nodes, including their Character,
/// snapshot and Economy connections. It does not create or own the Godot Nodes themselves.
/// </summary>
public sealed class BombComposition : IDisposable
{
    private readonly BombModeController _bombModeController;
    private readonly BombNetwork _bombNetwork;
    private readonly MatchCharacterManager _characterManager;
    private readonly NetworkConnection _networkConnection;
    private readonly BombEconomyIntegration _economyIntegration;
    private bool _attached;
    private bool _initialized;

    public BombComposition(
        BombModeController bombModeController,
        BombNetwork bombNetwork,
        MatchCharacterManager characterManager,
        MatchController matchController,
        RoundController roundController,
        NetworkConnection networkConnection,
        RoomLobby roomLobby)
    {
        _bombModeController = bombModeController ?? throw new ArgumentNullException(nameof(bombModeController));
        _bombNetwork = bombNetwork ?? throw new ArgumentNullException(nameof(bombNetwork));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _economyIntegration = new BombEconomyIntegration(
            _bombModeController,
            networkConnection,
            roomLobby,
            roundController,
            matchController);
    }

    public bool Initialize(
        IEnumerable<BombSiteArea> bombSites,
        Marker2D? bombSpawnPoint,
        BombWorldObject worldObject,
        MatchController matchController,
        RoundController roundController,
        out string error)
    {
        if (_initialized)
        {
            throw new InvalidOperationException("BombComposition is already initialized.");
        }

        bool mapValid = _bombModeController.Initialize(
            matchController,
            roundController,
            _characterManager,
            bombSites,
            bombSpawnPoint,
            worldObject);
        _bombNetwork.Initialize(_networkConnection, _characterManager, matchController, _bombModeController);
        _initialized = true;

        if (mapValid)
        {
            error = string.Empty;
            return true;
        }

        return _bombModeController.ValidateMapSites(out error);
    }

    public void Attach()
    {
        if (!_initialized)
        {
            throw new InvalidOperationException("BombComposition must be initialized before Attach.");
        }

        if (_attached)
        {
            return;
        }

        _bombModeController.SnapshotReady += _bombNetwork.BroadcastSnapshot;
        _characterManager.PlayerInteractUpdated += _bombNetwork.SubmitInteractState;
        _characterManager.PlayerDropItemRequested += _bombNetwork.SubmitDropBomb;
        _economyIntegration.Attach();
        _attached = true;
    }

    public void ApplyRoundPhase(GameState.RoundPhase phase)
    {
        _bombModeController.OnRoundPhaseChanged(phase);
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _bombModeController.SnapshotReady -= _bombNetwork.BroadcastSnapshot;
        _characterManager.PlayerInteractUpdated -= _bombNetwork.SubmitInteractState;
        _characterManager.PlayerDropItemRequested -= _bombNetwork.SubmitDropBomb;
        _economyIntegration.Dispose();
        _attached = false;
    }
}