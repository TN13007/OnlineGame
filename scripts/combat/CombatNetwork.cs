using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns the combat RPC boundary; gameplay state remains on the authoritative Player and weapon.
/// </summary>
public partial class CombatNetwork : Node
{
    private const double MinimumRequestIntervalSeconds = 0.05;
    private Func<int, CharacterController?>? _resolveCharacter;
    private Func<CharacterController, int?>? _resolveMatchPlayerId;
    private bool _sessionActive;
    private readonly Dictionary<int, long> _lastShotIds = new();
    private readonly Dictionary<int, long> _lastMeleeAttackIds = new();
    private readonly Dictionary<int, double> _lastRequestTimes = new();


    public void Initialize(
        Func<int, CharacterController?> resolvePlayer,
        Func<CharacterController, int?> resolveMatchPlayerId)
    {
        _resolveCharacter = resolvePlayer ?? throw new ArgumentNullException(nameof(resolvePlayer));
        _resolveMatchPlayerId = resolveMatchPlayerId ?? throw new ArgumentNullException(nameof(resolveMatchPlayerId));
    }

    public bool IsSessionActive => _sessionActive;

    /// <summary>
    /// Returns the synchronous authoritative result on Host. Client calls return null
    /// after submitting the request; their result arrives through ReceiveShotResult.
    /// </summary>
    public ShotResult? SubmitShot(CharacterController player, long shotId, float aimRotation)
    {
        if (!_sessionActive
            || _resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !player.ControlBinding.IsLocalOwner
            || !player.ControlBinding.IsOwnerConnected
            || !player.IsAlive
            || shotId <= 0
            || !float.IsFinite(aimRotation))
        {
            return null;
        }

        if (Multiplayer.IsServer())
        {
            return ProcessShot(player.ControlBinding.OwnerPeerId, shotId, aimRotation);
        }

        RpcId(1, MethodName.SubmitShotRequest, shotId, aimRotation);
        return null;
    }

    /// <summary>
    /// Submits a selected melee attack. A Client sends only its sequence and aim;
    /// the Host resolves the selected runtime, target, reach, blockers and damage.
    /// </summary>
    public MeleeAttackResult? SubmitMeleeAttack(CharacterController player, long attackId, float aimRotation)
    {
        if (!_sessionActive
            || _resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !player.IsLocalOwner
            || !player.IsAlive
            || attackId <= 0
            || !float.IsFinite(aimRotation))
        {
            return null;
        }

        if (Multiplayer.IsServer())
        {
            return ProcessMeleeAttack(player.OwnerPeerId, attackId, aimRotation);
        }

        RpcId(1, MethodName.SubmitMeleeAttackRequest, attackId, aimRotation);
        return null;
    }

    public void SetSessionActive(bool active)
    {
        _sessionActive = active;
    }

    public void ForgetPlayer(int peerId)
    {
        _lastShotIds.Remove(peerId);
        _lastMeleeAttackIds.Remove(peerId);
        _lastRequestTimes.Remove(peerId);
    }

