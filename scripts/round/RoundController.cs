using System;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Coordinates round phase, timer and network authority.
/// GameState remains the shared read-only snapshot consumed by other systems.
/// </summary>
public partial class RoundController : Node
{
    [Export(PropertyHint.Range, "0.1,60,0.1")]
    public double PrepareDurationSeconds { get; set; } = 20.0;

    public GameState.RoundPhase CurrentPhase =>
        _roundPhase?.CurrentPhase ?? GameState.RoundPhase.Inactive;

    public event Action<GameState.RoundPhase>? PhaseChanged;

    private GameState? _gameState;
    private RoundPhase? _roundPhase;
    private RoundTimer? _roundTimer;
    private bool _matchActive;
    private bool _isServer;

    public override void _Ready()
    {
        Timer timer = new()
        {
            OneShot = true
        };
        AddChild(timer);

        _roundTimer = new RoundTimer(timer);
        _roundTimer.TimedOut += OnPrepareTimerTimeout;
    }

    public override void _ExitTree()
    {
        if (_roundPhase is not null)
        {
            _roundPhase.Changed -= OnGameStatePhaseChanged;
            _roundPhase.Dispose();
            _roundPhase = null;
        }

        if (_roundTimer is not null)
        {
            _roundTimer.TimedOut -= OnPrepareTimerTimeout;
            _roundTimer.Dispose();
            _roundTimer = null;
        }
    }

    public void Initialize(GameState gameState)
    {
        if (_roundPhase is not null)
        {
            _roundPhase.Changed -= OnGameStatePhaseChanged;
            _roundPhase.Dispose();
        }

        _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        _roundPhase = new RoundPhase(_gameState);
        _roundPhase.Changed += OnGameStatePhaseChanged;
    }

    public void SetMatchActive(bool active)
    {
        if (!active)
        {
            ResetSession();
            return;
        }

        if (_matchActive)
        {
            return;
        }

        _matchActive = true;
        _isServer = Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
        if (_isServer)
        {
            StartPrepare();
        }
    }

    public void ResetSession()
    {
        _matchActive = false;
        _isServer = false;
        _roundTimer?.Stop();
        ApplyPhase(GameState.RoundPhase.Inactive);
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
        return _matchActive && _isServer;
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
        if (!_matchActive || !Enum.IsDefined(typeof(GameState.RoundPhase), phaseValue))
        {
            return;
        }

        ApplyPhase((GameState.RoundPhase)phaseValue);
    }

    private void ApplyPhase(GameState.RoundPhase phase)
    {
        _roundPhase?.Apply(phase);
    }

    private void OnGameStatePhaseChanged(
        GameState.RoundPhase previousPhase,
        GameState.RoundPhase currentPhase)
    {
        string peerRole = !_matchActive ? "Local" : _isServer ? "Host" : "Client";
        GD.Print($"[Round][{peerRole}] Phase changed: {previousPhase} -> {currentPhase}.");

        PhaseChanged?.Invoke(currentPhase);

        _roundTimer?.Stop();
        if (!HasServerAuthority() || currentPhase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        double duration = Math.Max(0.1, PrepareDurationSeconds);
        if (!_roundTimer!.Start(duration, _gameState!.PhaseElapsedSeconds))
        {
            PublishPhase(GameState.RoundPhase.Combat);
            return;
        }

        GD.Print($"[Round][Host] Prepare countdown started: {_roundTimer.RemainingSeconds:0.0}s.");
    }
}
