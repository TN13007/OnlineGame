using System;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns round transitions and the authoritative Prepare countdown.
/// GameState stores the current phase and its local transition time.
/// </summary>
public partial class RoundController : Node
{
    [Export(PropertyHint.Range, "0.1,60,0.1")]
    public double PrepareDurationSeconds { get; set; } = 20.0;

    public GameState.RoundPhase CurrentPhase =>
        _gameState?.CurrentPhase ?? GameState.RoundPhase.Inactive;

    public event Action<GameState.RoundPhase>? PhaseChanged;

    private GameState? _gameState;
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
        if (_gameState is not null)
        {
            _gameState.PhaseChanged -= OnGameStatePhaseChanged;
        }

        if (_prepareTimer is null)
        {
            return;
        }

        _prepareTimer.Timeout -= OnPrepareTimerTimeout;
        _prepareTimer.Stop();
    }

    public void Initialize(GameState gameState)
    {
        if (_gameState is not null)
        {
            _gameState.PhaseChanged -= OnGameStatePhaseChanged;
        }

        _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        _gameState.PhaseChanged += OnGameStatePhaseChanged;
    }

    public void SetMatchActive(bool active)
    {
        if (!HasServerAuthority())
        {
            if (!active)
            {
                _prepareTimer.Stop();
                ApplyPhase(GameState.RoundPhase.Inactive);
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

    public bool CompleteRound()
    {
        if (!HasServerAuthority() || CurrentPhase != GameState.RoundPhase.Combat)
        {
            return false;
        }

        PublishPhase(GameState.RoundPhase.Prepare);
        return true;
    }

    public void BroadcastCurrentPhase()
    {
        if (!HasServerAuthority())
        {
            return;
        }

        Rpc(MethodName.ReceivePhase, (int)CurrentPhase);
    }

    private bool HasServerAuthority()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    }

    private void StartPrepare()
    {
        if (CurrentPhase != GameState.RoundPhase.Inactive)
        {
            return;
        }

        PublishPhase(GameState.RoundPhase.Prepare);
    }

    private void OnPrepareTimerTimeout()
    {
        if (!HasServerAuthority() || CurrentPhase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        PublishPhase(GameState.RoundPhase.Combat);
    }

    private void SetInactive()
    {
        _prepareTimer.Stop();
        PublishPhase(GameState.RoundPhase.Inactive);
    }

    private void PublishPhase(GameState.RoundPhase phase)
    {
        if (HasServerAuthority())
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
        if (!Enum.IsDefined(typeof(GameState.RoundPhase), phaseValue))
        {
            return;
        }

        ApplyPhase((GameState.RoundPhase)phaseValue);
    }

    private void ApplyPhase(GameState.RoundPhase phase)
    {
        _gameState?.TrySetPhase(phase);
    }

    private void OnGameStatePhaseChanged(
        GameState.RoundPhase previousPhase,
        GameState.RoundPhase currentPhase)
    {
        bool hasPeer = Multiplayer.HasMultiplayerPeer();
        bool isHost = hasPeer && Multiplayer.IsServer();
        string peerRole = !hasPeer ? "Local" : isHost ? "Host" : "Client";
        GD.Print($"[Round][{peerRole}] Phase changed: {previousPhase} -> {currentPhase}.");

        PhaseChanged?.Invoke(currentPhase);

        _prepareTimer.Stop();
        if (!isHost || currentPhase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        double duration = Math.Max(0.1, PrepareDurationSeconds);
        double remaining = duration - _gameState!.PhaseElapsedSeconds;
        if (remaining <= 0.0)
        {
            PublishPhase(GameState.RoundPhase.Combat);
            return;
        }

        _prepareTimer.WaitTime = remaining;
        GD.Print($"[Round][Host] Prepare countdown started: {_prepareTimer.WaitTime:0.0}s.");
        _prepareTimer.Start();
    }
}
