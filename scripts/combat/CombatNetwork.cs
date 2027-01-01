using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns the combat RPC boundary; gameplay state remains on the authoritative Character and weapon.
/// </summary>
public partial class CombatNetwork : Node
{
    private const double MinimumRequestIntervalSeconds = 0.05;
    private NetworkConnection? _networkConnection;
    private Func<int, CharacterController?>? _resolveCharacter;
    private Func<CharacterController, int?>? _resolveMatchPlayerId;
    private bool _sessionActive;
    private readonly Dictionary<int, long> _lastShotIds = new();
    private readonly Dictionary<int, long> _lastMeleeAttackIds = new();
    private readonly Dictionary<int, double> _lastRequestTimes = new();


    public void Initialize(
        NetworkConnection networkConnection,
        Func<int, CharacterController?> resolvePlayer,
        Func<CharacterController, int?> resolveMatchPlayerId)
    {
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _resolveCharacter = resolvePlayer ?? throw new ArgumentNullException(nameof(resolvePlayer));
        _resolveMatchPlayerId = resolveMatchPlayerId ?? throw new ArgumentNullException(nameof(resolveMatchPlayerId));
    }

    public bool IsSessionActive => _sessionActive;

    /// <summary>
    /// Returns the synchronous authoritative result on Host. Client calls return null
    /// after submitting the request; their result arrives through ReceiveShotResult.
    /// </summary>
    public ShotResult? SubmitShot(CharacterController character, long shotId, float aimRotation)
    {
        if (!_sessionActive
            || _resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !character.ControlBinding.IsLocalOwner
            || !character.ControlBinding.IsOwnerConnected
            || !character.IsAlive
            || shotId <= 0
            || !float.IsFinite(aimRotation))
        {
            return null;
        }

        if (Multiplayer.IsServer())
        {
            return ProcessShot(character.ControlBinding.OwnerPeerId, shotId, aimRotation);
        }

        RpcId(1, MethodName.SubmitShotRequest, shotId, aimRotation);
        return null;
    }

    /// <summary>
    /// Submits a selected melee attack. A Client sends only its sequence and aim;
    /// the Host resolves the selected runtime, target, reach, blockers and damage.
    /// </summary>
    public MeleeAttackResult? SubmitMeleeAttack(CharacterController character, long attackId, float aimRotation)
    {
        if (!_sessionActive
            || _resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !character.IsLocalOwner
            || !character.IsAlive
            || attackId <= 0
            || !float.IsFinite(aimRotation))
        {
            return null;
        }

        if (Multiplayer.IsServer())
        {
            return ProcessMeleeAttack(character.OwnerPeerId, attackId, aimRotation);
        }

        RpcId(1, MethodName.SubmitMeleeAttackRequest, attackId, aimRotation);
        return null;
    }

    /// <summary>
    /// Handles a local shot request. Rejected local predictions are cleared here;
    /// a null result from SubmitShot on Client is an accepted asynchronous submission.
    /// </summary>
    public void HandleLocalShotRequest(CharacterController character, long shotId, float aimRotation)
    {
        if (_networkConnection?.IsConnectionEstablished != true
            || !_networkConnection.HasPeer
            || !_sessionActive)
        {
            character.RejectShot(shotId);
            return;
        }

        SubmitShot(character, shotId, aimRotation);
    }