    public void ResetSession()
    {
        _sessionActive = false;
        _lastShotIds.Clear();
        _lastMeleeAttackIds.Clear();
        _lastRequestTimes.Clear();
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SubmitShotRequest(long shotId, float aimRotation)
    {
        if (!_sessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        ProcessShot(Multiplayer.GetRemoteSenderId(), shotId, aimRotation);
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SubmitMeleeAttackRequest(long attackId, float aimRotation)
    {
        if (!_sessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        ProcessMeleeAttack(Multiplayer.GetRemoteSenderId(), attackId, aimRotation);
    }

    private MeleeAttackResult? ProcessMeleeAttack(int senderPeerId, long attackId, float aimRotation)
    {
        if (!_sessionActive || _resolveCharacter is null || senderPeerId <= 0 || attackId <= 0)
        {
            return null;
        }

        if (_resolveCharacter(senderPeerId) is not CharacterController player)
        {
            return null;
        }

        if (_resolveMatchPlayerId?.Invoke(player) is not int attackerMatchPlayerId
            || attackerMatchPlayerId <= 0)
        {
            RejectMeleeAttack(senderPeerId, player, attackId);
            return null;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (_lastRequestTimes.TryGetValue(senderPeerId, out double previousRequest)
            && now - previousRequest < MinimumRequestIntervalSeconds)
        {
            RejectMeleeAttack(senderPeerId, player, attackId);
            return null;
        }

        _lastRequestTimes[senderPeerId] = now;

        if (!float.IsFinite(aimRotation)
            || aimRotation < -Mathf.Pi
            || aimRotation > Mathf.Pi
            || (_lastMeleeAttackIds.TryGetValue(senderPeerId, out long previousAttackId)
                && attackId <= previousAttackId))
        {
            RejectMeleeAttack(senderPeerId, player, attackId);
            return null;
        }

        _lastMeleeAttackIds[senderPeerId] = attackId;

        if (!player.IsOwnedAndConnectedBy(senderPeerId) || !player.IsAlive)
        {
            RejectMeleeAttack(senderPeerId, player, attackId);
            return null;
        }

        CharacterMeleeAttackResolution resolution = player.ResolveAuthoritativeMeleeAttack(
            aimRotation,
            attackerMatchPlayerId);
        MeleeAttackResult result = resolution.Result;
        if (!result.WasPerformed)
        {
            RejectMeleeAttack(senderPeerId, player, attackId);
            return result;
        }

        Rpc(
            MethodName.ReceiveMeleeAttackResult,
            senderPeerId,
            attackId,
            resolution.WeaponInstanceId,
            resolution.Origin,
            result.Hit,
            result.HitPosition,
            result.HitNormal,
            result.Direction);
        return result;
    }

    private void RejectMeleeAttack(int senderPeerId, CharacterController player, long attackId)
    {
        if (senderPeerId == Multiplayer.GetUniqueId())
        {
            player.RejectMeleeAttack(attackId);
            return;
        }

        RpcId(senderPeerId, MethodName.ReceiveMeleeAttackRejected, attackId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMeleeAttackResult(
        int attackerPeerId,
        long attackId,
        string weaponInstanceId,
        Vector2 origin,
        bool hit,
        Vector2 hitPosition,
        Vector2 hitNormal,
        Vector2 direction)
    {
        if (!_sessionActive || _resolveCharacter is null
            || _resolveCharacter(attackerPeerId) is not CharacterController player)
        {
            return;
        }

        MeleeAttackResult result = new(
            true,
            hit,
            false,
            hitPosition,
            hitNormal,
            direction);

        if (attackerPeerId == Multiplayer.GetUniqueId())
        {
            player.ConfirmMeleeAttack(attackId, result);
        }
        else
        {
            player.ShowRemoteMeleeAttack(weaponInstanceId, origin, result);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMeleeAttackRejected(long attackId)
    {
        if (!_sessionActive)
        {
            return;
        }

        CharacterController? player = _resolveCharacter?.Invoke(Multiplayer.GetUniqueId());
        player?.RejectMeleeAttack(attackId);
    }

    private ShotResult? ProcessShot(int senderPeerId, long shotId, float aimRotation)
    {
        if (!_sessionActive || _resolveCharacter is null || senderPeerId <= 0 || shotId <= 0)
        {
            return null;
        }

        if (_resolveCharacter(senderPeerId) is not CharacterController player)
        {
            return null;
        }

        if (_resolveMatchPlayerId?.Invoke(player) is not int shooterMatchPlayerId
            || shooterMatchPlayerId <= 0)
        {
            RejectShot(senderPeerId, player, shotId);
            return null;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (_lastRequestTimes.TryGetValue(senderPeerId, out double previousRequest)
            && now - previousRequest < MinimumRequestIntervalSeconds)
        {
            return null;
        }

        _lastRequestTimes[senderPeerId] = now;

        if (!float.IsFinite(aimRotation)
            || aimRotation < -Mathf.Pi
            || aimRotation > Mathf.Pi)
        {
            return null;
        }

        if (_lastShotIds.TryGetValue(senderPeerId, out long previousShotId)
            && shotId <= previousShotId)
        {
            return null;
        }

        _lastShotIds[senderPeerId] = shotId;

        if (player.ControlBinding.OwnerPeerId != senderPeerId || !player.IsAlive || !player.ControlBinding.IsOwnerConnected)
        {
            RejectShot(senderPeerId, player, shotId);
            return null;
        }

        string weaponInstanceId = player.Inventory.SelectedItemInstanceId;
        Vector2 origin = player.GetShotOrigin();
        ShotResult result = player.ResolveAuthoritativeShot(aimRotation, shooterMatchPlayerId);
        if (!result.WasFired)
        {
            RejectShot(senderPeerId, player, shotId);
            return result;
        }

        Rpc(
            MethodName.ReceiveShotResult,
            senderPeerId,
            shotId,
            weaponInstanceId,
            origin,
            result.Hit,
            result.HitPosition,
            result.HitNormal,
            result.Direction);
        return result;
    }

    private void RejectShot(int senderPeerId, CharacterController player, long shotId)
    {
        if (senderPeerId == Multiplayer.GetUniqueId())
        {
            player.RejectShot(shotId);
            return;
        }

        RpcId(senderPeerId, MethodName.ReceiveShotRejected, shotId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveShotResult(
        int shooterPeerId,
        long shotId,
        string weaponInstanceId,
        Vector2 origin,
        bool hit,
        Vector2 hitPosition,
        Vector2 hitNormal,
        Vector2 direction)
    {
        if (!_sessionActive || _resolveCharacter is null
            || _resolveCharacter(shooterPeerId) is not CharacterController player)
        {
            return;
        }

        ShotResult result = new(
            true,
            hit,
            false,
            hitPosition,
            hitNormal,
            direction);

        if (shooterPeerId == Multiplayer.GetUniqueId())
        {
            player.ConfirmShot(shotId, result);
        }
        else
        {
            player.ShowRemoteShot(weaponInstanceId, origin, result);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveShotRejected(long shotId)
    {
        if (!_sessionActive)
        {
            return;
        }

        CharacterController? player = _resolveCharacter?.Invoke(Multiplayer.GetUniqueId());
        player?.RejectShot(shotId);
    }
}
