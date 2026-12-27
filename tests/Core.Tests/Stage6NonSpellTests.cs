using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage6NonSpellTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void KaemanHasAllFiveNonSpellsWiredAndSequentialPhases()
    {
        StageTimeline timeline = StageCatalog6.Stage6();
        BossEntity kaeman = timeline.CreateBoss!.Invoke();

        Assert.Equal(48000, kaeman.MaxHp);
        Assert.Equal(5, kaeman.SpellCards.Count);
        Assert.Equal((NonSpellPattern)Stage6Spells.NonSpell1, kaeman.NonSpellFuncs[0]);
        Assert.Equal((NonSpellPattern)Stage6Spells.NonSpell2, kaeman.NonSpellFuncs[1]);
        Assert.Equal((NonSpellPattern)Stage6Spells.NonSpell3, kaeman.NonSpellFuncs[2]);
        Assert.Equal((NonSpellPattern)Stage6Spells.NonSpell4, kaeman.NonSpellFuncs[3]);
        Assert.Equal((NonSpellPattern)Stage6Spells.NonSpell5, kaeman.NonSpellFuncs[4]);
        Assert.All(kaeman.SpellCards, card => Assert.False(card.DirectNext));

        // 练习模式各符卡保持 4800 血（终仪 10400 血）
        for (int i = 0; i < 5; i++)
        {
            BossEntity practice = StageCatalog.BuildPracticeBoss(timeline.CreateBoss!, i);
            double floor = practice.RingThresholds()!.Value.SpTo;
            Assert.Equal(4800, practice.Hp - floor, 6);
        }
        BossEntity lastPractice = StageCatalog.BuildPracticeBoss(timeline.CreateBoss!, 5);
        Assert.True(lastPractice.IsLastSpellActive());
        Assert.Equal(10400, lastPractice.Hp, 6);
    }

    [Theory]
    [InlineData(0, 2400)]
    [InlineData(1, 2400)]
    [InlineData(2, 2400)]
    [InlineData(3, 2400)]
    [InlineData(4, 2400)]
    public void Stage6NonSpellsAreFairNativeUntintedAndHaveNoSafeSpots(int index, int frames)
    {
        StageTimeline timeline = StageCatalog6.Stage6();
        BossEntity boss = timeline.CreateBoss!.Invoke();
        var bullets = new BulletManager();
        boss.Entering = false;
        boss.X = 288.0;
        boss.Y = 118.0;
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
        var reachableMargin = new bool[positions];
        var nextMargin = new bool[positions];
        var threatened = new bool[positions];
        reachable[positions / 2] = true;
        reachableMargin[positions / 2] = true;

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
                nextMargin[i] = reachableMargin[i] || (i > 0 && reachableMargin[i - 1]) || (i + 1 < positions && reachableMargin[i + 1]);
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;

                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;

                if (b.Kind is not (BulletKind.Big or BulletKind.Laser) && b.Radius > 2.5)
                    smallHitboxPreserved = false;

                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 5.0)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius + 5.0))
                            nextMargin[i] = false;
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
            (reachableMargin, nextMargin) = (nextMargin, reachableMargin);
        }

        string tag = $"Kaeman NonSpell {index + 1}";
        Assert.True(nativeOnly, $"{tag} used tint or custom sprite.");
        Assert.True(smallHitboxPreserved, $"{tag} had small bullet radius > 2.5.");
        Assert.InRange(peakActive, 110, 360);
        Assert.InRange(maxSpeedAtPlayer, 3.30, 4.65);
        int missedCount = threatened.Count(hit => !hit);
        string missedSample = string.Join(",", Enumerable.Range(0, positions).Where(i => !threatened[i]).Take(15).Select(i => 32 + 2 * i));
        Assert.True(threatened.All(hit => hit), $"{tag} left {missedCount}/257 safe spots at y={PlayerY} (e.g. x={missedSample}).");
        Assert.True(reachable.Any(open => open), $"{tag} had no reachable path (peak={peakActive}, maxSpd={maxSpeedAtPlayer:F2}).");
        Assert.True(reachableMargin.Any(open => open), $"{tag} had no +5px margin reachable path (peak={peakActive}, maxSpd={maxSpeedAtPlayer:F2}).");
    }

    [Fact]
    public void Stage6NonSpellsHaveDistinctKinematicsAndExceedStage4()
    {
        BulletManager Capture(BossEntity boss, int index, int frames)
        {
            var bm = new BulletManager();
            boss.Entering = false;
            boss.X = 288.0;
            boss.Y = 118.0;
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

        static bool HasDynamicKinematics(BulletEntity b) =>
            b.Accel > 0 || b.Brake > 0 || b.Ay != 0 || b.TurnFrames > 0 || b.BounceLeft > 0 || b.OnUpdate != null;

        BossEntity Kaeman() => StageCatalog6.Stage6().CreateBoss!.Invoke();

        // 一非：双向限时弯弧减速 Scale + big24 翼重玉
        BulletManager n1 = Capture(Kaeman(), 0, 100);
        Assert.Contains(n1.EnemyBullets, b => b.Kind == BulletKind.Scale && b.TurnFrames > 0 && b.Brake > 0);
        Assert.Contains(n1.EnemyBullets, b => b.Kind == BulletKind.Big && b.SlotOverride == "big24" && b.Brake > 0);
        Assert.All(n1.EnemyBullets, b => Assert.True(HasDynamicKinematics(b)));

        // 二非：五芒星速度调制慢启加速 Rice + 重力金色环玉 g02_00
        BulletManager n2 = Capture(Kaeman(), 1, 60);
        int riceSpeeds = n2.EnemyBullets
            .Where(b => b.Kind == BulletKind.Rice)
            .Select(b => Math.Round(Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy), 2))
            .Distinct()
            .Count();
        Assert.True(riceSpeeds >= 3, "Pentagram ring must have modulated speeds.");
        Assert.Contains(n2.EnemyBullets, b => b.Kind == BulletKind.Circle && b.SlotOverride == "g02_00" && b.Ay > 1.0);
        Assert.All(n2.EnemyBullets, b => Assert.True(HasDynamicKinematics(b)));

        // 三非：双翼弯曲减速鳞带 Scale + 加速龙牙 Arrow
        BulletManager n3 = Capture(Kaeman(), 2, 65);
        Assert.Contains(n3.EnemyBullets, b => b.Kind == BulletKind.Scale && b.TurnFrames > 0 && b.Brake > 0);
        Assert.Contains(n3.EnemyBullets, b => b.Kind == BulletKind.Arrow && b.Accel > 0);
        Assert.All(n3.EnemyBullets, b => Assert.True(HasDynamicKinematics(b)));

        // 四非：定型折返加速 Knife + 墙面反弹 g02_00 紫环玉
        BulletManager n4 = Capture(Kaeman(), 3, 60);
        Assert.Contains(n4.EnemyBullets, b => b.Kind == BulletKind.Knife && b.Age >= 28 && b.Accel > 0);
        Assert.Contains(n4.EnemyBullets, b => b.Kind == BulletKind.Circle && b.SlotOverride == "g02_00" && (b.BounceLeft > 0 || b.Brake > 0));

        // 五非：高密双旋减速轻弯 Rice + 加速 big24 重玉
        BulletManager n5 = Capture(Kaeman(), 4, 60);
        Assert.Contains(n5.EnemyBullets, b => b.Kind == BulletKind.Rice && b.TurnFrames > 0 && b.Brake > 0);
        Assert.Contains(n5.EnemyBullets, b => b.Kind == BulletKind.Big && b.SlotOverride == "big24" && b.Accel > 0);
        Assert.All(n5.EnemyBullets, b => Assert.True(HasDynamicKinematics(b)));

        double MaxSpeedNearPlayer(BossEntity boss, int index)
        {
            var bm = new BulletManager();
            boss.Entering = false;
            boss.X = 288.0;
            boss.Y = 118.0;
            boss.ArmCombat(0);
            boss.SpellCards.Clear();
            boss.LastSpell = null;
            boss.NonSpellTimeoutFrames = 0;
            boss.CurrentSpellIndex = index;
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

        double sadanMax = MaxSpeedNearPlayer(StageCatalog4.Stage4().CreateBoss!.Invoke(), 0);
        double kaemanMax = MaxSpeedNearPlayer(Kaeman(), 4);
        Assert.True(kaemanMax > sadanMax, $"Kaeman N5 max speed ({kaemanMax:F2}) should exceed Sadan N1 ({sadanMax:F2}).");
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(1, 50)]
    [InlineData(2, 45)]
    [InlineData(3, 18)]
    [InlineData(4, 30)]
    public void OnUpdateNonSpellsDoNotLeakAfterBombCancel(int index, int cancelAtFrame)
    {
        BossEntity boss = StageCatalog6.Stage6().CreateBoss!.Invoke();
        var bullets = new BulletManager();
        boss.Entering = false;
        boss.X = 288.0;
        boss.Y = 118.0;
        boss.ArmCombat(0);
        boss.SpellCards.Clear();
        boss.LastSpell = null;
        boss.NonSpellTimeoutFrames = 0;
        boss.CurrentSpellIndex = index;
        boss.Phase = BossPhase.NonSpell;
        boss.NonSpellTimer = 0;

        for (int f = 0; f < cancelAtFrame; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            boss.Update(Dt, bullets, 288.0, PlayerY);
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
