using Godot;

/// <summary>
/// Minimal scene-authored placeholder for Bomb state. Final sprites, meshes, VFX and audio
/// can replace its children without changing objective rules or network contracts.
/// </summary>
public partial class BombObjectivePresentation : Node2D
{
    private Polygon2D? _marker;
    private Label? _status;

    public override void _Ready()
    {
        _marker = GetNodeOrNull<Polygon2D>("Marker");
        _status = GetNodeOrNull<Label>("Status");
        if (_marker is null || _status is null)
        {
            GD.PushError($"BombObjectivePresentation '{GetPath()}' requires Marker and Status children.");
            Visible = false;
            return;
        }

        Visible = false;
    }

    public void ApplySnapshot(BombModeSnapshot snapshot)
    {
        if (_marker is null || _status is null)
        {
            return;
        }

        bool hasWorldBomb = snapshot.Phase is
            BombObjectivePhase.Carried or
            BombObjectivePhase.Dropped or
            BombObjectivePhase.Planting or
            BombObjectivePhase.Planted or
            BombObjectivePhase.Defusing;

        Visible = hasWorldBomb;
        if (!hasWorldBomb)
        {
            return;
        }

        GlobalPosition = snapshot.BombPosition;
        _status.Text = snapshot.Phase switch
        {
            BombObjectivePhase.Carried => "BOMB",
            BombObjectivePhase.Dropped => "DROPPED",
            BombObjectivePhase.Planting =>
                $"PLANT {snapshot.PlantProgressSeconds:0.0}s",
            BombObjectivePhase.Planted =>
                $"BOMB {snapshot.FuseRemainingSeconds:0.0}s",
            BombObjectivePhase.Defusing =>
                $"DEFUSE {snapshot.DefuseProgressSeconds:0.0}s  ·  {snapshot.FuseRemainingSeconds:0.0}s",
            _ => "BOMB"
        };
    }

    public void ResetPresentation()
    {
        Visible = false;
        if (_status is not null)
        {
            _status.Text = "BOMB";
        }
    }
}
