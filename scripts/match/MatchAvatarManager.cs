using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns PlayerController instances and their per-process identity indexes.
/// MatchPlayerId is authoritative on the Host; PeerId is a derived routing index.
/// </summary>
public partial class MatchAvatarManager : Node
{
    private PackedScene? _playerScene;
    private MultiplayerSpawner? _playerSpawner;
    private Node2D? _spawnedPlayers;
    private int _maximumPlayersPerTeam;
    private bool _initialized;
    private bool _isExitingTree;

    private readonly HashSet<PlayerController> _avatars = new();
    private readonly Dictionary<int, PlayerController> _avatarsByPeerId = new();
    private readonly Dictionary<int, PlayerController> _avatarsByMatchPlayerId = new();
    private readonly Dictionary<PlayerController, int> _matchPlayerIdsByAvatar = new();

    public event Action? AvatarChanged;
    public event Action<PlayerController, bool>? PlayerCameraActiveChanged;
    public event Action<PlayerController, Vector2, float>? PlayerInputUpdated;
    public event Action<PlayerController, long, float>? PlayerShotRequested;
    public event Action<PlayerController, long, float>? PlayerMeleeAttackRequested;
    public event Action<PlayerController, bool>? PlayerInteractUpdated;
    public event Action<PlayerController, string>? PlayerInventoryItemSelectionRequested;
    public event Action<PlayerController>? PlayerInventoryChanged;
    public event Action<PlayerController>? PlayerDropItemRequested;
    public event Action<int, PlayerController>? PlayerEliminated;
    public event Action<int, DamageInfo>? PlayerKilled;

    public int AvatarCount => _avatars.Count;
    public IEnumerable<PlayerController> Avatars => _avatars;

    public void Initialize(
        PackedScene playerScene,
        MultiplayerSpawner playerSpawner,
        Node2D spawnedPlayers,
        int maximumPlayersPerTeam)
    {
        if (_initialized)
        {
            throw new InvalidOperationException("MatchAvatarManager is already initialized.");
        }

        if (playerScene is null
            || playerSpawner is null
            || spawnedPlayers is null
            || maximumPlayersPerTeam <= 0)
        {
            throw new ArgumentException("MatchAvatarManager requires a Player scene, spawner, container and positive team capacity.");
        }

        _playerScene = playerScene;
        _playerSpawner = playerSpawner;
        _spawnedPlayers = spawnedPlayers;
        _maximumPlayersPerTeam = maximumPlayersPerTeam;
        _playerSpawner.AddSpawnableScene(_playerScene.ResourcePath);
        _playerSpawner.SpawnLimit = (uint)(_maximumPlayersPerTeam * 2);
        _playerSpawner.Spawned += OnPlayerSpawned;
        _playerSpawner.Despawned += OnPlayerDespawned;
        _initialized = true;

        foreach (Node child in _spawnedPlayers.GetChildren())
        {
            if (child is PlayerController player)
            {
                RegisterAvatar(player);
            }
        }
    }

    /// <summary>
    /// Creates all Avatars for an uncommitted roster. Partial creation is rolled back.
    /// </summary>
    public bool CreateForMatch(
        MatchRoster roster,
        IReadOnlyList<RoomParticipant> participants,
        Func<int, int, Vector2> resolveSpawnPosition)
    {
        if (!_initialized
            || roster is null
            || participants is null
            || resolveSpawnPosition is null
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer()
            || _avatarsByMatchPlayerId.Count != 0)
        {
            return false;
        }

        List<int> createdIds = new();
        foreach (MatchPlayer matchPlayer in roster.Players)
        {
            if (roster.IsForfeited(matchPlayer.MatchPlayerId)
                || matchPlayer.Team is < 0 or > 1
                || matchPlayer.Slot < 0
                || matchPlayer.Slot >= _maximumPlayersPerTeam
                || !roster.TryGetPeerId(matchPlayer.MatchPlayerId, out int peerId)
                || peerId <= 0)
            {
                RollBackCreatedAvatars(createdIds);
                return false;
            }

            RoomParticipant? participant = FindPlayerParticipant(participants, peerId);
            if (participant is null
                || _avatarsByPeerId.ContainsKey(peerId)
                || _avatarsByMatchPlayerId.ContainsKey(matchPlayer.MatchPlayerId))
            {
                RollBackCreatedAvatars(createdIds);
                return false;
            }

            PlayerController player = _playerScene!.Instantiate<PlayerController>();
            player.Name = $"Player_{matchPlayer.MatchPlayerId}";
            player.ControlBinding.OwnerPeerId = peerId;
            player.TeamId = matchPlayer.Team;
            player.Position = resolveSpawnPosition(matchPlayer.Team, matchPlayer.Slot);
            player.ControlBinding.IsOwnerConnected = participant.IsConnected;
            player.SetReplicationVisibility(peerId, true);

            if (!RegisterAvatar(player, matchPlayer.MatchPlayerId))
            {
                player.Free();
                RollBackCreatedAvatars(createdIds);
                return false;
            }

            createdIds.Add(matchPlayer.MatchPlayerId);
            try
            {
                _spawnedPlayers!.AddChild(player);
            }
            catch (Exception exception)
            {
                GD.PushError(
                    $"[Match][Host] Could not add Avatar for MatchPlayerId {matchPlayer.MatchPlayerId}: {exception.Message}");
                RollBackCreatedAvatars(createdIds);
                return false;
            }
        }

        return createdIds.Count == roster.Count;
    }

