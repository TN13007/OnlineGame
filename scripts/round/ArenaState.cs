using Godot;

/// <summary>
/// Opens or closes the two waiting-room barriers for the current round phase.
/// </summary>
public partial class ArenaState : Node
{
    private CollisionShape2D? _teamABarrierCollision;
    private CollisionShape2D? _teamBBarrierCollision;
    private Polygon2D? _teamABarrierVisual;
    private Polygon2D? _teamBBarrierVisual;

    public void Initialize(StaticBody2D teamABarrier, StaticBody2D teamBBarrier)
    {
        _teamABarrierCollision = teamABarrier.GetNode<CollisionShape2D>("CollisionShape2D");
        _teamBBarrierCollision = teamBBarrier.GetNode<CollisionShape2D>("CollisionShape2D");
        _teamABarrierVisual = teamABarrier.GetNode<Polygon2D>("Visual");
        _teamBBarrierVisual = teamBBarrier.GetNode<Polygon2D>("Visual");
        SetPrepare();
    }

    public void SetPrepare()
    {
        SetBarriersClosed(true);
    }

    public void SetCombat()
    {
        SetBarriersClosed(false);
    }

    private void SetBarriersClosed(bool closed)
    {
        if (_teamABarrierCollision is null
            || _teamBBarrierCollision is null
            || _teamABarrierVisual is null
            || _teamBBarrierVisual is null)
        {
            return;
        }

        _teamABarrierCollision.Disabled = !closed;
        _teamBBarrierCollision.Disabled = !closed;
        _teamABarrierVisual.Visible = closed;
        _teamBBarrierVisual.Visible = closed;
    }
}
