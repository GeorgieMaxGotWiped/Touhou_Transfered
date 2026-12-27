using System;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class SpellHealthTests
{
    [Fact]
    public void ArachnePreservesTheOpeningAndTimedNonSpells()
    {
        var stage = StageCatalog.Stage1();
        CheckRoute(stage.CreateMidBoss!, [(1600, 2800)]);
        CheckRoute(stage.CreateBoss!, [(2250, 2700), (0, 2970), (0, 2880)]);
    }

    [Fact]
    public void LongerStoneAndCrystalSpellsPreserveAdjacentPhases()
    {
        var stage = StageCatalog2.Stage2();
        CheckRoute(stage.CreateMidBoss!, [(4200, 3600)]);
        CheckRoute(stage.CreateBoss!, [(3360, 2688), (1152, 3456), (672, 3120)], lastHp: 3600);
    }

    [Fact]
    public void BonzoEntersBalloonsAtTheSameHealthInPracticeAndAfterRevival()
    {
        CheckRoute(StageCatalog3.Stage3().CreateBoss!,
            [(3600, 3400), (3600, 2500), (3600, 5300), (0, 3200)], lastHp: 4000);
    }

    [Fact]
    public void KaemanPreservesAllFiveNonSpellAndSpellPairsBeforeLastSpell()
    {
        CheckRoute(StageCatalog6.Stage6().CreateBoss!,
            [(4800, 4800), (4800, 4800), (4800, 4800), (4800, 4800), (4800, 4800)], lastHp: 10400);
    }

    private static void CheckRoute(Func<BossEntity> create, (double NonSpell, double Spell)[] phases,
                                   double? lastHp = null)
    {
        var boss = create();
        var manager = new BulletManager();
        void Tick() => boss.Update(1.0 / 60, manager, 288, 560);
        boss.Entering = false;
        boss.Phase = BossPhase.NonSpell;
        boss.ArmCombat(0);
        Assert.Equal(phases.Length, boss.SpellCards.Count);

        for (int i = 0; i < phases.Length; i++)
        {
            var (nonSpell, spell) = phases[i];
            if (boss.Phase == BossPhase.Reviving)
            {
                for (int f = 0; f < boss.ReviveDuration; f++) Tick();
                Assert.Equal(boss.MaxHp, boss.Hp);
            }
            else
            {
                Assert.Equal(BossPhase.NonSpell, boss.Phase);
                double start = boss.Hp;
                boss.TakeDamage(boss.MaxHp); // Excess damage stops at the next spell.
                Assert.Equal(nonSpell, start - boss.Hp, 6);
                for (int f = 0; f < Math.Max(1, boss.NonSpellMinDuration); f++) Tick();
            }

            Assert.Same(boss.SpellCards[i], boss.CurrentSpell);
            var practice = StageCatalog.BuildPracticeBoss(create, i);
            Assert.Equal(practice.Hp, boss.Hp, 6);
            double floor = boss.RingThresholds()!.Value.SpTo;
            Assert.Equal(spell, boss.Hp - floor, 6);
            for (int f = 0; f < 60; f++) Tick();
            boss.TakeDamage((spell - 1) / boss.Resistance);
            Assert.Same(boss.SpellCards[i], boss.CurrentSpell);
            Assert.Equal(floor + 1, boss.Hp, 6);
            boss.TakeDamage(2 / boss.Resistance);
            if (i + 1 < phases.Length || lastHp.HasValue)
                Assert.NotSame(boss.SpellCards[i], boss.CurrentSpell);
        }

        if (lastHp.HasValue)
        {
            Assert.True(boss.IsLastSpellActive());
            Assert.Equal(lastHp.Value, boss.Hp);
        }
        else
        {
            Assert.False(boss.Alive);
            Assert.Equal(BossPhase.Defeated, boss.Phase);
        }
    }
}
