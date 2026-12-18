using System;

/// <summary>
/// Applies phase changes to the shared GameState snapshot and forwards transition notifications.
/// </summary>
internal sealed class RoundPhase : IDisposable
{
    private readonly GameState _gameState;

    public GameState.RoundPhase CurrentPhase => _gameState.CurrentPhase;

    public event Action<GameState.RoundPhase, GameState.RoundPhase>? Changed;

    public RoundPhase(GameState gameState)
    {
        _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        _gameState.PhaseChanged += OnGameStatePhaseChanged;
    }

    public bool Apply(GameState.RoundPhase phase)
    {
        return _gameState.TrySetPhase(phase);
    }

    public void Dispose()
    {
        _gameState.PhaseChanged -= OnGameStatePhaseChanged;
    }

    private void OnGameStatePhaseChanged(
        GameState.RoundPhase previousPhase,
        GameState.RoundPhase currentPhase)
    {
        Changed?.Invoke(previousPhase, currentPhase);
    }
}
