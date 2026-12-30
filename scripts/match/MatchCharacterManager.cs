using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns CharacterController instances and their per-process identity indexes.
/// MatchPlayerId is authoritative on the Host; PeerId is a derived routing index.
/// </summary>
public partial class MatchCharacterManager : Node
{
    private PackedScene? _characterScene;
    private MulticharacterSpawner? _characterSpawner;
    private Node2D? _spawnedCharacters;
    private int _maximumPlayersPerTeam;
    private bool _initialized;
    private bool _isExitingTree;

    private readonly HashSet<CharacterController> _characters = new();
    private readonly Dictionary<int, CharacterController> _charactersByPeerId = new();
    private readonly Dictionary<int, CharacterController> _charactersByMatchPlayerId = new();
    private readonly Dictionary<CharacterController, int> _matchPlayerIdsByCharacter = new();

    public event Action? CharacterChanged;
    public event Action<CharacterController, bool>? PlayerCameraActiveChanged;
    public event Action<CharacterController, Vector2, float>? PlayerInputUpdated;
    public event Action<CharacterController, long, float>? PlayerShotRequested;
    public event Action<CharacterController, long, float>? PlayerMeleeAttackRequested;
    public event Action<CharacterController, bool>? PlayerInteractUpdated;
    public event Action<CharacterController, string>? CharacterInventoryItemSelectionRequested;
    public event Action<CharacterController>? CharacterInventoryChanged;
    public event Action<CharacterController>? PlayerDropItemRequested;
    public event Action<int, CharacterController>? CharacterEliminated;
    public event Action<int, DamageInfo>? CharacterKilled;

    public int CharacterCount => _characters.Count;
    public IEnumerable<CharacterController> Characters => _characters;

    public void Initialize(
        PackedScene characterScene,
        MulticharacterSpawner characterSpawner,
        Node2D spawnedCharacters,
        int maximumPlayersPerTeam)
    {
        if (_initialized)
        {
            throw new InvalidOperationException("MatchCharacterManager is already initialized.");
        }

        if (characterScene is null
            || characterSpawner is null
            || spawnedCharacters is null
            || maximumPlayersPerTeam <= 0)
        {
            throw new ArgumentException("MatchCharacterManager requires a Player scene, spawner, container and positive team capacity.");
        }

        _characterScene = characterScene;
        _characterSpawner = characterSpawner;
        _spawnedCharacters = spawnedCharacters;
        _maximumPlayersPerTeam = maximumPlayersPerTeam;
        _characterSpawner.AddSpawnableScene(_characterScene.ResourcePath);
        _characterSpawner.SpawnLimit = (uint)(_maximumPlayersPerTeam * 2);
        _characterSpawner.Spawned += OnPlayerSpawned;
        _characterSpawner.Despawned += OnPlayerDespawned;
        _initialized = true;

        foreach (Node child in _spawnedCharacters.GetChildren())
        {
            if (child is CharacterController player)
            {
                RegisterCharacter(player);
            }
        }
    }

