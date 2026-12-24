using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Coordinates Host-authoritative Player visibility for remote peers and the local Host view.
/// Map geometry and Player ownership remain with their existing systems.
/// </summary>
public partial class HostPlayerVisibilityCoordinator : Node
{
    private const int NoPeerId = 0;
    private const int NoTeamId = -1;

    [Export(PropertyHint.Range, "0.02, 1.0, 0.01")]
    public double RefreshIntervalSeconds { get; set; } = 0.1;

    private readonly VisionOccluderSource _occluderSource = new();
    private readonly Dictionary<int, int> _spectatorTargetsByPeerId = new();
    private readonly HashSet<int> _knownRecipientPeerIds = new();

    private MatchAvatarManager? _avatarManager;
    private RoomLobby? _roomLobby;
    private VisionProfile? _profile;
    private Node2D? _mapRoot;
    private Func<int, bool>? _isEliminatedResolver;
    private bool _initialized;
    private bool _matchActive;
    private double _elapsed;

    public bool Initialize(
        MatchAvatarManager avatarManager,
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

        if (avatarManager is null
            || roomLobby is null
            || mapRoot is null
            || profile is null
            || isEliminatedResolver is null
            || !GodotObject.IsInstanceValid(mapRoot)
            || !mapRoot.IsInsideTree())
        {
            error = "Host visibility requires an Avatar manager, Room lobby, map root, valid profile and elimination resolver.";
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

        _avatarManager = avatarManager;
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
            foreach (PlayerController avatar in GetActiveAvatars())
            {
                avatar.SetReplicationVisibility(peerId, false);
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

    public void Clear()
    {
        ResetHostLocalVisibility();
        HideKnownRecipients();

        _matchActive = false;
        _spectatorTargetsByPeerId.Clear();
        _knownRecipientPeerIds.Clear();
        _occluderSource.Clear();
        _avatarManager = null;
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
        if (_avatarManager is null
            || _roomLobby is null
            || _profile is null
            || _mapRoot is null
            || _isEliminatedResolver is null)
        {
            return;
        }

        List<PlayerController> avatars = GetActiveAvatars();
        List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        IReadOnlyList<Vector2> occluderVertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        PhysicsDirectSpaceState2D spaceState = _mapRoot.GetWorld2D().DirectSpaceState;
        Dictionary<PlayerController, VisionFrame?> framesByObserver = new(
            ReferenceEqualityComparer.Instance);

        UpdateRemoteVisibility(
            avatars,
            participants,
            connectedPeerIds,
            spaceState,
            occluderVertices,
            framesByObserver);
        UpdateHostLocalVisibility(
            avatars,
            participants,
            spaceState,
            occluderVertices,
            framesByObserver);
    }

    private List<PlayerController> GetActiveAvatars()
    {
        if (_avatarManager is null)
        {
            return new List<PlayerController>();
        }

        return _avatarManager.Avatars
            .Where(player => GodotObject.IsInstanceValid(player) && player.IsInsideTree())
            .ToList();
    }

    private void UpdateRemoteVisibility(
        IReadOnlyList<PlayerController> avatars,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> connectedPeerIds,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        Dictionary<PlayerController, VisionFrame?> framesByObserver)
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
                SetPeerVisibility(avatars, stalePeerId, false);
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
                    avatars,
                    participants,
                    spaceState,
                    occluderVertices,
                    framesByObserver,
                    isHostLocalView: false);
            }
        }
    }

    private void UpdateHostLocalVisibility(
        IReadOnlyList<PlayerController> avatars,
        IReadOnlyList<RoomParticipant> participants,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        Dictionary<PlayerController, VisionFrame?> framesByObserver)
    {
        int hostPeerId = Multiplayer.GetUniqueId();
        RoomParticipant? host = participants.FirstOrDefault(participant =>
            participant.PeerId == hostPeerId && participant.IsConnected);

        if (host is null)
        {
            SetLocalVisibility(avatars, visible: true);
            return;
        }

        ApplyRecipientVisibility(
            host,
            hostPeerId,
            avatars,
            participants,
            spaceState,
            occluderVertices,
            framesByObserver,
            isHostLocalView: true);
    }

    private void ApplyRecipientVisibility(
        RoomParticipant recipient,
        int recipientPeerId,
        IReadOnlyList<PlayerController> avatars,
        IReadOnlyList<RoomParticipant> participants,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        Dictionary<PlayerController, VisionFrame?> framesByObserver,
        bool isHostLocalView)
    {
        PlayerController? observer = ResolveObserver(recipient, participants);
        int observerTeam = observer?.TeamId
            ?? (recipient.Role == RoomRoles.Player ? recipient.Team : NoTeamId);

        foreach (PlayerController avatar in avatars)
        {
            bool visible = IsAvatarVisibleOptimized(
                recipientPeerId,
                observerTeam,
                observer,
                avatar,
                spaceState,
                occluderVertices);
            if (isHostLocalView)
            {
                avatar.SetLocalPresentationVisible(visible);
            }
            else
            {
                avatar.SetReplicationVisibility(recipientPeerId, visible);
            }
        }
    }

    private static bool IsAvatarVisible(
        int recipientPeerId,
        int observerTeam,
        PlayerController avatar,
        VisionFrame? frame)
    {
        if (avatar.ControlBinding.OwnerPeerId == recipientPeerId)
        {
            return true;
        }

        if (observerTeam != NoTeamId && avatar.TeamId == observerTeam)
        {
            return true;
        }

        return frame?.IntersectsWorldCircle(
            avatar.GlobalPosition,
            avatar.VisibilityBoundsRadius) == true;
    }

    private bool IsAvatarVisibleOptimized(
        int recipientPeerId,
        int observerTeam,
        PlayerController? observer,
        PlayerController avatar,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices)
    {
        if (avatar.ControlBinding.OwnerPeerId == recipientPeerId)
        {
            return true;
        }

        if (observerTeam != NoTeamId && avatar.TeamId == observerTeam)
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
            avatar.GlobalPosition,
            avatar.VisibilityBoundsRadius);
    }

    private PlayerController? ResolveObserver(
        RoomParticipant recipient,
        IReadOnlyList<RoomParticipant> participants)
    {
        if (_avatarManager is null || _isEliminatedResolver is null)
        {
            return null;
        }

        bool eliminatedPlayer = recipient.Role == RoomRoles.Player
            && _isEliminatedResolver(recipient.PeerId);
        if (recipient.Role == RoomRoles.Player && !eliminatedPlayer)
        {
            return _avatarManager.ResolvePlayer(recipient.PeerId);
        }

        if (recipient.Role != RoomRoles.Spectator && !eliminatedPlayer)
        {
            return null;
        }

        if (_spectatorTargetsByPeerId.TryGetValue(recipient.PeerId, out int selectedPeerId)
            && IsAllowedTarget(recipient, selectedPeerId, participants))
        {
            return _avatarManager.ResolvePlayer(selectedPeerId);
        }

        _spectatorTargetsByPeerId.Remove(recipient.PeerId);
        int defaultTargetPeerId = FindDefaultTarget(recipient, participants);
        if (defaultTargetPeerId <= NoPeerId)
        {
            return null;
        }

        _spectatorTargetsByPeerId[recipient.PeerId] = defaultTargetPeerId;
        return _avatarManager.ResolvePlayer(defaultTargetPeerId);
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
        if (_avatarManager is null || targetPeerId <= NoPeerId)
        {
            return false;
        }

        RoomParticipant? target = participants.FirstOrDefault(item => item.PeerId == targetPeerId);
        if (target is null
            || target.Role != RoomRoles.Player
            || !target.IsConnected
            || _avatarManager.ResolvePlayer(targetPeerId) is null)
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
        Dictionary<PlayerController, VisionFrame?> framesByObserver,
        PhysicsDirectSpaceState2D spaceState,
        PlayerController observer,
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
        PlayerController observer,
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
        IReadOnlyList<PlayerController> avatars,
        int peerId,
        bool visible)
    {
        foreach (PlayerController avatar in avatars)
        {
            avatar.SetReplicationVisibility(peerId, visible);
        }
    }

    private void HideKnownRecipients()
    {
        if (_avatarManager is null
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer())
        {
            return;
        }

        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        List<PlayerController> avatars = GetActiveAvatars();
        foreach (int peerId in _knownRecipientPeerIds)
        {
            if (connectedPeerIds.Contains(peerId))
            {
                SetPeerVisibility(avatars, peerId, false);
            }
        }
    }

    private void ResetHostLocalVisibility()
    {
        if (_avatarManager is null)
        {
            return;
        }

        SetLocalVisibility(GetActiveAvatars(), visible: true);
    }

    private static void SetLocalVisibility(
        IReadOnlyList<PlayerController> avatars,
        bool visible)
    {
        foreach (PlayerController avatar in avatars)
        {
            avatar.SetLocalPresentationVisible(visible);
        }
    }
}
