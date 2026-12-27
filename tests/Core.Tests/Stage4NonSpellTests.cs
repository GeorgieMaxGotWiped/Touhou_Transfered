using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage4NonSpellTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void ScarfAndSadanHaveAllNonSpellsWired()
    {
        StageTimeline timeline = StageCatalog4.Stage4();
        BossEntity scarf = timeline.CreateMidBoss!.Invoke();
        BossEntity sadan = timeline.CreateBoss!.Invoke();

        Assert.Equal((NonSpellPattern)Stage4Spells.ScarfNonSpell, scarf.NonSpellFunc);
        Assert.True(sadan.NonSpellFuncs.ContainsKey(0));
        Assert.True(sadan.NonSpellFuncs.ContainsKey(1));
        Assert.True(sadan.NonSpellFuncs.ContainsKey(2));
        Assert.Equal((NonSpellPattern)Stage4Spells.SadanNonSpell1, sadan.NonSpellFuncs[0]);
        Assert.Equal((NonSpellPattern)Stage4Spells.SadanNonSpell2, sadan.NonSpellFuncs[1]);
        Assert.Equal((NonSpellPattern)Stage4Spells.SadanNonSpell3, sadan.NonSpellFuncs[2]);
    }

    [Theory]
    [InlineData(true, 0, 2400)]
    [InlineData(false, 0, 2400)]
    [InlineData(false, 1, 2400)]
    [InlineData(false, 2, 2400)]
    public void Stage4NonSpellsAreFairNativeUntintedAndHaveNoSafeSpots(bool midBoss, int index, int frames)
    {
        StageTimeline timeline = StageCatalog4.Stage4();
        BossEntity boss = (midBoss ? timeline.CreateMidBoss : timeline.CreateBoss)!.Invoke();
        var bullets = new BulletManager();
        boss.Entering = false;
        boss.ArmCombat(0);
        boss.SpellCards.Clear();
        boss.LastSpell = null;
        boss.NonSpellTimeoutFrames = 0;
        boss.CurrentSpellIndex = index;
        boss.Phase = BossPhase.NonSpell;
        boss.NonSpellTimer = 0;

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
            boss.Update(Dt, bullets, 288.0, PlayerY);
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

                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 8.0)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius + 8.0))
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

        string tag = midBoss ? "Scarf MidBoss" : $"Sadan NonSpell {index}";
        Assert.True(nativeOnly, $"{tag} used tint or custom sprite.");
        Assert.True(smallHitboxPreserved, $"{tag} had small bullet radius > 2.6.");
        Assert.InRange(peakActive, 45, 300);
        Assert.True(maxSpeedAtPlayer <= 3.90, $"{tag} maxSpeedAtPlayer={maxSpeedAtPlayer:F2}");
        int missedCount = threatened.Count(hit => !hit);
        string missedSample = string.Join(",", Enumerable.Range(0, positions).Where(i => !threatened[i]).Take(15).Select(i => 32 + 2 * i));
        Assert.True(threatened.All(hit => hit), $"{tag} left {missedCount}/257 safe spots at y={PlayerY} (e.g. x={missedSample}).");
        Assert.True(reachable.Any(open => open), $"{tag} had no reachable path.");
        Assert.True(reachableComfy.Any(open => open), $"{tag} had no +8px comfy path.");
    }

    [Fact]
    public void Stage4FourNonSpellsHaveDistinctOriginalThemesAndExceedStage1()
    {
        BulletManager Capture(bool midBoss, int index, int frames)
        {
            StageTimeline tl = StageCatalog4.Stage4();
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

        // Scarf「翻页手稿」：等 Vy 且统一 Ay 竖直加速的水平 Rice 书页线 + 蓄势加速书签矢 Arrow
        BulletManager scarf = Capture(true, 0, 72);
        BulletEntity[] firstPageRow = scarf.EnemyBullets.Where(b => b.Kind == BulletKind.Rice).Take(8).ToArray();
        Assert.Equal(8, firstPageRow.Length);
        double refVy = firstPageRow[0].Vy;
        Assert.All(firstPageRow, b =>
        {
            Assert.True(b.Ay > 2.0);
            Assert.InRange(b.Vy, refVy - 1e-6, refVy + 1e-6);
        });
        Assert.Contains(scarf.EnemyBullets, b => b.Kind == BulletKind.Arrow && b.Accel > 0);
        Assert.All(scarf.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // Sadan 一非「陶俑方盾推进」：多组 4 粒高速突进再齐刹（Brake > 0）盾兵横排 + 盾隙斜刺长矛
        BulletManager s1 = Capture(false, 0, 42);
        int circleCount = s1.EnemyBullets.Count(b => b.Kind == BulletKind.Circle && b.Brake > 0);
        Assert.True(circleCount >= 12 && circleCount % 12 == 0);
        Assert.Contains(s1.EnemyBullets, b => b.Kind == BulletKind.Arrow && b.Accel > 0);
        Assert.All(s1.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // Sadan 二非「巨像棱角脉动」：正六边形急刹/加速脉动（多于 1 种速率的 24 枚 Scale）+ 左右壁重力重玉
        BulletManager s2 = Capture(false, 1, 65);
        int hexSpeedLevels = s2.EnemyBullets
            .Where(b => b.Kind == BulletKind.Scale)
            .Select(b => Math.Round(Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy), 2))
            .Distinct()
            .Count();
        Assert.True(hexSpeedLevels >= 2, "Rigid hexagon pulse must use non-uniform radial speeds");
        Assert.Contains(s2.EnemyBullets, b => b.Kind == BulletKind.Big && b.Ay > 1.0);
        Assert.All(s2.EnemyBullets, b => Assert.True(HasVariableSpeed(b)));

        // Sadan 三非「死灵王座礼剑 × 折光星流」：V 翼礼剑 Knife + 先刹再 33° 内折加速星流（34 帧后倾角切换）
        BulletManager s3 = Capture(false, 2, 100);
        Assert.Contains(s3.EnemyBullets, b => b.Kind == BulletKind.Knife && HasVariableSpeed(b));
        Assert.Contains(s3.EnemyBullets, b => b.Kind == BulletKind.Circle && b.Age >= 34 && b.Accel > 0);

        // 四面关底速度高于一面关底
        double MaxSpeedNearPlayer(BossEntity boss)
        {
            var bm = new BulletManager();
            boss.Entering = false;
            boss.ArmCombat(0);
            boss.SpellCards.Clear();
            boss.LastSpell = null;
            boss.NonSpellTimeoutFrames = 0;
            boss.CurrentSpellIndex = 0;
            boss.Phase = BossPhase.NonSpell;
            double maxSpd = 0.0;
            for (int f = 0; f < 1200; f++)
            {
                bm.Update(Dt, 288.0, PlayerY);
                boss.Update(Dt, bm, 288.0, PlayerY);
                foreach (BulletEntity b in bm.EnemyBullets)
                {
                    if (b.Alive && Math.Abs(b.Y - PlayerY) <= 16.0)
                        maxSpd = Math.Max(maxSpd, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy));
                }
            }
            return maxSpd;
        }

        Assert.True(MaxSpeedNearPlayer(StageCatalog4.Stage4().CreateBoss!.Invoke()) >
                    MaxSpeedNearPlayer(StageCatalog.Stage1().CreateBoss!.Invoke()));
    }

    [Theory]
    [InlineData(true, 0, 20)]
    [InlineData(false, 1, 64)]
    [InlineData(false, 2, 60)]
    public void OnUpdateNonSpellsDoNotLeakAfterBombCancel(bool midBoss, int index, int cancelAtFrame)
    {
        StageTimeline tl = StageCatalog4.Stage4();
        BossEntity sadan = (midBoss ? tl.CreateMidBoss : tl.CreateBoss)!.Invoke();
        var bullets = new BulletManager();
        sadan.Entering = false;
        sadan.ArmCombat(0);
        sadan.SpellCards.Clear();
        sadan.LastSpell = null;
        sadan.NonSpellTimeoutFrames = 0;
        sadan.CurrentSpellIndex = index;
        sadan.Phase = BossPhase.NonSpell;
        sadan.NonSpellTimer = 0;

        for (int f = 0; f < cancelAtFrame; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            sadan.Update(Dt, bullets, 288.0, PlayerY);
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
