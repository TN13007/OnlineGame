using System;

public sealed class PlayerDamageService
{
    private readonly ArmorService _armor;
    private readonly PlayerHealthService _health;

    public PlayerDamageService(ArmorService armor, PlayerHealthService health)
    {
        _armor = armor ?? throw new ArgumentNullException(nameof(armor));
        _health = health ?? throw new ArgumentNullException(nameof(health));
    }

    public DamageApplicationResult ApplyDamage(PlayerDamageCommand command)
    {
        int requestedDamage = Math.Max(command.Amount, 0);
        int previousHealth = _health.CurrentHealth;
        if (requestedDamage == 0 || !_health.IsAlive)
        {
            return DamageApplicationResult.NotApplied(requestedDamage, previousHealth);
        }

        ArmorDirection direction = ArmorService.ResolveDirection(
            command.LocalIncomingX,
            command.LocalIncomingY);
        ArmorDamageResult armorResult = _armor.ApplyDamage(requestedDamage, direction);
        int remainingDamage = requestedDamage - armorResult.AbsorbedDamage;
        PlayerDamageResult healthResult = _health.ApplyDamage(remainingDamage);

        return new DamageApplicationResult(
            requestedDamage,
            armorResult.AbsorbedDamage,
            healthResult.DamageApplied,
            healthResult.PreviousHealth,
            healthResult.CurrentHealth,
            healthResult.WasDepleted,
            armorResult.WasBroken,
            armorResult.AbsorbedDamage > 0 || healthResult.Changed);
    }
}
