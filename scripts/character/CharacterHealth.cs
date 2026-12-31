using System;
using Godot;

/// <summary>
/// Godot replication adapter for CharacterHealthService state.
/// It mirrors authoritative values and forwards replicated snapshots into the Character health service.
/// </summary>
public partial class CharacterHealth : Node
{
    private CharacterController? _owner;
    private int _currentHealth = CharacterConfiguration.DefaultMaximumHealth;

    [Signal]
    public delegate void HealthChangedEventHandler(int currentHealth, int maximumHealth);

    [Signal]
    public delegate void DepletedEventHandler();

    public event Action<int, int>? HealthValueChanged;
    public event Action<DamageInfo>? DamageReceived;

    [Export]
    public int CurrentHealth
    {
        get => _currentHealth;
        set => SetReplicatedHealth(value);
    }

    public int MaximumHealth =>
        _owner?.MaximumHealth ?? CharacterConfiguration.DefaultMaximumHealth;

    public override void _Ready()
    {
        _owner = GetParent<CharacterController>();
    }

    public void Initialize(CharacterController owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _owner.ApplyReplicatedHealth(_currentHealth);
    }

    public void PublishFromRuntime(int currentHealth, int maximumHealth)
    {
        int nextHealth = Mathf.Clamp(currentHealth, 0, Math.Max(maximumHealth, 1));
        if (_currentHealth == nextHealth)
        {
            return;
        }

        int previousHealth = _currentHealth;
        _currentHealth = nextHealth;
        NotifyHealthValueChanged(previousHealth);
    }

    public void Restore()
    {
        _owner?.RestoreHealth();
    }

    public DamageApplicationResult TakeDamage(DamageInfo damageInfo)
    {
        return _owner?.TakeDamage(damageInfo)
            ?? DamageApplicationResult.NotApplied(damageInfo.Amount, _currentHealth);
    }

    public void ReportDamageReceived(DamageInfo damageInfo)
    {
        DamageReceived?.Invoke(damageInfo);
    }

    private void SetReplicatedHealth(int currentHealth)
    {
        int nextHealth = Mathf.Clamp(currentHealth, 0, Math.Max(MaximumHealth, 1));
        if (_currentHealth == nextHealth)
        {
            return;
        }

        int previousHealth = _currentHealth;
        _currentHealth = nextHealth;
        _owner?.ApplyReplicatedHealth(_currentHealth);
        NotifyHealthValueChanged(previousHealth);
    }

    private void NotifyHealthValueChanged(int previousHealth)
    {
        EmitSignal(SignalName.HealthChanged, _currentHealth, MaximumHealth);
        HealthValueChanged?.Invoke(_currentHealth, MaximumHealth);

        if (previousHealth > 0 && _currentHealth == 0)
        {
            EmitSignal(SignalName.Depleted);
        }
    }
}
