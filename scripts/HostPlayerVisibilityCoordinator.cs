using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Host-owned network policy that filters Player spawn/transform replication per recipient.
/// It reuses map Vision geometry and the existing Player synchronizers; it owns no Avatars.
/// </summary>
public partial class HostPlayerVisibilityCoordinator : Node
{
    private const double UpdateIntervalSeconds = 0.1;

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
            error = "Host visibility requires an Avatar manager, map root, valid profile and elimination resolver.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            return false;
        }

        if (!_occluderSource.Initialize(mapRoot, out error))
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
            HideKnownRecipients();
        }
    }

    /// <summary>
    /// Applies a target already validated by Main against Room membership and spectator rules.
    /// A zero target clears an explicit selection; the coordinator may then use the safe default.
    /// </summary>
    public void SetSpectatorTarget(int observerPeerId, int targetPeerId)
    {
        if (!_initialized || observerPeerId <= 0)
        {
            return;
        }

        if (targetPeerId <= 0)
        {
            _spectatorTargetsByPeerId.Remove(observerPeerId);
            return;
        }

        _spectatorTargetsByPeerId[observerPeerId] = targetPeerId;
    }

    public void RemovePeer(int peerId)
    {
        if (peerId <= 0)
        {
            return;
        }

        _spectatorTargetsByPeerId.Remove(peerId);
        bool peerIsConnected = Multiplayer.HasMultiplayerPeer()
            && Multiplayer.IsServer()
            && Multiplayer.GetPeers().Contains(peerId);
        if (peerIsConnected && _avatarManager is not null)
        {
            foreach (PlayerController avatar in _avatarManager.Avatars)
            {
                if (GodotObject.IsInstanceValid(avatar) && avatar.IsInsideTree())
                {
                    SetVisibility(avatar, peerId, false);
                }
            }
        }

        foreach (int observerPeerId in _spectatorTargetsByPeerId
            .Where(entry => entry.Value == peerId)
            .Select(entry => entry.Key)
            .ToArray())
        {
            _spectatorTargetsByPeerId.Remove(observerPeerId);
        }

        _knownRecipientPeerIds.Remove(peerId);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_initialized || !_matchActive || !Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer())
        {
            return;
        }

        _elapsed += delta;
        if (_elapsed < UpdateIntervalSeconds)
        {
            return;
        }

        _elapsed %= UpdateIntervalSeconds;
        UpdateVisibility();
    }

    public void Clear()
    {
        _matchActive = false;
        HideKnownRecipients();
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
        if (_avatarManager is null || _roomLobby is null || _profile is null || _mapRoot is null || _isEliminatedResolver is null)
        {
            return;
        }

        List<PlayerController> avatars = _avatarManager.Avatars
            .Where(player => GodotObject.IsInstanceValid(player) && player.IsInsideTree())
            .ToList();
        List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
        int hostPeerId = Multiplayer.GetUniqueId();
        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        HashSet<int> currentRecipientPeerIds = participants
            .Where(participant => participant.IsConnected
                && participant.PeerId > 0
                && participant.PeerId != hostPeerId
                && connectedPeerIds.Contains(participant.PeerId))
            .Select(participant => participant.PeerId)
            .ToHashSet();

        foreach (int stalePeerId in _knownRecipientPeerIds.Except(currentRecipientPeerIds).ToArray())
        {
            if (Multiplayer.GetPeers().Contains(stalePeerId))
            {
                SetVisibilityForPeer(avatars, stalePeerId, false);
            }
        }

        _knownRecipientPeerIds.Clear();
        _knownRecipientPeerIds.UnionWith(currentRecipientPeerIds);

        IReadOnlyList<Vector2> occluderVertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        PhysicsDirectSpaceState2D spaceState = _mapRoot.GetWorld2D().DirectSpaceState;

        foreach (RoomParticipant recipient in participants)
        {
            if (!recipient.IsConnected
                || recipient.PeerId <= 0
                || recipient.PeerId == hostPeerId
                || !connectedPeerIds.Contains(recipient.PeerId))
            {
                continue;
            }

            PlayerController? observer = ResolveObserver(recipient, participants);
            int observerTeam = observer?.TeamId
                ?? (recipient.Role == RoomRoles.Player ? recipient.Team : -1);
            VisionFrame? frame = observer is null
                ? null
                : CalculateFrame(spaceState, observer, occluderVertices);

            foreach (PlayerController avatar in avatars)
            {
                int ownerPeerId = avatar.ControlBinding.OwnerPeerId;
                bool visible = ownerPeerId == recipient.PeerId
                    || (observerTeam >= 0 && avatar.TeamId == observerTeam)
                    || (frame?.ContainsWorldPoint(avatar.GlobalPosition) == true);

                SetVisibility(avatar, recipient.PeerId, visible);
            }
        }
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

        int targetPeerId = 0;
        if (_spectatorTargetsByPeerId.TryGetValue(recipient.PeerId, out int selectedPeerId)
            && IsAllowedTarget(recipient, selectedPeerId, participants))
        {
            targetPeerId = selectedPeerId;
        }
        else
        {
            _spectatorTargetsByPeerId.Remove(recipient.PeerId);
            targetPeerId = FindDefaultTarget(recipient, participants);
            if (targetPeerId > 0)
            {
                _spectatorTargetsByPeerId[recipient.PeerId] = targetPeerId;
            }
        }

        return targetPeerId > 0 ? _avatarManager.ResolvePlayer(targetPeerId) : null;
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

        return 0;
    }

    private bool IsAllowedTarget(
        RoomParticipant recipient,
        int targetPeerId,
        IReadOnlyList<RoomParticipant> participants)
    {
        if (_avatarManager is null || targetPeerId <= 0)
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

        return polygon.Length >= 4
            ? new VisionFrame(origin, facing, polygon)
            : null;
    }

    private static void SetVisibilityForPeer(
        IReadOnlyList<PlayerController> avatars,
        int peerId,
        bool visible)
    {
        foreach (PlayerController avatar in avatars)
        {
            SetVisibility(avatar, peerId, visible);
        }
    }

    private static void SetVisibility(PlayerController avatar, int peerId, bool visible)
    {
        MultiplayerSynchronizer? synchronizer =
            avatar.GetNodeOrNull<MultiplayerSynchronizer>("MultiplayerSynchronizer");
        if (synchronizer is null || !GodotObject.IsInstanceValid(synchronizer))
        {
            return;
        }

        if (synchronizer.GetVisibilityFor(peerId) != visible)
        {
            synchronizer.SetVisibilityFor(peerId, visible);
        }
    }

    private void HideKnownRecipients()
    {
        if (_avatarManager is null)
        {
            return;
        }

        if (!Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer())
        {
            return;
        }

        List<PlayerController> avatars = _avatarManager.Avatars
            .Where(player => GodotObject.IsInstanceValid(player) && player.IsInsideTree())
            .ToList();
        HashSet<int> connectedPeerIds = Multiplayer.GetPeers().ToHashSet();
        foreach (int peerId in _knownRecipientPeerIds)
        {
            if (connectedPeerIds.Contains(peerId))
            {
                SetVisibilityForPeer(avatars, peerId, false);
            }
        }
    }
}
