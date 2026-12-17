using Godot;

/// <summary>
/// Owns player visual feedback driven by gameplay state.
/// </summary>
public partial class PlayerVfx : Node2D
{
    private Polygon2D? _body;
    private Color _baseColor = Colors.White;

    public override void _Ready()
    {
        _body = GetNode<Polygon2D>("Body");
        GD.Print($"[PlayerVfx] Ready: node={GetPath()}, body={_body.GetPath()}, body_global_position={_body.GlobalPosition}");
    }

    public void SetBaseColor(Color color)
    {
        _baseColor = color;

        if (_body is not null)
        {
            _body.Color = _baseColor;
        }
    }

    public void UpdateHealthFeedback(int currentHealth, int maximumHealth)
    {
        if (_body is null || maximumHealth <= 0)
        {
            return;
        }

        float damageRatio = 1.0f - (float)currentHealth / maximumHealth;
        _body.Color = _baseColor.Lerp(
            Colors.White,
            Mathf.Clamp(damageRatio, 0.0f, 1.0f) * 0.45f);
    }
}
