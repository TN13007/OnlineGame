using System;

public sealed class CharacterDamageService
{
    private readonly ArmorService _armor;
    private readonly CharacterHealthService _health;

    public CharacterDamageService(ArmorService armor, CharacterHealthService health)
    {
        _armor = armor ?? throw new ArgumentNullException(nameof(armor));
        _health = health ?? throw new ArgumentNullException(nameof(health));
    }

    public DamageApplicationResult ApplyDamage(CharacterDamageCommand command)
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
        CharacterDamageResult healthResult = _health.ApplyDamage(remainingDamage);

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
