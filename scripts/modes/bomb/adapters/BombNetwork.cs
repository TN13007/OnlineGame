using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Network boundary for Bomb input and presentation snapshots.
/// Clients send only held/released intent; Host resolves Player identity and all world facts.
/// </summary>
public partial class BombNetwork : Node
{
    private const int ServerPeerId = 1;
    private const ulong MinimumInteractPacketIntervalMilliseconds = 15;

    private MatchAvatarManager? _avatarManager;
    private MatchController? _matchController;
    private BombModeController? _bombModeController;
    private bool _sessionActive;
    private bool _matchActive;
    private int _matchEpoch;
    private int _lastReceivedMatchEpoch;
    private int _lastReceivedRoundIndex;
    private readonly Dictionary<int, ulong> _lastInteractPacketTicks = new();

    public void Initialize(
        MatchAvatarManager avatarManager,
        MatchController matchController,
        BombModeController bombModeController)
    {
        _avatarManager = avatarManager ?? throw new ArgumentNullException(nameof(avatarManager));
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _bombModeController = bombModeController ?? throw new ArgumentNullException(nameof(bombModeController));
    }

    public void SetSessionActive(bool active)
    {
        _sessionActive = active;
        if (!active)
        {
            ResetSession();
        }
    }

    public void SetMatchActive(bool active)
    {
        _matchActive = active;
        _lastReceivedMatchEpoch = 0;
        _lastReceivedRoundIndex = 0;
        _lastInteractPacketTicks.Clear();

        if (active && IsServer())
        {
            _matchEpoch++;
            if (_matchEpoch <= 0)
            {
                _matchEpoch = 1;
            }
        }
    }

    public void SubmitInteractState(PlayerController player, bool isHoldingInteract)
    {
        if (!_sessionActive
            || !_matchActive
            || !Multiplayer.HasMultiplayerPeer()
            || !GodotObject.IsInstanceValid(player)
            || !player.ControlBinding.IsLocalOwner
            || !player.ControlBinding.IsOwnerConnected
            || (isHoldingInteract && !player.IsAlive))
        {
            return;
        }

        int peerId = player.ControlBinding.OwnerPeerId;
        if (Multiplayer.IsServer())
        {
            ProcessInteractState(
                peerId,
                _matchEpoch,
                _bombModeController?.CurrentRoundIndex ?? 0,
                isHoldingInteract);
            return;
        }

        RpcId(
            ServerPeerId,
            MethodName.ReceiveInteractStateRequest,
            _lastReceivedMatchEpoch,
            _lastReceivedRoundIndex,
            isHoldingInteract);
    }

    public void SubmitEquipmentSlot(PlayerController player, int slot)
    {
        if (!CanSubmitPlayerIntent(player)) return;
        int peerId = player.ControlBinding.OwnerPeerId;
        if (Multiplayer.IsServer())
        {
            ProcessEquipmentSlot(peerId, _matchEpoch, _bombModeController?.CurrentRoundIndex ?? 0, slot);
            return;
        }
        RpcId(ServerPeerId, MethodName.ReceiveEquipmentSlotRequest, _lastReceivedMatchEpoch, _lastReceivedRoundIndex, slot);
    }

    public void SubmitDropBomb(PlayerController player)
    {
        if (!CanSubmitPlayerIntent(player)) return;
        int peerId = player.ControlBinding.OwnerPeerId;
        if (Multiplayer.IsServer())
        {
            ProcessDropBomb(peerId, _matchEpoch, _bombModeController?.CurrentRoundIndex ?? 0);
            return;
        }
        RpcId(ServerPeerId, MethodName.ReceiveDropBombRequest, _lastReceivedMatchEpoch, _lastReceivedRoundIndex);
    }

    public void ForgetPeer(int peerId)
    {
        _lastInteractPacketTicks.Remove(peerId);
    }

    public void BroadcastCurrentSnapshot()
    {
        if (!_sessionActive || !_matchActive || !IsServer() || _bombModeController is null)
        {
            return;
        }

        BroadcastSnapshot(_bombModeController.CreateSnapshot());
    }

    public void BroadcastSnapshot(BombModeSnapshot snapshot)
    {
        if (!_sessionActive || !_matchActive || !IsServer() || snapshot is null)
        {
            return;
        }

        Rpc(
            MethodName.ReceiveBombSnapshot,
            _matchEpoch,
            snapshot.RoundIndex,
            (int)snapshot.Phase,
            snapshot.BombPosition,
            snapshot.CarrierPeerId,
            snapshot.InteractorPeerId,
            snapshot.PlantProgressSeconds,
            snapshot.DefuseProgressSeconds,
            snapshot.FuseRemainingSeconds,
            snapshot.RoundRemainingSeconds);
    }