    public bool TryGetByPeerId(int peerId, out PlayerController? player)
    {
        player = null;
        if (!_avatarsByPeerId.TryGetValue(peerId, out PlayerController? candidate)
            || !GodotObject.IsInstanceValid(candidate)
            || candidate.ControlBinding.OwnerPeerId != peerId)
        {
            _avatarsByPeerId.Remove(peerId);
            return false;
        }

        player = candidate;
        return true;
    }

    public bool TryGetByMatchPlayerId(int matchPlayerId, out PlayerController? player)
    {
        player = null;
        if (!_avatarsByMatchPlayerId.TryGetValue(matchPlayerId, out PlayerController? candidate)
            || !GodotObject.IsInstanceValid(candidate))
        {
            _avatarsByMatchPlayerId.Remove(matchPlayerId);
            return false;
        }

        player = candidate;
        return true;
    }

    public bool TryGetMatchPlayerId(PlayerController player, out int matchPlayerId)
    {
        return _matchPlayerIdsByAvatar.TryGetValue(player, out matchPlayerId);
    }

    public PlayerController? ResolvePlayer(int peerId)
    {
        return TryGetByPeerId(peerId, out PlayerController? player)
            && player is not null
            && player.ControlBinding.IsOwnerConnected
            && player.IsAlive
                ? player
                : null;
    }

    public bool SuspendByPeerId(int peerId)
    {
        if (!TryGetByPeerId(peerId, out PlayerController? player) || player is null)
        {
            return false;
        }

        player.ControlBinding.IsOwnerConnected = false;
        player.ClearMovementCommand();
        return true;
    }

    public bool TryRebind(int matchPlayerId, int newPeerId, bool ownerConnected)
    {
        if (newPeerId <= 0
            || !TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player)
            || player is null
            || (_avatarsByPeerId.TryGetValue(newPeerId, out PlayerController? existing)
                && existing != player))
        {
            return false;
        }

        int previousPeerId = player.ControlBinding.OwnerPeerId;
        if (previousPeerId > 0
            && previousPeerId != newPeerId
            && Multiplayer.HasMultiplayerPeer()
            && Array.IndexOf(Multiplayer.GetPeers(), previousPeerId) >= 0)
        {
            player.SetReplicationVisibility(previousPeerId, false);
        }

