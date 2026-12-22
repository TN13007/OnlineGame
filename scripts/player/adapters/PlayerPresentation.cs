using Godot;

/// <summary>
/// Projects Player state into health labels and visual feedback.
/// It does not own health rules or decide gameplay outcomes.
/// </summary>
public partial class PlayerPresentation : Node2D
{
    private PlayerVfx? _vfx;
    private Label? _healthLabel;
    private Color _baseColor = new(0.2f, 0.72f, 0.92f, 1.0f);

    public static Color ResolveTeamColor(int teamId)
    {
        return teamId == 0
            ? new Color(0.2f, 0.72f, 0.92f, 1.0f)
            : new Color(0.92f, 0.32f, 0.28f, 1.0f);
    }

    public override void _Ready()
    {
        _vfx = GetNode<PlayerVfx>("Vfx");
        _healthLabel = GetNode<Label>("HealthLabel");
        _vfx.SetBaseColor(_baseColor);
    }

    public void SetBaseColor(Color color)
    {
        _baseColor = color;
        _vfx?.SetBaseColor(color);
    }

    public void UpdateHealth(int currentHealth, int maximumHealth)
    {
        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HP {currentHealth}";
        }

        _vfx?.UpdateHealthFeedback(currentHealth, maximumHealth);
    }

    public void SetAlive(bool alive)
    {
        if (_vfx is not null)
        {
            _vfx.Visible = alive;
        }

        if (_healthLabel is not null)
        {
            _healthLabel.Visible = alive;
        }
    }
}