    public void ResetSession()
    {
        _sessionActive = false;
        _matchActive = false;
        // Keep the Host epoch monotonic across reconnects and Match restarts so a delayed
        // snapshot from an earlier Match can never look current again.
        _lastReceivedMatchEpoch = 0;
        _lastReceivedRoundIndex = 0;
        _lastInteractPacketTicks.Clear();
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void ReceiveInteractStateRequest(
        int matchEpoch,
        int roundIndex,
        bool isHoldingInteract)
    {
        if (!_sessionActive || !_matchActive || !IsServer())
        {
            return;
        }

        int senderPeerId = (int)Multiplayer.GetRemoteSenderId();
        ProcessInteractState(senderPeerId, matchEpoch, roundIndex, isHoldingInteract);
    }

    private void ProcessInteractState(
        int senderPeerId,
        int matchEpoch,
        int roundIndex,
        bool isHoldingInteract)
    {
        if (!_sessionActive
            || !_matchActive
            || !IsServer()
            || senderPeerId <= 0
            || _avatarManager is null
            || _matchController is null
            || _bombModeController is null
            || matchEpoch != _matchEpoch
            || roundIndex <= 0
            || roundIndex != _bombModeController.CurrentRoundIndex
            || !_matchController.TryGetMatchPlayerId(senderPeerId, out int matchPlayerId))
        {
            return;
        }

        // Always accept release. Rate limiting a release can leave an Interact state held
        // until heartbeat expiry, especially when a key is tapped quickly.
        if (!isHoldingInteract)
        {
            _bombModeController.SetInteractionHeld(matchPlayerId, false);
            _lastInteractPacketTicks.Remove(senderPeerId);
            return;
        }

        if (_avatarManager.ResolvePlayer(senderPeerId) is not PlayerController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsOwnerConnected
            || !player.IsAlive)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        if (_lastInteractPacketTicks.TryGetValue(senderPeerId, out ulong previous)
            && now >= previous
            && now - previous < MinimumInteractPacketIntervalMilliseconds)
        {
            return;
        }

        _lastInteractPacketTicks[senderPeerId] = now;
        _bombModeController.SetInteractionHeld(matchPlayerId, true);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveEquipmentSlotRequest(int matchEpoch, int roundIndex, int slot)
    {
        if (!_sessionActive || !_matchActive || !IsServer()) return;
        ProcessEquipmentSlot((int)Multiplayer.GetRemoteSenderId(), matchEpoch, roundIndex, slot);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveDropBombRequest(int matchEpoch, int roundIndex)
    {
        if (!_sessionActive || !_matchActive || !IsServer()) return;
        ProcessDropBomb((int)Multiplayer.GetRemoteSenderId(), matchEpoch, roundIndex);
    }

    private void ProcessEquipmentSlot(int senderPeerId, int matchEpoch, int roundIndex, int slot)
    {
        if (!IsCurrentPlayerRequest(senderPeerId, matchEpoch, roundIndex, out int matchPlayerId)) return;
        if (_avatarManager!.ResolvePlayer(senderPeerId) is not PlayerController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsOwnerConnected || !player.IsAlive) return;
        _bombModeController!.TrySelectEquipmentSlot(matchPlayerId, slot);
    }

    private void ProcessDropBomb(int senderPeerId, int matchEpoch, int roundIndex)
    {
        if (!IsCurrentPlayerRequest(senderPeerId, matchEpoch, roundIndex, out int matchPlayerId)) return;
        if (_avatarManager!.ResolvePlayer(senderPeerId) is not PlayerController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsOwnerConnected || !player.IsAlive) return;
        _bombModeController!.TryDropBomb(matchPlayerId);
    }

    private bool IsCurrentPlayerRequest(int senderPeerId, int matchEpoch, int roundIndex, out int matchPlayerId)
    {
        matchPlayerId = 0;
        return _sessionActive && _matchActive && IsServer() && senderPeerId > 0
            && _avatarManager is not null && _matchController is not null && _bombModeController is not null
            && matchEpoch == _matchEpoch && roundIndex > 0
            && roundIndex == _bombModeController.CurrentRoundIndex
            && _matchController.TryGetMatchPlayerId(senderPeerId, out matchPlayerId);
    }

    private bool CanSubmitPlayerIntent(PlayerController player)
    {
        return _sessionActive && _matchActive && Multiplayer.HasMultiplayerPeer()
            && GodotObject.IsInstanceValid(player) && player.ControlBinding.IsLocalOwner
            && player.ControlBinding.IsOwnerConnected && player.IsAlive;
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveBombSnapshot(
        int matchEpoch,
        int roundIndex,
        int phaseValue,
        Vector2 bombPosition,
        int carrierPeerId,
        int interactorPeerId,
        float plantProgressSeconds,
        float defuseProgressSeconds,
        float fuseRemainingSeconds,
        float roundRemainingSeconds)
    {
        if (!_sessionActive
            || !_matchActive
            || _bombModeController is null
            || matchEpoch <= 0
            || roundIndex < 0
            || !Enum.IsDefined(typeof(BombObjectivePhase), phaseValue)
            || !float.IsFinite(bombPosition.X)
            || !float.IsFinite(bombPosition.Y)
            || !float.IsFinite(plantProgressSeconds)
            || !float.IsFinite(defuseProgressSeconds)
            || !float.IsFinite(fuseRemainingSeconds)
            || !float.IsFinite(roundRemainingSeconds))
        {
            return;
        }

        if (matchEpoch < _lastReceivedMatchEpoch)
        {
            return;
        }

        if (matchEpoch > _lastReceivedMatchEpoch)
        {
            _lastReceivedMatchEpoch = matchEpoch;
            _lastReceivedRoundIndex = 0;
        }

        if (roundIndex < _lastReceivedRoundIndex)
        {
            return;
        }

        _lastReceivedRoundIndex = roundIndex;
        _bombModeController.ApplyReplicatedSnapshot(new BombModeSnapshot(
            roundIndex,
            (BombObjectivePhase)phaseValue,
            bombPosition,
            carrierPeerId,
            interactorPeerId,
            plantProgressSeconds,
            defuseProgressSeconds,
            fuseRemainingSeconds,
            roundRemainingSeconds));
    }

    private bool IsServer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    }
}