        player.ControlBinding.OwnerPeerId = newPeerId;
        player.ControlBinding.IsOwnerConnected = ownerConnected;
        player.SetReplicationVisibility(newPeerId, true);
        return true;
    }

    public bool ResetForRound(int matchPlayerId, int teamId, Vector2 spawnPosition, bool ownerConnected)
    {
        if (!TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player) || player is null)
        {
            return false;
        }

        player.ControlBinding.IsOwnerConnected = ownerConnected;
        player.ResetForRound(teamId, spawnPosition);
        return true;
    }

    public bool ReleaseByPeerId(int peerId)
    {
        if (!TryGetByPeerId(peerId, out PlayerController? player) || player is null)
        {
            return false;
        }

        ReleaseAvatar(player);
        return true;
    }

    public bool ReleaseMatchPlayer(int matchPlayerId)
    {
        if (!TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player) || player is null)
        {
            return false;
        }

        ReleaseAvatar(player);
        return true;
    }

    public void ReleaseAll()
    {
        foreach (PlayerController player in new List<PlayerController>(_avatars))
        {
            ReleaseAvatar(player);
        }

        _avatarsByPeerId.Clear();
        _avatarsByMatchPlayerId.Clear();
        _matchPlayerIdsByAvatar.Clear();
    }

    public override void _ExitTree()
    {
        _isExitingTree = true;
        if (_playerSpawner is not null)
        {
            _playerSpawner.Spawned -= OnPlayerSpawned;
            _playerSpawner.Despawned -= OnPlayerDespawned;
        }

        ReleaseAll();
    }

    private static RoomParticipant? FindPlayerParticipant(
        IReadOnlyList<RoomParticipant> participants,
        int peerId)
    {
        foreach (RoomParticipant participant in participants)
        {
            if (participant.PeerId == peerId && participant.Role == RoomRoles.Player)
            {
                return participant;
            }
        }

        return null;
    }

    private bool RegisterAvatar(PlayerController player, int matchPlayerId = 0)
    {
        if (!GodotObject.IsInstanceValid(player))
        {
            return false;
        }

        if (matchPlayerId > 0
            && _avatarsByMatchPlayerId.TryGetValue(matchPlayerId, out PlayerController? currentMatchAvatar)
            && currentMatchAvatar != player)
        {
            GD.PushError($"[Avatar] MatchPlayerId {matchPlayerId} already owns another Avatar.");
            return false;
        }

        if (player.ControlBinding.OwnerPeerId > 0
            && _avatarsByPeerId.TryGetValue(player.ControlBinding.OwnerPeerId, out PlayerController? currentPeerAvatar)
            && currentPeerAvatar != player)
        {
            GD.PushError($"[Avatar] PeerId {player.ControlBinding.OwnerPeerId} already maps to another Avatar.");
            return false;
        }

        bool added = _avatars.Add(player);
        if (added)
        {
            player.ControlBinding.OwnerPeerIdChanged += OnOwnerPeerIdChanged;
            player.CameraActiveChanged += OnPlayerCameraActiveChanged;
            player.InputUpdated += OnPlayerInputUpdated;
            player.ShotRequested += OnPlayerShotRequested;
            player.MeleeAttackRequested += OnPlayerMeleeAttackRequested;
            player.InteractUpdated += OnPlayerInteractUpdated;
            player.InventoryItemSelectionRequested += OnPlayerInventoryItemSelectionRequested;
            player.InventoryChanged += OnPlayerInventoryChanged;
            player.DropItemRequested += OnPlayerDropItemRequested;
            player.EliminatedBy += OnPlayerEliminatedBy;
            player.Eliminated += OnPlayerDepleted;
        }

        if (matchPlayerId > 0)
        {
            _avatarsByMatchPlayerId[matchPlayerId] = player;
            _matchPlayerIdsByAvatar[player] = matchPlayerId;
        }

        if (player.ControlBinding.OwnerPeerId > 0)
        {
            _avatarsByPeerId[player.ControlBinding.OwnerPeerId] = player;
        }

        if (added)
        {
            if (player.IsCameraActive)
            {
                PlayerCameraActiveChanged?.Invoke(player, true);
            }

            AvatarChanged?.Invoke();
        }

        return true;
    }

    private void UnregisterAvatar(PlayerController player)
    {
        bool removed = _avatars.Remove(player);
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, PlayerController> entry in _avatarsByPeerId)
        {
            if (entry.Value == player)
            {
                oldPeerIds.Add(entry.Key);
            }
        }

        foreach (int peerId in oldPeerIds)
        {
            _avatarsByPeerId.Remove(peerId);
        }

        if (_matchPlayerIdsByAvatar.Remove(player, out int matchPlayerId)
            && _avatarsByMatchPlayerId.TryGetValue(matchPlayerId, out PlayerController? indexed)
            && indexed == player)
        {
            _avatarsByMatchPlayerId.Remove(matchPlayerId);
        }

        if (removed)
        {
            // Revoke this Avatar as a possible local Vision observer before dropping subscriptions.
            PlayerCameraActiveChanged?.Invoke(player, false);
            player.ControlBinding.OwnerPeerIdChanged -= OnOwnerPeerIdChanged;
            player.CameraActiveChanged -= OnPlayerCameraActiveChanged;
            player.InputUpdated -= OnPlayerInputUpdated;
            player.ShotRequested -= OnPlayerShotRequested;
            player.MeleeAttackRequested -= OnPlayerMeleeAttackRequested;
            player.InteractUpdated -= OnPlayerInteractUpdated;
            player.InventoryItemSelectionRequested -= OnPlayerInventoryItemSelectionRequested;
            player.InventoryChanged -= OnPlayerInventoryChanged;
            player.DropItemRequested -= OnPlayerDropItemRequested;
            player.EliminatedBy -= OnPlayerEliminatedBy;
            player.Eliminated -= OnPlayerDepleted;
            if (!_isExitingTree)
            {
                AvatarChanged?.Invoke();
            }
        }
    }

    private void ReleaseAvatar(PlayerController player)
    {
        UnregisterAvatar(player);
        if (!GodotObject.IsInstanceValid(player))
        {
            return;
        }

        player.StopSessionProcessing();
        player.ControlBinding.IsOwnerConnected = false;
        player.ControlBinding.OwnerPeerId = 0;
        if (player.IsInsideTree())
        {
            player.QueueFree();
        }
        else
        {
            player.Free();
        }
    }

    private void RollBackCreatedAvatars(IReadOnlyList<int> createdIds)
    {
        for (int index = createdIds.Count - 1; index >= 0; index--)
        {
            ReleaseMatchPlayer(createdIds[index]);
        }
    }

    private void OnPlayerSpawned(Node node)
    {
        if (!_isExitingTree && node is PlayerController player)
        {
            RegisterAvatar(player);
        }
    }

    private void OnPlayerDespawned(Node node)
    {
        if (node is PlayerController player)
        {
            UnregisterAvatar(player);
        }
    }

    private void OnOwnerPeerIdChanged(PlayerControlBinding binding)
    {
        PlayerController player = binding.GetParent<PlayerController>();
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, PlayerController> entry in _avatarsByPeerId)
        {
            if (entry.Value == player)
            {
                oldPeerIds.Add(entry.Key);
            }
        }

        foreach (int peerId in oldPeerIds)
        {
            _avatarsByPeerId.Remove(peerId);
        }

        if (binding.OwnerPeerId <= 0)
        {
            return;
        }

        if (_avatarsByPeerId.TryGetValue(binding.OwnerPeerId, out PlayerController? existing)
            && existing != player)
        {
            GD.PushError(
                $"[Avatar] Cannot index Player {player.Name}: PeerId {binding.OwnerPeerId} already belongs to another Avatar.");
            return;
        }

        _avatarsByPeerId[binding.OwnerPeerId] = player;
        // On a Client the Room snapshot can arrive before this replicated rebind, so
        // consumers that resolve Avatars by PeerId (spectator camera) must refresh now.
        AvatarChanged?.Invoke();
    }

    private void OnPlayerCameraActiveChanged(PlayerController player, bool active)
    {
        PlayerCameraActiveChanged?.Invoke(player, active);
    }

    private void OnPlayerInputUpdated(PlayerController player, Vector2 direction, float rotation)
    {
        PlayerInputUpdated?.Invoke(player, direction, rotation);
    }

    private void OnPlayerShotRequested(PlayerController player, long shotId, float aimRotation)
    {
        PlayerShotRequested?.Invoke(player, shotId, aimRotation);
    }

    private void OnPlayerMeleeAttackRequested(PlayerController player, long attackId, float aimRotation)
    {
        PlayerMeleeAttackRequested?.Invoke(player, attackId, aimRotation);
    }

    private void OnPlayerInteractUpdated(PlayerController player, bool isHoldingInteract)
    {
        PlayerInteractUpdated?.Invoke(player, isHoldingInteract);
    }

    private void OnPlayerInventoryItemSelectionRequested(PlayerController player, string itemId)
    {
        PlayerInventoryItemSelectionRequested?.Invoke(player, itemId);
    }

    private void OnPlayerInventoryChanged(PlayerController player)
    {
        PlayerInventoryChanged?.Invoke(player);
    }

    private void OnPlayerDropItemRequested(PlayerController player)
    {
        PlayerDropItemRequested?.Invoke(player);
    }

    private void OnPlayerEliminatedBy(PlayerController player, DamageInfo damageInfo)
    {
        if (_matchPlayerIdsByAvatar.TryGetValue(player, out int victimMatchPlayerId))
        {
            PlayerKilled?.Invoke(victimMatchPlayerId, damageInfo);
        }
    }

    private void OnPlayerDepleted(PlayerController player)
    {
        if (_matchPlayerIdsByAvatar.TryGetValue(player, out int matchPlayerId))
        {
            PlayerEliminated?.Invoke(matchPlayerId, player);
        }
    }
}
