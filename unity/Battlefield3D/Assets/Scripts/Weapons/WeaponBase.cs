namespace Battlefield3D.Combat
{
    public abstract class WeaponBase
    {
        public abstract void TickTrigger(CombatFormController combat);
        public abstract void Fire(CombatFormController combat);
    }

    public sealed class MeleeWeapon : WeaponBase
    {
        public override void TickTrigger(CombatFormController combat) => combat.RunHeldTrigger(true);
        public override void Fire(CombatFormController combat) => combat.FireMelee();
    }

    public sealed class FirearmWeapon : WeaponBase
    {
        readonly bool sniper;
        public FirearmWeapon(bool sniper) { this.sniper = sniper; }
        public override void TickTrigger(CombatFormController combat) => combat.RunHeldTrigger(!sniper);
        public override void Fire(CombatFormController combat) => combat.FireFirearm(sniper);
    }

    public sealed class ArtilleryWeapon : WeaponBase
    {
        public override void TickTrigger(CombatFormController combat) => combat.RunArtillery();
        public override void Fire(CombatFormController combat) => combat.FireArtillery();
    }
}
