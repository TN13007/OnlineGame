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
    private MultiplayerSpawner? _characterSpawner;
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
    public event Action<CharacterController>? CharacterInventoryContentChanged;
    public event Action<CharacterController, int, bool>? CharacterReplicationVisibilityChanged;
    public event Action<CharacterController>? PlayerDropItemRequested;
    public event Action<int, CharacterController>? CharacterEliminated;
    public event Action<int, DamageInfo>? CharacterKilled;

    public int CharacterCount => _characters.Count;
    public IEnumerable<CharacterController> Characters => _characters;

    public void Initialize(
        PackedScene characterScene,
        MultiplayerSpawner characterSpawner,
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
            throw new ArgumentException("MatchCharacterManager requires a Character scene, spawner, container and positive team capacity.");
        }

        _characterScene = characterScene;
        _characterSpawner = characterSpawner;
        _spawnedCharacters = spawnedCharacters;
        _maximumPlayersPerTeam = maximumPlayersPerTeam;
        _characterSpawner.AddSpawnableScene(_characterScene.ResourcePath);
        _characterSpawner.SpawnLimit = (uint)(_maximumPlayersPerTeam * 2);
        _characterSpawner.Spawned += OnCharacterSpawned;
        _characterSpawner.Despawned += OnCharacterDespawned;
        _initialized = true;

        foreach (Node child in _spawnedCharacters.GetChildren())
        {
            if (child is CharacterController character)
            {
                RegisterCharacter(character);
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

            CharacterController character = _characterScene!.Instantiate<CharacterController>();
            character.Name = $"Character_{matchPlayer.MatchPlayerId}";
            character.ControlBinding.OwnerPeerId = peerId;
            character.TeamId = matchPlayer.Team;
            character.Position = resolveSpawnPosition(matchPlayer.Team, matchPlayer.Slot);
            character.ControlBinding.IsOwnerConnected = participant.IsConnected;
            character.SetReplicationVisibility(peerId, true);

            if (!RegisterCharacter(character, matchPlayer.MatchPlayerId))
            {
                character.Free();
                RollBackCreatedCharacters(createdIds);
                return false;
            }

            createdIds.Add(matchPlayer.MatchPlayerId);
            try
            {
                _spawnedCharacters!.AddChild(character);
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

    public bool TryGetCharacterByPeerId(int peerId, out CharacterController? character)
    {
        character = null;
        if (!_charactersByPeerId.TryGetValue(peerId, out CharacterController? candidate)
            || !GodotObject.IsInstanceValid(candidate)
            || candidate.ControlBinding.OwnerPeerId != peerId)
        {
            _charactersByPeerId.Remove(peerId);
            return false;
        }

        character = candidate;
        return true;
    }

    public bool TryGetCharacterByMatchPlayerId(int matchPlayerId, out CharacterController? character)
    {
        character = null;
        if (!_charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? candidate)
            || !GodotObject.IsInstanceValid(candidate))
        {
            _charactersByMatchPlayerId.Remove(matchPlayerId);
            return false;
        }

        character = candidate;
        return true;
    }

    public bool TryGetMatchPlayerId(CharacterController character, out int matchPlayerId)
    {
        return _matchPlayerIdsByCharacter.TryGetValue(character, out matchPlayerId);
    }

    public CharacterController? ResolveCharacter(int peerId)
    {
        return TryGetCharacterByPeerId(peerId, out CharacterController? character)
            && character is not null
            && character.ControlBinding.IsOwnerConnected
            && character.IsAlive
                ? character
                : null;
    }

    public bool SuspendCharacterByPeerId(int peerId)
    {
        if (!TryGetCharacterByPeerId(peerId, out CharacterController? character) || character is null)
        {
            return false;
        }

        character.ControlBinding.IsOwnerConnected = false;
        character.ClearMovementCommand();
        return true;
    }

    public bool TryRebindCharacter(int matchPlayerId, int newPeerId, bool ownerConnected)
    {
        if (newPeerId <= 0
            || !TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character)
            || character is null
            || (_charactersByPeerId.TryGetValue(newPeerId, out CharacterController? existing)
                && existing != character))
        {
            return false;
        }

        int previousPeerId = character.ControlBinding.OwnerPeerId;
        if (previousPeerId > 0
            && previousPeerId != newPeerId
            && Multiplayer.HasMultiplayerPeer()
            && Array.IndexOf(Multiplayer.GetPeers(), previousPeerId) >= 0)
        {
            character.SetReplicationVisibility(previousPeerId, false);
        }

        character.ControlBinding.OwnerPeerId = newPeerId;
        character.ControlBinding.IsOwnerConnected = ownerConnected;
        character.SetReplicationVisibility(newPeerId, true);
        return true;
    }

    public bool ResetCharacterForRound(int matchPlayerId, int teamId, Vector2 spawnPosition, bool ownerConnected)
    {
        if (!TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character) || character is null)
        {
            return false;
        }

        character.ControlBinding.IsOwnerConnected = ownerConnected;
        character.ResetForRound(teamId, spawnPosition);
        return true;
    }

    public bool ReleaseCharacterByPeerId(int peerId)
    {
        if (!TryGetCharacterByPeerId(peerId, out CharacterController? character) || character is null)
        {
            return false;
        }

        ReleaseCharacter(character);
        return true;
    }

    public bool ReleaseCharacterForMatchPlayer(int matchPlayerId)
    {
        if (!TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character) || character is null)
        {
            return false;
        }

        ReleaseCharacter(character);
        return true;
    }

    public void ReleaseAllCharacters()
    {
        foreach (CharacterController character in new List<CharacterController>(_characters))
        {
            ReleaseCharacter(character);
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
            _characterSpawner.Spawned -= OnCharacterSpawned;
            _characterSpawner.Despawned -= OnCharacterDespawned;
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

    private bool RegisterCharacter(CharacterController character, int matchPlayerId = 0)
    {
        if (!GodotObject.IsInstanceValid(character))
        {
            return false;
        }

        if (matchPlayerId > 0
            && _charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? currentMatchCharacter)
            && currentMatchCharacter != character)
        {
            GD.PushError($"[Character] MatchPlayerId {matchPlayerId} already owns another Character.");
            return false;
        }

        if (character.ControlBinding.OwnerPeerId > 0
            && _charactersByPeerId.TryGetValue(character.ControlBinding.OwnerPeerId, out CharacterController? currentPeerCharacter)
            && currentPeerCharacter != character)
        {
            GD.PushError($"[Character] PeerId {character.ControlBinding.OwnerPeerId} already maps to another Character.");
            return false;
        }

        bool added = _characters.Add(character);
        if (added)
        {
            character.ControlBinding.OwnerPeerIdChanged += OnOwnerPeerIdChanged;
            character.CameraActiveChanged += OnPlayerCameraActiveChanged;
            character.InputUpdated += OnPlayerInputUpdated;
            character.ShotRequested += OnPlayerShotRequested;
            character.MeleeAttackRequested += OnPlayerMeleeAttackRequested;
            character.InteractUpdated += OnPlayerInteractUpdated;
            character.InventoryItemSelectionRequested += OnCharacterInventoryItemSelectionRequested;
            character.InventoryChanged += OnCharacterInventoryChanged;
            character.InventoryContentChanged += OnCharacterInventoryContentChanged;
            character.ReplicationVisibilityChanged += OnCharacterReplicationVisibilityChanged;
            character.DropItemRequested += OnPlayerDropItemRequested;
            character.EliminatedBy += OnCharacterEliminatedBy;
            character.Eliminated += OnCharacterDepleted;
        }

        if (matchPlayerId > 0)
        {
            _charactersByMatchPlayerId[matchPlayerId] = character;
            _matchPlayerIdsByCharacter[character] = matchPlayerId;
        }

        if (character.ControlBinding.OwnerPeerId > 0)
        {
            _charactersByPeerId[character.ControlBinding.OwnerPeerId] = character;
        }

        if (added)
        {
            if (character.IsCameraActive)
            {
                PlayerCameraActiveChanged?.Invoke(character, true);
            }

            CharacterChanged?.Invoke();
        }

        return true;
    }

    private void UnregisterCharacter(CharacterController character)
    {
        bool removed = _characters.Remove(character);
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, CharacterController> entry in _charactersByPeerId)
        {
            if (entry.Value == character)
            {
                oldPeerIds.Add(entry.Key);
            }
        }

        foreach (int peerId in oldPeerIds)
        {
            _charactersByPeerId.Remove(peerId);
        }

        if (_matchPlayerIdsByCharacter.Remove(character, out int matchPlayerId)
            && _charactersByMatchPlayerId.TryGetValue(matchPlayerId, out CharacterController? indexed)
            && indexed == character)
        {
            _charactersByMatchPlayerId.Remove(matchPlayerId);
        }

        if (removed)
        {
            // Revoke this Character as a possible local Vision observer before dropping subscriptions.
            PlayerCameraActiveChanged?.Invoke(character, false);
            character.ControlBinding.OwnerPeerIdChanged -= OnOwnerPeerIdChanged;
            character.CameraActiveChanged -= OnPlayerCameraActiveChanged;
            character.InputUpdated -= OnPlayerInputUpdated;
            character.ShotRequested -= OnPlayerShotRequested;
            character.MeleeAttackRequested -= OnPlayerMeleeAttackRequested;
            character.InteractUpdated -= OnPlayerInteractUpdated;
            character.InventoryItemSelectionRequested -= OnCharacterInventoryItemSelectionRequested;
            character.InventoryChanged -= OnCharacterInventoryChanged;
            character.InventoryContentChanged -= OnCharacterInventoryContentChanged;
            character.ReplicationVisibilityChanged -= OnCharacterReplicationVisibilityChanged;
            character.DropItemRequested -= OnPlayerDropItemRequested;
            character.EliminatedBy -= OnCharacterEliminatedBy;
            character.Eliminated -= OnCharacterDepleted;
            if (!_isExitingTree)
            {
                CharacterChanged?.Invoke();
            }
        }
    }

    private void ReleaseCharacter(CharacterController character)
    {
        UnregisterCharacter(character);
        if (!GodotObject.IsInstanceValid(character))
        {
            return;
        }

        character.StopSessionProcessing();
        character.ControlBinding.IsOwnerConnected = false;
        character.ControlBinding.OwnerPeerId = 0;
        if (character.IsInsideTree())
        {
            character.QueueFree();
        }
        else
        {
            character.Free();
        }
    }

    private void RollBackCreatedCharacters(IReadOnlyList<int> createdIds)
    {
        for (int index = createdIds.Count - 1; index >= 0; index--)
        {
            ReleaseCharacterForMatchPlayer(createdIds[index]);
        }
    }

    private void OnCharacterSpawned(Node node)
    {
        if (!_isExitingTree && node is CharacterController character)
        {
            RegisterCharacter(character);
        }
    }

    private void OnCharacterDespawned(Node node)
    {
        if (node is CharacterController character)
        {
            UnregisterCharacter(character);
        }
    }

    private void OnOwnerPeerIdChanged(PlayerControlBinding binding)
    {
        CharacterController character = binding.GetParent<CharacterController>();
        List<int> oldPeerIds = new();
        foreach (KeyValuePair<int, CharacterController> entry in _charactersByPeerId)
        {
            if (entry.Value == character)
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
            && existing != character)
        {
            GD.PushError(
                $"[Character] Cannot index Character {character.Name}: PeerId {binding.OwnerPeerId} already belongs to another Character.");
            return;
        }

        _charactersByPeerId[binding.OwnerPeerId] = character;
        // On a Client the Room snapshot can arrive before this replicated rebind, so
        // consumers that resolve Characters by PeerId (spectator camera) must refresh now.
        CharacterChanged?.Invoke();
    }

    private void OnPlayerCameraActiveChanged(CharacterController character, bool active)
    {
        PlayerCameraActiveChanged?.Invoke(character, active);
    }

    private void OnPlayerInputUpdated(CharacterController character, Vector2 direction, float rotation)
    {
        PlayerInputUpdated?.Invoke(character, direction, rotation);
    }

    private void OnPlayerShotRequested(CharacterController character, long shotId, float aimRotation)
    {
        PlayerShotRequested?.Invoke(character, shotId, aimRotation);
    }

    private void OnPlayerMeleeAttackRequested(CharacterController character, long attackId, float aimRotation)
    {
        PlayerMeleeAttackRequested?.Invoke(character, attackId, aimRotation);
    }

    private void OnPlayerInteractUpdated(CharacterController character, bool isHoldingInteract)
    {
        PlayerInteractUpdated?.Invoke(character, isHoldingInteract);
    }

    private void OnCharacterInventoryItemSelectionRequested(CharacterController character, string itemId)
    {
        CharacterInventoryItemSelectionRequested?.Invoke(character, itemId);
    }

    private void OnCharacterInventoryChanged(CharacterController character)
    {
        CharacterInventoryChanged?.Invoke(character);
    }

    private void OnCharacterInventoryContentChanged(CharacterController character)
    {
        CharacterInventoryContentChanged?.Invoke(character);
    }

    private void OnCharacterReplicationVisibilityChanged(
        CharacterController character,
        int peerId,
        bool visible)
    {
        CharacterReplicationVisibilityChanged?.Invoke(character, peerId, visible);
    }

    private void OnPlayerDropItemRequested(CharacterController character)
    {
        PlayerDropItemRequested?.Invoke(character);
    }

    private void OnCharacterEliminatedBy(CharacterController character, DamageInfo damageInfo)
    {
        if (_matchPlayerIdsByCharacter.TryGetValue(character, out int victimMatchPlayerId))
        {
            CharacterKilled?.Invoke(victimMatchPlayerId, damageInfo);
        }
    }

    private void OnCharacterDepleted(CharacterController character)
    {
        if (_matchPlayerIdsByCharacter.TryGetValue(character, out int matchPlayerId))
        {
            CharacterEliminated?.Invoke(matchPlayerId, character);
        }
    }
}
