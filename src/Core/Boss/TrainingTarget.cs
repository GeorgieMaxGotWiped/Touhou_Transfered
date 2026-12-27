using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Boss;

internal sealed class TrainingTarget : BossEntity
{
    public static readonly int[] Sizes = [6, 12, 22, 36, 56, 80];
    public const int DefaultSizeIndex = 2;
    private const double Health = 5000;

    public int Depletions { get; private set; }
    public int RefreshFrames { get; private set; }

    public TrainingTarget(int index) : base("DUMMY", Health, AreaWidth / 2, 150, Sizes[index])
    {
        Entering = false;
        Phase = BossPhase.NonSpell;
        NonSpellFunc = static (_, _, _, _, _) => { };
    }

    public override bool TakeDamage(double damage, DamageSource source = DamageSource.Main)
    {
        if (!CombatEnabled || Invincible)
            return false;

        Hp -= damage * Resistance;
        if (Hp <= 0)
        {
            Depletions++;
            Refill();
        }
        return false;
    }

    public void Refill()
    {
        Hp = MaxHp;
        RefreshFrames = 45;
    }

    public void TickRefresh()
    {
        if (RefreshFrames > 0)
            RefreshFrames--;
    }
}