    /// <summary>
    /// Handles a local melee request. Rejected local predictions are cleared here;
    /// a null result from SubmitMeleeAttack on Client is an accepted asynchronous submission.
    /// </summary>
    public void HandleLocalMeleeAttackRequest(CharacterController character, long attackId, float aimRotation)
    {
        if (_networkConnection?.IsConnectionEstablished != true
            || !_networkConnection.HasPeer
            || !_sessionActive)
        {
            character.RejectMeleeAttack(attackId);
            return;
        }

        SubmitMeleeAttack(character, attackId, aimRotation);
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

        if (_resolveCharacter(senderPeerId) is not CharacterController character)
        {
            return null;
        }

        if (_resolveMatchPlayerId?.Invoke(character) is not int attackerMatchPlayerId
            || attackerMatchPlayerId <= 0)
        {
            RejectMeleeAttack(senderPeerId, character, attackId);
            return null;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (_lastRequestTimes.TryGetValue(senderPeerId, out double previousRequest)
            && now - previousRequest < MinimumRequestIntervalSeconds)
        {
            RejectMeleeAttack(senderPeerId, character, attackId);
            return null;
        }

        _lastRequestTimes[senderPeerId] = now;

        if (!float.IsFinite(aimRotation)
            || aimRotation < -Mathf.Pi
            || aimRotation > Mathf.Pi
            || (_lastMeleeAttackIds.TryGetValue(senderPeerId, out long previousAttackId)
                && attackId <= previousAttackId))
        {
            RejectMeleeAttack(senderPeerId, character, attackId);
            return null;
        }

        _lastMeleeAttackIds[senderPeerId] = attackId;

        if (!character.IsOwnedAndConnectedBy(senderPeerId) || !character.IsAlive)
        {
            RejectMeleeAttack(senderPeerId, character, attackId);
            return null;
        }

        CharacterMeleeAttackResolution resolution = character.ResolveAuthoritativeMeleeAttack(
            aimRotation,
            attackerMatchPlayerId);
        MeleeAttackResult result = resolution.Result;
        if (!result.WasPerformed)
        {
            RejectMeleeAttack(senderPeerId, character, attackId);
            return result;
        }

        BroadcastMeleeAttackResult(
            character, senderPeerId, attackId, resolution.WeaponInstanceId, resolution.Origin, result);
        return result;
    }

    private void BroadcastMeleeAttackResult(
        CharacterController attacker,
        int attackerPeerId,
        long attackId,
        string weaponInstanceId,
        Vector2 origin,
        MeleeAttackResult result)
    {
        if (!Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        int localPeerId = Multiplayer.GetUniqueId();
        if (attackerPeerId == localPeerId || attacker.Visible)
        {
            ReceiveMeleeAttackResult(
                attackerPeerId, attackId, weaponInstanceId, origin,
                result.Hit, result.HitPosition, result.HitNormal, result.Direction);
        }

        foreach (int peerId in Multiplayer.GetPeers())
        {
            if (peerId != attackerPeerId && !attacker.IsReplicationVisibleTo(peerId))
            {
                continue;
            }

            RpcId(peerId, MethodName.ReceiveMeleeAttackResult,
                attackerPeerId, attackId, weaponInstanceId, origin,
                result.Hit, result.HitPosition, result.HitNormal, result.Direction);
        }
    }

    private void RejectMeleeAttack(int senderPeerId, CharacterController character, long attackId)
    {
        if (senderPeerId == Multiplayer.GetUniqueId())
        {
            character.RejectMeleeAttack(attackId);
            return;
        }

        RpcId(senderPeerId, MethodName.ReceiveMeleeAttackRejected, attackId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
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
            || _resolveCharacter(attackerPeerId) is not CharacterController character)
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
            character.ConfirmMeleeAttack(attackId, result);
        }
        else
        {
            character.ShowRemoteMeleeAttack(weaponInstanceId, origin, result);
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

        CharacterController? character = _resolveCharacter?.Invoke(Multiplayer.GetUniqueId());
        character?.RejectMeleeAttack(attackId);
    }

    private ShotResult? ProcessShot(int senderPeerId, long shotId, float aimRotation)
    {
        if (!_sessionActive || _resolveCharacter is null || senderPeerId <= 0 || shotId <= 0)
        {
            return null;
        }

        if (_resolveCharacter(senderPeerId) is not CharacterController character)
        {
            return null;
        }

        if (_resolveMatchPlayerId?.Invoke(character) is not int shooterMatchPlayerId
            || shooterMatchPlayerId <= 0)
        {
            RejectShot(senderPeerId, character, shotId);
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

        if (character.ControlBinding.OwnerPeerId != senderPeerId || !character.IsAlive || !character.ControlBinding.IsOwnerConnected)
        {
            RejectShot(senderPeerId, character, shotId);
            return null;
        }

        string weaponInstanceId = character.Inventory.SelectedItemInstanceId;
        Vector2 origin = character.GetShotOrigin();
        ShotResult result = character.ResolveAuthoritativeShot(aimRotation, shooterMatchPlayerId);
        if (!result.WasFired)
        {
            RejectShot(senderPeerId, character, shotId);
            return result;
        }

        BroadcastShotResult(
            character, senderPeerId, shotId, weaponInstanceId, origin, result);
        return result;
    }

    private void BroadcastShotResult(
        CharacterController shooter,
        int shooterPeerId,
        long shotId,
        string weaponInstanceId,
        Vector2 origin,
        ShotResult result)
    {
        if (!Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        int localPeerId = Multiplayer.GetUniqueId();
        if (shooterPeerId == localPeerId || shooter.Visible)
        {
            ReceiveShotResult(
                shooterPeerId, shotId, weaponInstanceId, origin,
                result.Hit, result.HitPosition, result.HitNormal, result.Direction);
        }

        foreach (int peerId in Multiplayer.GetPeers())
        {
            if (peerId != shooterPeerId && !shooter.IsReplicationVisibleTo(peerId))
            {
                continue;
            }

            RpcId(peerId, MethodName.ReceiveShotResult,
                shooterPeerId, shotId, weaponInstanceId, origin,
                result.Hit, result.HitPosition, result.HitNormal, result.Direction);
        }
    }

    private void RejectShot(int senderPeerId, CharacterController character, long shotId)
    {
        if (senderPeerId == Multiplayer.GetUniqueId())
        {
            character.RejectShot(shotId);
            return;
        }

        RpcId(senderPeerId, MethodName.ReceiveShotRejected, shotId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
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
            || _resolveCharacter(shooterPeerId) is not CharacterController character)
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
            character.ConfirmShot(shotId, result);
        }
        else
        {
            character.ShowRemoteShot(weaponInstanceId, origin, result);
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

        CharacterController? character = _resolveCharacter?.Invoke(Multiplayer.GetUniqueId());
        character?.RejectShot(shotId);
    }
}
