using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage1NonSpellTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void ArachneMidBossAndBossHaveAllNonSpellsWired()
    {
        StageTimeline timeline = StageCatalog.Stage1();
        BossEntity midBoss = timeline.CreateMidBoss!.Invoke();
        BossEntity boss = timeline.CreateBoss!.Invoke();

        Assert.Equal((NonSpellPattern)ArachneSpells.NonSpellMidBoss, midBoss.NonSpellFunc);
        Assert.True(boss.NonSpellFuncs.ContainsKey(0));
        Assert.True(boss.NonSpellFuncs.ContainsKey(1));
        Assert.True(boss.NonSpellFuncs.ContainsKey(2));
        Assert.Equal((NonSpellPattern)Stage1BossSpells.NonSpellArachne1, boss.NonSpellFuncs[0]);
        Assert.Equal((NonSpellPattern)Stage1BossSpells.NonSpellArachne2, boss.NonSpellFuncs[1]);
        Assert.Equal((NonSpellPattern)Stage1BossSpells.NonSpellArachne3, boss.NonSpellFuncs[2]);
    }

    [Theory]
    [InlineData(true, 0, 2400)]
    [InlineData(false, 0, 2400)]
    [InlineData(false, 1, 2400)]
    [InlineData(false, 2, 2400)]
    public void Stage1NonSpellsAreFairNativeUntintedAndHaveNoSafeSpots(bool midBoss, int index, int frames)
    {
        StageTimeline timeline = StageCatalog.Stage1();
        BossEntity arachne = (midBoss ? timeline.CreateMidBoss : timeline.CreateBoss)!.Invoke();
        var bullets = new BulletManager();
        arachne.Entering = false;
        arachne.ArmCombat(0);
        arachne.SpellCards.Clear();
        arachne.LastSpell = null;
        arachne.NonSpellTimeoutFrames = 0;
        arachne.CurrentSpellIndex = index;
        arachne.Phase = BossPhase.NonSpell;
        arachne.NonSpellTimer = 0;

        const int positions = 257;
        var reachable = new bool[positions];
        var next = new bool[positions];
        var reachableComfy = new bool[positions];
        var nextComfy = new bool[positions];
        var threatened = new bool[positions];
        reachable[positions / 2] = true;
        reachableComfy[positions / 2] = true;

        bool nativeOnly = true;
        bool smallHitboxPreserved = true;
        double maxSpeedAtPlayer = 0.0;
        int peakActive = 0;

        for (int f = 0; f < frames; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            arachne.Update(Dt, bullets, 288.0, PlayerY);
            bullets.Compact();

            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            for (int i = 0; i < positions; i++)
            {
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);
                nextComfy[i] = reachableComfy[i] || (i > 0 && reachableComfy[i - 1]) || (i + 1 < positions && reachableComfy[i + 1]);
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;

                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;

                if (b.Kind is not (BulletKind.Big or BulletKind.Laser) && b.Radius > 2.6)
                    smallHitboxPreserved = false;

                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 12.0)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius + 12.0))
                            nextComfy[i] = false;
                    }
                }

                if (Math.Abs(b.Y - PlayerY) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                    continue;

                maxSpeedAtPlayer = Math.Max(maxSpeedAtPlayer, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy));
                for (int i = 0; i < positions; i++)
                {
                    if (!BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius))
                        continue;
                    threatened[i] = true;
                    next[i] = false;
                }
            }

            (reachable, next) = (next, reachable);
            (reachableComfy, nextComfy) = (nextComfy, reachableComfy);
        }

        string tag = midBoss ? "MidBoss" : $"NonSpell {index}";
        Assert.True(nativeOnly, $"{tag} used tint or custom sprite.");
        Assert.True(smallHitboxPreserved, $"{tag} had small bullet radius > 2.6.");
        Assert.InRange(peakActive, 20, 180);
        Assert.True(maxSpeedAtPlayer <= 3.05, $"{tag} maxSpeedAtPlayer={maxSpeedAtPlayer:F2}");
        int missedCount = threatened.Count(hit => !hit);
        string missedSample = string.Join(",", Enumerable.Range(0, positions).Where(i => !threatened[i]).Take(15).Select(i => 32 + 2 * i));
        Assert.True(threatened.All(hit => hit), $"{tag} left {missedCount}/257 safe spots at y={PlayerY} (e.g. x={missedSample}).");
        Assert.True(reachable.Any(open => open), $"{tag} had no reachable path.");
        Assert.True(reachableComfy.Any(open => open), $"{tag} had no +12px comfy path.");
    }

    [Fact]
    public void Stage1FourNonSpellsHaveDistinctOriginalThemes()
    {
        BulletManager Capture(bool midBoss, int index, int frames)
        {
            StageTimeline tl = StageCatalog.Stage1();
            BossEntity boss = (midBoss ? tl.CreateMidBoss : tl.CreateBoss)!.Invoke();
            var bm = new BulletManager();
            boss.Entering = false;
            boss.ArmCombat(0);
            boss.SpellCards.Clear();
            boss.LastSpell = null;
            boss.NonSpellTimeoutFrames = 0;
            boss.CurrentSpellIndex = index;
            boss.Phase = BossPhase.NonSpell;
            for (int f = 0; f < frames; f++)
            {
                bm.Update(Dt, 288.0, PlayerY);
                boss.Update(Dt, bm, 288.0, PlayerY);
            }
            return bm;
        }

        static bool HasVariableSpeed(BulletEntity b) => b.Accel > 0 || b.Brake > 0 || b.Ay != 0;

        // 道中「经纬织布」：垂落经丝 Rice（减速拉层次）+ 左右壁斜穿纬梭 Circle（慢起加速）
        BulletManager mid = Capture(true, 0, 85);
        Assert.Contains(mid.EnemyBullets, b => b.Kind == BulletKind.Rice && b.Brake > 0);
        Assert.Contains(mid.EnemyBullets, b => b.Kind == BulletKind.Circle && b.Accel > 0 && (b.Vx > 1.2 || b.Vx < -1.2));
        Assert.All(mid.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // 一非「径向结丝」：6 辐减速收束直丝 Rice + 轻弯加速收网毒珠
        BulletManager ns1 = Capture(false, 0, 75);
        Assert.Contains(ns1.EnemyBullets, b => b.Kind == BulletKind.Rice && b.Brake > 0);
        Assert.Contains(ns1.EnemyBullets, b => b.Kind == BulletKind.Circle && b.TurnRate != 0 && b.Accel > 0);
        Assert.All(ns1.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // 二非「双螯咬合」：左右螯慢起加速弧爪 Scale + 换位减速露珠 Circle
        BulletManager ns2 = Capture(false, 1, 70);
        Assert.Contains(ns2.EnemyBullets, b => b.Kind == BulletKind.Scale && b.TurnRate != 0 && b.Accel > 0);
        Assert.Contains(ns2.EnemyBullets, b => b.Kind == BulletKind.Circle && b.Brake > 0);
        Assert.All(ns2.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // 三非「滑行尾迹拉丝」：先横滑留银丝珠再加速抽射（Accel > 0）+ 停步减速大玉 Big
        BulletManager ns3 = Capture(false, 2, 70);
        Assert.Contains(ns3.EnemyBullets, b => b.Kind == BulletKind.Rice && b.Accel > 0);
        Assert.Contains(ns3.EnemyBullets, b => b.Kind == BulletKind.Big && b.Brake > 0);
    }

    [Fact]
    public void SilkTrailNonSpellDoesNotLeakAfterBombCancel()
    {
        BossEntity arachne = StageCatalog.Stage1().CreateBoss!.Invoke();
        var bullets = new BulletManager();
        arachne.Entering = false;
        arachne.ArmCombat(0);
        arachne.SpellCards.Clear();
        arachne.LastSpell = null;
        arachne.NonSpellTimeoutFrames = 0;
        arachne.CurrentSpellIndex = 2;
        arachne.Phase = BossPhase.NonSpell;
        arachne.NonSpellTimer = 0;

        for (int f = 0; f < 28; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            arachne.Update(Dt, bullets, 288.0, PlayerY);
            bullets.Compact();
        }

        Assert.True(bullets.EnemyAlive > 0);
        bullets.CancelAllEnemyBullets(288.0, PlayerY);

        for (int f = 0; f < 50; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            bullets.Compact();
        }

        Assert.Equal(0, bullets.EnemyAlive);
    }
}
