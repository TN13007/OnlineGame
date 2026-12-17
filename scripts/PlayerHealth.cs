using System;
using Godot;

/// <summary>
/// Owns player health, damage intake and elimination.
/// </summary>
public partial class PlayerHealth : Node
{
    private const int MaximumHealth = 3;

    public event Action<int, int>? HealthChanged;

    private Label? _healthLabel;
    private int _currentHealth;

    public override void _Ready()
    {
        _healthLabel = GetNode<Label>("../HealthLabel");
        _currentHealth = MaximumHealth;
        UpdateHealthLabel();
    }

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || _currentHealth <= 0)
        {
            return;
        }

        _currentHealth = amount >= _currentHealth
            ? 0
            : _currentHealth - amount;

        UpdateHealthLabel();
        HealthChanged?.Invoke(_currentHealth, MaximumHealth);

        if (_currentHealth == 0)
        {
            GetParent()?.QueueFree();
        }
    }

    private void UpdateHealthLabel()
    {
        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HP {_currentHealth}";
        }
    }
}
