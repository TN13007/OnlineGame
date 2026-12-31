using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Coordinates Host-authoritative Player visibility for remote peers and the local Host view.
/// Map geometry and Player ownership remain with their existing systems.
/// </summary>
public partial class HostPlayerVisibilityCoordinator : Node, ISessionResettable
{
    private const int NoPeerId = 0;
    private const int NoTeamId = -1;

    [Export(PropertyHint.Range, "0.02, 1.0, 0.01")]
    public double RefreshIntervalSeconds { get; set; } = 0.1;

    private readonly VisionOccluderSource _occluderSource = new();
    private readonly Dictionary<int, int> _spectatorTargetsByPeerId = new();
    private readonly HashSet<int> _knownRecipientPeerIds = new();

    private MatchCharacterManager? _characterManager;
    private RoomLobby? _roomLobby;
    private VisionProfile? _profile;
    private Node2D? _mapRoot;
    private Func<int, bool>? _isEliminatedResolver;
    private bool _initialized;
    private bool _matchActive;
    private double _elapsed;

    public bool Initialize(
        MatchCharacterManager characterManager,
        RoomLobby roomLobby,
        Node2D mapRoot,
        VisionProfile profile,
        Func<int, bool> isEliminatedResolver,
        out string error)
    {
        Clear();

        if (!Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer())
        {
            error = "HostPlayerVisibilityCoordinator can only be initialized by the Host.";
            return false;
        }

        if (characterManager is null
            || roomLobby is null
            || mapRoot is null
            || profile is null
            || isEliminatedResolver is null
            || !GodotObject.IsInstanceValid(mapRoot)
            || !mapRoot.IsInsideTree())
        {
            error = "Host visibility requires an Character manager, Room lobby, map root, valid profile and elimination resolver.";
            return false;
        }

        if (!double.IsFinite(RefreshIntervalSeconds) || RefreshIntervalSeconds <= 0.0)
        {
            error = "RefreshIntervalSeconds must be a finite value greater than zero.";
            return false;
        }

        if (!profile.TryValidate(out error) || !_occluderSource.Initialize(mapRoot, out error))
        {
            return false;
        }

        _characterManager = characterManager;
        _roomLobby = roomLobby;
        _mapRoot = mapRoot;
        _profile = profile;
        _isEliminatedResolver = isEliminatedResolver;
        _initialized = true;
        SetPhysicsProcess(true);
        error = string.Empty;
        return true;
    }

    public void SetMatchActive(bool active)
    {
        if (!_initialized)
        {
            return;
        }

        _matchActive = active;
        _elapsed = 0.0;
        if (!active)
        {
            _spectatorTargetsByPeerId.Clear();
            ResetHostLocalVisibility();
            HideKnownRecipients();
        }
    }

    /// <summary>
    /// Applies a target already validated by Main against Room membership and spectator rules.
    /// Passing NoPeerId clears an explicit selection and restores the safe default target.
    /// </summary>
    public void SetSpectatorTarget(int observerPeerId, int targetPeerId)
    {
        if (!_initialized || observerPeerId <= NoPeerId)
        {
            return;
        }

        if (targetPeerId <= NoPeerId)
        {
            _spectatorTargetsByPeerId.Remove(observerPeerId);
            return;
        }

        _spectatorTargetsByPeerId[observerPeerId] = targetPeerId;
    }

    public void RemovePeer(int peerId)
    {
        if (peerId <= NoPeerId)
        {
            return;
        }

        _spectatorTargetsByPeerId.Remove(peerId);
        bool peerIsConnected = Multiplayer.HasMultiplayerPeer()
            && Multiplayer.IsServer()
            && Multiplayer.GetPeers().Contains(peerId);

        if (peerIsConnected)
        {
            foreach (CharacterController character in GetActiveCharacters())
            {
                character.SetReplicationVisibility(peerId, false);
            }
        }

        int[] observersUsingPeer = _spectatorTargetsByPeerId
            .Where(entry => entry.Value == peerId)
            .Select(entry => entry.Key)
            .ToArray();
        foreach (int observerPeerId in observersUsingPeer)
        {
            _spectatorTargetsByPeerId.Remove(observerPeerId);
        }

        _knownRecipientPeerIds.Remove(peerId);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_initialized
            || !_matchActive
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer()
            || !double.IsFinite(RefreshIntervalSeconds)
            || RefreshIntervalSeconds <= 0.0)
        {
            return;
        }

        _elapsed += delta;
        if (_elapsed < RefreshIntervalSeconds)
        {
            return;
        }

