using Godot;

/// <summary>
/// Projects Player state into health labels and visual feedback.
/// It does not own health rules or decide gameplay outcomes.
/// </summary>
public partial class PlayerPresentation : Node2D
{
    private Polygon2D? _body;
    private Label? _healthLabel;
    private Color _baseColor = new(0.2f, 0.72f, 0.92f, 1.0f);
    private bool _isAlive = true;
    private bool _showHealthLabel = true;

    public static Color ResolveTeamColor(int teamId)
    {
        return teamId == 0
            ? new Color(0.2f, 0.72f, 0.92f, 1.0f)
            : new Color(0.92f, 0.32f, 0.28f, 1.0f);
    }

    public override void _Ready()
    {
        _body = GetNode<Polygon2D>("Body");
        _healthLabel = GetNode<Label>("HealthLabel");
        _body.Color = _baseColor;
    }

    public void SetBaseColor(Color color)
    {
        _baseColor = color;
        if (_body is not null)
        {
            _body.Color = _baseColor;
        }
    }

    public void SetHealthLabelVisible(bool visible)
    {
        _showHealthLabel = visible;
        if (_healthLabel is not null)
        {
            _healthLabel.Visible = _isAlive && _showHealthLabel;
        }
    }

    public void UpdateHealth(int currentHealth, int maximumHealth)
    {
        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HP {currentHealth}";
        }

        if (_body is not null && maximumHealth > 0)
        {
            float damageRatio = 1.0f - (float)currentHealth / maximumHealth;
            _body.Color = _baseColor.Lerp(
                Colors.White,
                Mathf.Clamp(damageRatio, 0.0f, 1.0f) * 0.45f);
        }
    }

    public void SetAlive(bool alive)
    {
        _isAlive = alive;
        if (_body is not null)
        {
            _body.Visible = alive;
        }

        if (_healthLabel is not null)
        {
            _healthLabel.Visible = alive && _showHealthLabel;
        }
    }
}
