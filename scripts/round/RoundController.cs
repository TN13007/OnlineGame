using System;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns the authoritative round phase and the Prepare countdown.
/// </summary>
public partial class RoundController : Node
{
    public enum Phase
    {
        Inactive,
        Prepare,
        Combat
    }

    [Export(PropertyHint.Range, "0.1,60,0.1")]
    public double PrepareDurationSeconds { get; set; } = 20.0;

    public Phase CurrentPhase { get; private set; } = Phase.Inactive;

    public event Action<Phase>? PhaseChanged;

    private Timer _prepareTimer = null!;

    public override void _Ready()
    {
        _prepareTimer = new Timer
        {
            OneShot = true
        };
        _prepareTimer.Timeout += OnPrepareTimerTimeout;
        AddChild(_prepareTimer);
    }

    public override void _ExitTree()
    {
        if (_prepareTimer is null)
        {
            return;
        }

        _prepareTimer.Timeout -= OnPrepareTimerTimeout;
        _prepareTimer.Stop();
    }

    public void SetMatchActive(bool active)
    {
        if (!Multiplayer.IsServer())
        {
            if (!active)
            {
                ApplyPhase(Phase.Inactive);
            }

            return;
        }

        if (active)
        {
            StartPrepare();
        }
        else
        {
            SetInactive();
        }
    }

    public void BroadcastCurrentPhase()
    {
        if (!Multiplayer.IsServer() || !Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        Rpc(MethodName.ReceivePhase, (int)CurrentPhase);
    }

    private void StartPrepare()
    {
        if (CurrentPhase != Phase.Inactive)
        {
            return;
        }

        _prepareTimer.Stop();
        PublishPhase(Phase.Prepare);

        _prepareTimer.WaitTime = Math.Max(0.1, PrepareDurationSeconds);
        GD.Print($"[Round][Host] Prepare countdown started: {_prepareTimer.WaitTime:0.0}s.");
        _prepareTimer.Start();
    }

    private void OnPrepareTimerTimeout()
    {
        if (!Multiplayer.IsServer() || CurrentPhase != Phase.Prepare)
        {
            return;
        }

        PublishPhase(Phase.Combat);
    }

    private void SetInactive()
    {
        _prepareTimer.Stop();
        PublishPhase(Phase.Inactive);
    }

    private void PublishPhase(Phase phase)
    {
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(MethodName.ReceivePhase, (int)phase);
            return;
        }

        ApplyPhase(phase);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePhase(int phaseValue)
    {
        if (!Enum.IsDefined(typeof(Phase), phaseValue))
        {
            return;
        }

        ApplyPhase((Phase)phaseValue);
    }

    private void ApplyPhase(Phase phase)
    {
        if (CurrentPhase == phase)
        {
            return;
        }

        Phase previousPhase = CurrentPhase;
        CurrentPhase = phase;

        string peerRole = Multiplayer.IsServer() ? "Host" : "Client";
        GD.Print($"[Round][{peerRole}] Phase changed: {previousPhase} -> {phase}.");

        PhaseChanged?.Invoke(phase);
    }
}