    /// <summary>
    /// Creates all Characters for an uncommitted roster. Partial creation is rolled back.
    /// </summary>
    public bool CreateCharactersForMatch(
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
            || _charactersByMatchPlayerId.Count != 0)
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
                RollBackCreatedCharacters(createdIds);
                return false;
            }

            RoomParticipant? participant = FindPlayerParticipant(participants, peerId);
            if (participant is null
                || _charactersByPeerId.ContainsKey(peerId)
                || _charactersByMatchPlayerId.ContainsKey(matchPlayer.MatchPlayerId))
            {
                RollBackCreatedCharacters(createdIds);
                return false;
            }

            CharacterController player = _characterScene!.Instantiate<CharacterController>();
            player.Name = $"Player_{matchPlayer.MatchPlayerId}";
            player.ControlBinding.OwnerPeerId = peerId;
            player.TeamId = matchPlayer.Team;
            player.Position = resolveSpawnPosition(matchPlayer.Team, matchPlayer.Slot);
            player.ControlBinding.IsOwnerConnected = participant.IsConnected;
            player.SetReplicationVisibility(peerId, true);

            if (!RegisterCharacter(player, matchPlayer.MatchPlayerId))
            {
                player.Free();
                RollBackCreatedCharacters(createdIds);
                return false;
            }

            createdIds.Add(matchPlayer.MatchPlayerId);
            try
            {
                _spawnedCharacters!.AddChild(player);
            }
            catch (Exception exception)
            {
                GD.PushError(
                    $"[Match][Host] Could not add Character for MatchPlayerId {matchPlayer.MatchPlayerId}: {exception.Message}");
                RollBackCreatedCharacters(createdIds);
                return false;
            }
        }

        return createdIds.Count == roster.Count;
    }

    public bool TryGetCharacterByPeerId(int peerId, out CharacterController? player)
    {
        player = null;
        if (!_charactersByPeerId.TryGetValue(peerId, out CharacterController? candidate)
            || !GodotObject.IsInstanceValid(candidate)
            || candidate.ControlBinding.OwnerPeerId != peerId)
        {
            _charactersByPeerId.Remove(peerId);
            return false;
        }

        player = candidate;
        return true;
    }

    public bool TryGetCharacterByMatchPlayerId(int matchPlayerId, out CharacterController? player)
    {
        player = null;
        if (!_charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? candidate)
            || !GodotObject.IsInstanceValid(candidate))
        {
            _charactersByMatchPlayerId.Remove(matchPlayerId);
            return false;
        }

        player = candidate;
        return true;
    }

    public bool TryGetMatchPlayerId(CharacterController player, out int matchPlayerId)
    {
        return _matchPlayerIdsByCharacter.TryGetValue(player, out matchPlayerId);
    }

    public CharacterController? ResolveCharacter(int peerId)
    {
        return TryGetCharacterByPeerId(peerId, out CharacterController? player)
            && player is not null
            && player.ControlBinding.IsOwnerConnected
            && player.IsAlive
                ? player
                : null;
    }

    public bool SuspendCharacterByPeerId(int peerId)
    {
        if (!TryGetCharacterByPeerId(peerId, out CharacterController? player) || player is null)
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
            || !TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? player)
            || player is null
            || (_charactersByPeerId.TryGetValue(newPeerId, out CharacterController? existing)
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

    public bool ResetCharacterForRound(int matchPlayerId, int teamId, Vector2 spawnPosition, bool ownerConnected)
    {
        if (!TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? player) || player is null)
        {
            return false;
        }

        player.ControlBinding.IsOwnerConnected = ownerConnected;
        player.ResetCharacterForRound(teamId, spawnPosition);
        return true;
    }

    public bool ReleaseCharacterByPeerId(int peerId)
    {
        if (!TryGetCharacterByPeerId(peerId, out CharacterController? player) || player is null)
        {
            return false;
        }

        ReleaseCharacter(player);
        return true;
    }

    public bool ReleaseCharacterForMatchPlayer(int matchPlayerId)
    {
        if (!TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? player) || player is null)
        {
            return false;
        }

        ReleaseCharacter(player);
        return true;
    }

    public void ReleaseAllCharacters()
    {
        foreach (CharacterController player in new List<CharacterController>(_characters))
        {
            ReleaseCharacter(player);
        }

        _charactersByPeerId.Clear();
        _charactersByMatchPlayerId.Clear();
        _matchPlayerIdsByCharacter.Clear();
    }

    public override void _ExitTree()
    {
        _isExitingTree = true;
        if (_characterSpawner is not null)
        {
            _characterSpawner.Spawned -= OnPlayerSpawned;
            _characterSpawner.Despawned -= OnPlayerDespawned;
        }

        ReleaseAllCharacters();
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

    private bool RegisterCharacter(CharacterController player, int matchPlayerId = 0)
    {
        if (!GodotObject.IsInstanceValid(player))
        {
            return false;
        }

        if (matchPlayerId > 0
            && _charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? currentMatchCharacter)
            && currentMatchCharacter != player)
        {
            GD.PushError($"[Character] MatchPlayerId {matchPlayerId} already owns another Character.");
            return false;
        }

        if (player.ControlBinding.OwnerPeerId > 0
            && _charactersByPeerId.TryGetValue(player.ControlBinding.OwnerPeerId, out CharacterController? currentPeerCharacter)
            && currentPeerCharacter != player)
        {
            GD.PushError($"[Character] PeerId {player.ControlBinding.OwnerPeerId} already maps to another Character.");
            return false;
        }

        bool added = _characters.Add(player);
        if (added)
        {
            player.ControlBinding.OwnerPeerIdChanged += OnOwnerPeerIdChanged;
            player.CameraActiveChanged += OnPlayerCameraActiveChanged;
            player.InputUpdated += OnPlayerInputUpdated;
            player.ShotRequested += OnPlayerShotRequested;
            player.MeleeAttackRequested += OnPlayerMeleeAttackRequested;
            player.InteractUpdated += OnPlayerInteractUpdated;
            player.InventoryItemSelectionRequested += OnCharacterInventoryItemSelectionRequested;
            player.InventoryChanged += OnCharacterInventoryChanged;
            player.DropItemRequested += OnPlayerDropItemRequested;
            player.EliminatedBy += OnCharacterEliminatedBy;
            player.Eliminated += OnPlayerDepleted;
        }

        if (matchPlayerId > 0)
        {
            _charactersByMatchPlayerId[matchPlayerId] = player;
            _matchPlayerIdsByCharacter[player] = matchPlayerId;
        }

        if (player.ControlBinding.OwnerPeerId > 0)
        {
            _charactersByPeerId[player.ControlBinding.OwnerPeerId] = player;
        }

        if (added)
        {
            if (player.IsCameraActive)
            {
                PlayerCameraActiveChanged?.Invoke(player, true);
            }

            CharacterChanged?.Invoke();
        }

        return true;
    }

    private void UnregisterCharacter(CharacterController player)
    {
        bool removed = _characters.Remove(player);
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, CharacterController> entry in _charactersByPeerId)
        {
            if (entry.Value == player)
            {
                oldPeerIds.Add(entry.Key);
            }
        }

        foreach (int peerId in oldPeerIds)
        {
            _charactersByPeerId.Remove(peerId);
        }

        if (_matchPlayerIdsByCharacter.Remove(player, out int matchPlayerId)
            && _charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? indexed)
            && indexed == player)
        {
            _charactersByMatchPlayerId.Remove(matchPlayerId);
        }

        if (removed)
        {
            // Revoke this Character as a possible local Vision observer before dropping subscriptions.
            PlayerCameraActiveChanged?.Invoke(player, false);
            player.ControlBinding.OwnerPeerIdChanged -= OnOwnerPeerIdChanged;
            player.CameraActiveChanged -= OnPlayerCameraActiveChanged;
            player.InputUpdated -= OnPlayerInputUpdated;
            player.ShotRequested -= OnPlayerShotRequested;
            player.MeleeAttackRequested -= OnPlayerMeleeAttackRequested;
            player.InteractUpdated -= OnPlayerInteractUpdated;
            player.InventoryItemSelectionRequested -= OnCharacterInventoryItemSelectionRequested;
            player.InventoryChanged -= OnCharacterInventoryChanged;
            player.DropItemRequested -= OnPlayerDropItemRequested;
            player.EliminatedBy -= OnCharacterEliminatedBy;
            player.Eliminated -= OnPlayerDepleted;
            if (!_isExitingTree)
            {
                CharacterChanged?.Invoke();
            }
        }
    }

    private void ReleaseCharacter(CharacterController player)
    {
        UnregisterCharacter(player);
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

    private void RollBackCreatedCharacters(IReadOnlyList<int> createdIds)
    {
        for (int index = createdIds.Count - 1; index >= 0; index--)
        {
            ReleaseCharacterForMatchPlayer(createdIds[index]);
        }
    }

    private void OnPlayerSpawned(Node node)
    {
        if (!_isExitingTree && node is CharacterController player)
        {
            RegisterCharacter(player);
        }
    }

    private void OnPlayerDespawned(Node node)
    {
        if (node is CharacterController player)
        {
            UnregisterCharacter(player);
        }
    }

    private void OnOwnerPeerIdChanged(PlayerControlBinding binding)
    {
        CharacterController player = binding.GetParent<CharacterController>();
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, CharacterController> entry in _charactersByPeerId)
        {
            if (entry.Value == player)
            {
                oldPeerIds.Add(entry.Key);
            }
        }

        foreach (int peerId in oldPeerIds)
        {
            _charactersByPeerId.Remove(peerId);
        }

        if (binding.OwnerPeerId <= 0)
        {
            return;
        }

        if (_charactersByPeerId.TryGetValue(binding.OwnerPeerId, out CharacterController? existing)
            && existing != player)
        {
            GD.PushError(
                $"[Character] Cannot index Player {player.Name}: PeerId {binding.OwnerPeerId} already belongs to another Character.");
            return;
        }

        _charactersByPeerId[binding.OwnerPeerId] = player;
        // On a Client the Room snapshot can arrive before this replicated rebind, so
        // consumers that resolve Characters by PeerId (spectator camera) must refresh now.
        CharacterChanged?.Invoke();
    }

    private void OnPlayerCameraActiveChanged(CharacterController player, bool active)
    {
        PlayerCameraActiveChanged?.Invoke(player, active);
    }

    private void OnPlayerInputUpdated(CharacterController player, Vector2 direction, float rotation)
    {
        PlayerInputUpdated?.Invoke(player, direction, rotation);
    }

    private void OnPlayerShotRequested(CharacterController player, long shotId, float aimRotation)
    {
        PlayerShotRequested?.Invoke(player, shotId, aimRotation);
    }

    private void OnPlayerMeleeAttackRequested(CharacterController player, long attackId, float aimRotation)
    {
        PlayerMeleeAttackRequested?.Invoke(player, attackId, aimRotation);
    }

    private void OnPlayerInteractUpdated(CharacterController player, bool isHoldingInteract)
    {
        PlayerInteractUpdated?.Invoke(player, isHoldingInteract);
    }

    private void OnCharacterInventoryItemSelectionRequested(CharacterController player, string itemId)
    {
        CharacterInventoryItemSelectionRequested?.Invoke(player, itemId);
    }

    private void OnCharacterInventoryChanged(CharacterController player)
    {
        CharacterInventoryChanged?.Invoke(player);
    }

    private void OnPlayerDropItemRequested(CharacterController player)
    {
        PlayerDropItemRequested?.Invoke(player);
    }

    private void OnCharacterEliminatedBy(CharacterController player, DamageInfo damageInfo)
    {
        if (_matchPlayerIdsByCharacter.TryGetValue(player, out int victimMatchPlayerId))
        {
            CharacterKilled?.Invoke(victimMatchPlayerId, damageInfo);
        }
    }

    private void OnPlayerDepleted(CharacterController player)
    {
        if (_matchPlayerIdsByCharacter.TryGetValue(player, out int matchPlayerId))
        {
            CharacterEliminated?.Invoke(matchPlayerId, player);
        }
    }
}