        _elapsed %= RefreshIntervalSeconds;
        UpdateVisibility();
    }

    public void ResetSession()
    {
        Clear();
    }

    public void Clear()
    {
        ResetHostLocalVisibility();
        HideKnownRecipients();

        _matchActive = false;
        _spectatorTargetsByPeerId.Clear();
        _knownRecipientPeerIds.Clear();
        _occluderSource.Clear();
        _characterManager = null;
        _roomLobby = null;
        _profile = null;
        _mapRoot = null;
        _isEliminatedResolver = null;
        _initialized = false;
        _elapsed = 0.0;
        SetPhysicsProcess(false);
    }

    public override void _ExitTree()
    {
        Clear();
    }

    private void UpdateVisibility()
    {
        if (_characterManager is null
            || _roomLobby is null
            || _profile is null
            || _mapRoot is null
            || _isEliminatedResolver is null)
        {
            return;
        }

        List<CharacterController> characters = GetActiveCharacters();
        List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        IReadOnlyList<Vector2> occluderVertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        PhysicsDirectSpaceState2D spaceState = _mapRoot.GetWorld2D().DirectSpaceState;
        UpdateRemoteVisibility(
            characters,
            participants,
            connectedPeerIds,
            spaceState,
            occluderVertices);
        UpdateHostLocalVisibility(
            characters,
            participants,
            spaceState,
            occluderVertices);
    }

    private List<CharacterController> GetActiveCharacters()
    {
        if (_characterManager is null)
        {
            return new List<CharacterController>();
        }

        return _characterManager.Characters
            .Where(player => GodotObject.IsInstanceValid(player) && player.IsInsideTree())
            .ToList();
    }

    private void UpdateRemoteVisibility(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> connectedPeerIds,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices)
    {
        int hostPeerId = Multiplayer.GetUniqueId();
        HashSet<int> currentRecipientPeerIds = participants
            .Where(participant => participant.IsConnected
                && participant.PeerId > NoPeerId
                && participant.PeerId != hostPeerId
                && connectedPeerIds.Contains(participant.PeerId))
            .Select(participant => participant.PeerId)
            .ToHashSet();

        foreach (int stalePeerId in _knownRecipientPeerIds.Except(currentRecipientPeerIds))
        {
            if (connectedPeerIds.Contains(stalePeerId))
            {
                SetPeerVisibility(characters, stalePeerId, false);
            }
        }

        _knownRecipientPeerIds.Clear();
        _knownRecipientPeerIds.UnionWith(currentRecipientPeerIds);

        foreach (RoomParticipant recipient in participants)
        {
            if (currentRecipientPeerIds.Contains(recipient.PeerId))
            {
                ApplyRecipientVisibility(
                    recipient,
                    recipient.PeerId,
                    characters,
                    participants,
                    spaceState,
                    occluderVertices,
                    isHostLocalView: false);
            }
        }
    }

    private void UpdateHostLocalVisibility(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices)
    {
        int hostPeerId = Multiplayer.GetUniqueId();
        RoomParticipant? host = participants.FirstOrDefault(participant =>
            participant.PeerId == hostPeerId && participant.IsConnected);

        if (host is null)
        {
            SetLocalVisibility(characters, visible: true);
            return;
        }

        ApplyRecipientVisibility(
            host,
            hostPeerId,
            characters,
            participants,
            spaceState,
            occluderVertices,
            isHostLocalView: true);
    }

    private void ApplyRecipientVisibility(
        RoomParticipant recipient,
        int recipientPeerId,
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        bool isHostLocalView)
    {
        CharacterController? observer = ResolveObserver(recipient, participants);
        int observerTeam = observer?.TeamId
            ?? (recipient.Role == RoomRoles.Player ? recipient.Team : NoTeamId);

        foreach (CharacterController character in characters)
        {
            bool visible = IsCharacterVisibleOptimized(
                recipientPeerId,
                observerTeam,
                observer,
                character,
                spaceState,
                occluderVertices);
            if (isHostLocalView)
            {
                character.SetLocalCharacterVisible(visible);
            }
            else
            {
                character.SetReplicationVisibility(recipientPeerId, visible);
            }
        }
    }

    private static bool IsCharacterVisible(
        int recipientPeerId,
        int observerTeam,
        CharacterController character,
        VisionFrame? frame)
    {
        if (character.ControlBinding.OwnerPeerId == recipientPeerId)
        {
            return true;
        }

        if (observerTeam != NoTeamId && character.TeamId == observerTeam)
        {
            return true;
        }

        return frame?.IntersectsWorldCircle(
            character.GlobalPosition,
            character.VisibilityBoundsRadius) == true;
    }

    private bool IsCharacterVisibleOptimized(
        int recipientPeerId,
        int observerTeam,
        CharacterController? observer,
        CharacterController character,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices)
    {
        if (character.ControlBinding.OwnerPeerId == recipientPeerId)
        {
            return true;
        }

        if (observerTeam != NoTeamId && character.TeamId == observerTeam)
        {
            return true;
        }

        if (observer is null || _profile is null)
        {
            return false;
        }

        return VisibilityPolygonCalculator.IsWorldCircleVisible(
            spaceState,
            observer.Aim.GetOrigin(),
            observer.Aim.GetDirection(),
            _profile.VisionRadius,
            _profile.FieldOfViewDegrees,
            _profile.RayCount,
            _profile.OccluderCollisionMask,
            occluderVertices,
            observer,
            character.GlobalPosition,
            character.VisibilityBoundsRadius);
    }

    private CharacterController? ResolveObserver(
        RoomParticipant recipient,
        IReadOnlyList<RoomParticipant> participants)
    {
        if (_characterManager is null || _isEliminatedResolver is null)
        {
            return null;
        }

        bool eliminatedPlayer = recipient.Role == RoomRoles.Player
            && _isEliminatedResolver(recipient.PeerId);
        if (recipient.Role == RoomRoles.Player && !eliminatedPlayer)
        {
            return _characterManager.ResolveCharacter(recipient.PeerId);
        }

        if (recipient.Role != RoomRoles.Spectator && !eliminatedPlayer)
        {
            return null;
        }

        if (_spectatorTargetsByPeerId.TryGetValue(recipient.PeerId, out int selectedPeerId)
            && IsAllowedTarget(recipient, selectedPeerId, participants))
        {
            return _characterManager.ResolveCharacter(selectedPeerId);
        }

        _spectatorTargetsByPeerId.Remove(recipient.PeerId);
        int defaultTargetPeerId = FindDefaultTarget(recipient, participants);
        if (defaultTargetPeerId <= NoPeerId)
        {
            return null;
        }

        _spectatorTargetsByPeerId[recipient.PeerId] = defaultTargetPeerId;
        return _characterManager.ResolveCharacter(defaultTargetPeerId);
    }

    private int FindDefaultTarget(
        RoomParticipant recipient,
        IReadOnlyList<RoomParticipant> participants)
    {
        foreach (RoomParticipant candidate in participants.OrderBy(item => item.PeerId))
        {
            if (IsAllowedTarget(recipient, candidate.PeerId, participants))
            {
                return candidate.PeerId;
            }
        }

        return NoPeerId;
    }

    private bool IsAllowedTarget(
        RoomParticipant recipient,
        int targetPeerId,
        IReadOnlyList<RoomParticipant> participants)
    {
        if (_characterManager is null || targetPeerId <= NoPeerId)
        {
            return false;
        }

        RoomParticipant? target = participants.FirstOrDefault(item => item.PeerId == targetPeerId);
        if (target is null
            || target.Role != RoomRoles.Player
            || !target.IsConnected
            || _characterManager.ResolveCharacter(targetPeerId) is null)
        {
            return false;
        }

        if (recipient.Role == RoomRoles.Spectator)
        {
            return true;
        }

        return recipient.Role == RoomRoles.Player
            && targetPeerId != recipient.PeerId
            && target.Team == recipient.Team;
    }

    private VisionFrame? GetOrCalculateFrame(
        Dictionary<CharacterController, VisionFrame?> framesByObserver,
        PhysicsDirectSpaceState2D spaceState,
        CharacterController observer,
        IReadOnlyList<Vector2> occluderVertices)
    {
        if (framesByObserver.TryGetValue(observer, out VisionFrame? frame))
        {
            return frame;
        }

        frame = CalculateFrame(spaceState, observer, occluderVertices);
        framesByObserver.Add(observer, frame);
        return frame;
    }

    private VisionFrame? CalculateFrame(
        PhysicsDirectSpaceState2D spaceState,
        CharacterController observer,
        IReadOnlyList<Vector2> occluderVertices)
    {
        if (_profile is null)
        {
            return null;
        }

        Vector2 origin = observer.Aim.GetOrigin();
        Vector2 facing = observer.Aim.GetDirection();
        Vector2[] polygon = VisibilityPolygonCalculator.Calculate(
            spaceState,
            origin,
            facing,
            _profile.VisionRadius,
            _profile.FieldOfViewDegrees,
            _profile.RayCount,
            _profile.OccluderCollisionMask,
            occluderVertices,
            observer);

        return polygon.Length >= 3
            ? new VisionFrame(origin, facing, polygon)
            : null;
    }

    private static void SetPeerVisibility(
        IReadOnlyList<CharacterController> characters,
        int peerId,
        bool visible)
    {
        foreach (CharacterController character in characters)
        {
            character.SetReplicationVisibility(peerId, visible);
        }
    }

    private void HideKnownRecipients()
    {
        if (_characterManager is null
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer())
        {
            return;
        }

        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        List<CharacterController> characters = GetActiveCharacters();
        foreach (int peerId in _knownRecipientPeerIds)
        {
            if (connectedPeerIds.Contains(peerId))
            {
                SetPeerVisibility(characters, peerId, false);
            }
        }
    }

    private void ResetHostLocalVisibility()
    {
        if (_characterManager is null)
        {
            return;
        }

        SetLocalVisibility(GetActiveCharacters(), visible: true);
    }

    private static void SetLocalVisibility(
        IReadOnlyList<CharacterController> characters,
        bool visible)
    {
        foreach (CharacterController character in characters)
        {
            character.SetLocalCharacterVisible(visible);
        }
    }
}
