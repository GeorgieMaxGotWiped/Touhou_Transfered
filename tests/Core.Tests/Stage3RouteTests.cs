using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage3RouteTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void FullRouteRetreatsCleanlyWithoutBottomLeakAndEscalatesOverStage2()
    {
        StageTimeline timeline = StageCatalog3.Stage3();
        Assert.True(timeline.SkipMidBossDialogue);
        Assert.False(timeline.DismissEnemiesOnBossSpawn);
        Assert.True(timeline.AnchorPostWavesAfterDialogue);

        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        var director = new StageDirector(timeline);
        director.Start(enemies);

        int lastIntroActiveFrame = 0;
        int peakIntroBullets = 0;
        double maxBulletSpeedAtPlayer = 0.0;
        double minBulletSpeedSeen = double.MaxValue;
        double maxBulletSpeedSeen = 0.0;
        bool bossSpawned = false;

        for (int frame = 1; frame <= 6500; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            enemies.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();

            foreach (EnemyEntity enemy in enemies.ActiveEnemies)
            {
                if (!enemy.Alive)
                    continue;
                Assert.True(enemy.Y <= EnemyEntity.AreaHeight,
                    $"Enemy {enemy.GetType().Name} leaked to bottom Y={enemy.Y:F1} at frame {frame}");
                if (director.Phase == StagePhase.Intro)
                    lastIntroActiveFrame = frame;
            }

            if (director.Phase == StagePhase.Intro)
                peakIntroBullets = Math.Max(peakIntroBullets, bullets.EnemyAlive);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                Assert.Null(b.SpriteTint);
                Assert.False(b.ModulateAtlasWithColor);
                Assert.False(b.HasCustomSprite);
                double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                minBulletSpeedSeen = Math.Min(minBulletSpeedSeen, spd);
                maxBulletSpeedSeen = Math.Max(maxBulletSpeedSeen, spd);
                if (Math.Abs(b.Y - PlayerY) <= 16.0)
                    maxBulletSpeedAtPlayer = Math.Max(maxBulletSpeedAtPlayer, spd);
            }

            StageSignal signal = director.Tick(enemies, midBossAlive: false, bossAlive: false);
            if (signal == StageSignal.MidBossSpawn)
            {
                int gapBeforeMid = StageCatalog3.MidBossAppearFrame - lastIntroActiveFrame;
                Assert.True(gapBeforeMid >= 90,
                    $"Expected >=90f breath window before MidBoss, got {gapBeforeMid}f (last active {lastIntroActiveFrame})");
                Assert.True(enemies.IsCleared(), "Intro enemies should all retreat cleanly before MidBossSpawn");
            }
            else if (signal == StageSignal.BossSpawn)
            {
                bossSpawned = true;
                break;
            }
        }

        Assert.True(bossSpawned, "Stage 3 route should reach BossSpawn cleanly");
        Assert.True(director.PostWavesCleared(), "Post-midboss waves should all retreat cleanly before BossSpawn");
        Assert.InRange(peakIntroBullets, 30, 380);
        Assert.True(minBulletSpeedSeen <= 1.65, $"Expected slow terrain bullets <= 1.65, min was {minBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedSeen >= 4.00, $"Expected fast Stage 3 bullets >= 4.00, max was {maxBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedAtPlayer <= 4.6, $"Too fast bullet near player: {maxBulletSpeedAtPlayer:F2}");

        // 后半道中末尾存在 >= 75 帧静默收点窗
        var postEnemies = new EnemyManager();
        var postBullets = new BulletManager();
        EnemyWave[] postWaves = timeline.BuildPostWaves(postEnemies, 0);
        int lastPostActiveFrame = 0;
        for (int f = 1; f <= StageCatalog3.PostStageDurationFrames; f++)
        {
            postBullets.Update(Dt, PlayerX, PlayerY);
            postEnemies.Update(Dt, postBullets, PlayerX, PlayerY);
            foreach (EnemyEntity enemy in postEnemies.ActiveEnemies)
            {
                if (!enemy.Alive)
                    continue;
                Assert.True(enemy.Y <= EnemyEntity.AreaHeight);
                lastPostActiveFrame = f;
            }
        }
        Assert.True(postWaves.All(w => w.AllDead), "All post waves must clear before Bonzo arrives");
        int gapBeforeBoss = StageCatalog3.PostStageDurationFrames - lastPostActiveFrame;
        Assert.True(gapBeforeBoss >= 75,
            $"Expected >=75f quiet glide window before Bonzo, got {gapBeforeBoss}f (last active {lastPostActiveFrame})");
    }

    [Fact]
    public void Stage3HasHigherDensityThanStage2WithSingleShapeAndTacticalCancel()
    {
        int CountEnemies(StageTimeline tl)
        {
            var em = new EnemyManager();
            tl.BuildIntroWaves(em);
            tl.BuildPostWaves(em, 0);
            return em.TimedWaves.Sum(w => w.Wave.Enemies.Count);
        }

        int stage2Count = CountEnemies(StageCatalog2.Stage2());
        StageTimeline timeline = StageCatalog3.Stage3();
        var enemies = new EnemyManager();
        timeline.BuildIntroWaves(enemies);
        timeline.BuildPostWaves(enemies, 0);

        var allEnemies = new List<EnemyEntity>();
        foreach ((int _, EnemyWave wave) in enemies.TimedWaves)
            allEnemies.AddRange(wave.Enemies);

        Assert.True(allEnemies.Count > stage2Count,
            $"Stage 3 should exceed Stage 2 density ({allEnemies.Count} vs {stage2Count})");

        foreach (EnemyEntity enemy in allEnemies)
        {
            switch (enemy)
            {
                case CatacombUndead undead:
                    Assert.Equal(EnemyDeathCancelMode.None, undead.DeathCancelMode);
                    Assert.Equal(1, undead.PowerDropCount);
                    break;
                case CatacombLancer lancer:
                    Assert.Equal(EnemyDeathCancelMode.None, lancer.DeathCancelMode);
                    Assert.Equal(1, lancer.PowerDropCount);
                    break;
                case TombSoulSpirit soul:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, soul.DeathCancelMode);
                    Assert.Equal(3, soul.PowerDropCount);
                    break;
                case CatacombCaster caster:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, caster.DeathCancelMode);
                    Assert.Equal(4, caster.PowerDropCount);
                    break;
                case CryptSkeletonWarden warden:
                    Assert.Equal(EnemyDeathCancelMode.OwnedAndRadius, warden.DeathCancelMode);
                    Assert.Equal(6, warden.PowerDropCount);
                    break;
                default:
                    Assert.Fail($"Unexpected Stage 3 enemy type: {enemy.GetType().Name}");
                    break;
            }
        }

        // Act 6 双 CryptSkeletonWarden 错拍开火校验
        var haloWardens = allEnemies
            .OfType<CryptSkeletonWarden>()
            .Where(w => w.GuardPattern == SkeletonPattern.CatacombHaloWarden)
            .ToArray();
        Assert.Equal(2, haloWardens.Length);
        Assert.NotEqual(haloWardens[0].ShootTimer, haloWardens[1].ShootTimer);

        // 单发整队弹链严格只发 1 轮弹（2 珠）
        int chainBullets = AssertSingleShapeAndBounds(
            new CatacombUndead(-28, 64, UndeadTrack.ArcSweep, UndeadShot.ChainAimedPair, initialShootDelay: 22, maxShots: 1),
            BulletKind.Circle, expectOwner: false);
        Assert.Equal(2, chainBullets);

        AssertSingleShapeAndBounds(new CatacombUndead(120, -26, UndeadTrack.DiveAndUturn, UndeadShot.Aimed5Way), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new CatacombUndead(120, -26, UndeadTrack.DiveAndUturn, UndeadShot.GraveRain, seed: 42), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new CatacombLancer(-26, 74, LancerShot.SingleKnifeChain), BulletKind.Knife, expectOwner: false);
        AssertSingleShapeAndBounds(new CatacombLancer(-26, 74, LancerShot.TwinArcCurtain), BulletKind.Scale, expectOwner: false);
        AssertSingleShapeAndBounds(new TombSoulSpirit(108, -34, TombSpiritShot.OddEvenKnife56), BulletKind.Knife, expectOwner: true);
        AssertSingleShapeAndBounds(new TombSoulSpirit(288, -34, TombSpiritShot.RingSnapDelay), BulletKind.Arrow, expectOwner: true);
        AssertSingleShapeAndBounds(new CatacombCaster(144, -36, CasterShot.RitualVolley), BulletKind.Circle, expectOwner: true);
        AssertSingleShapeAndBounds(new CatacombCaster(120, -36, CasterShot.WallEchoRitual), BulletKind.Rice, expectOwner: true);
        AssertSingleShapeAndBounds(new CryptSkeletonWarden(288, -42, SkeletonPattern.BoneSpiralBurst), BulletKind.Scale, expectOwner: true);
        AssertSingleShapeAndBounds(new CryptSkeletonWarden(156, -42, SkeletonPattern.CatacombHaloWarden), BulletKind.Big, expectOwner: true);

        // TombSoulSpirit (SteppedBurst4)：4 拍加速爆发（2.70 -> 3.25 -> 3.80 -> 4.35）
        var burstSoul = new TombSoulSpirit(156, -34, TombSpiritShot.SteppedBurst4, stayFrames: 160, initialShootDelay: 10);
        var bm = new BulletManager();
        var em = new EnemyManager();
        em.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { burstSoul }));
        for (int f = 1; f <= 80; f++)
        {
            bm.Update(Dt, PlayerX, PlayerY);
            em.Update(Dt, bm, PlayerX, PlayerY);
        }
        double[] burstSpeeds = bm.EnemyBullets
            .Select(b => Math.Round(Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy), 2))
            .Distinct()
            .OrderBy(s => s)
            .ToArray();
        Assert.Equal(new[] { 2.70, 3.25, 3.80, 4.35 }, burstSpeeds);
    }

    private static int AssertSingleShapeAndBounds(Stage3ScriptedEnemy enemy, BulletKind expectedKind, bool expectOwner)
    {
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { enemy }));

        int seenBullets = 0;
        for (int f = 1; f <= 500; f++)
        {
            int before = bullets.EnemyBullets.Count;
            bullets.Update(Dt, PlayerX, PlayerY);
            manager.Update(Dt, bullets, PlayerX, PlayerY);

            for (int i = before; i < bullets.EnemyBullets.Count; i++)
            {
                BulletEntity b = bullets.EnemyBullets[i];
                seenBullets++;
                Assert.Equal(expectedKind, b.Kind);
                Assert.InRange(enemy.X, 18.0, EnemyEntity.AreaWidth - 18.0);
                Assert.InRange(enemy.Y, 14.0, 420.0);
                if (expectOwner)
                    Assert.Equal(enemy.Id, b.OwnerId);
            }
        }

        Assert.True(seenBullets > 0, $"{enemy.GetType().Name} should emit bullets");
        return seenBullets;
    }

    [Fact]
    public void RingSnapDelayIsBombSafeAndCasterRitualsWorkProperly()
    {
        // 1) RingSnapDelay：刹停 -> 锁角加速 且 Bomb 消弹安全
        AssertShapeThenMoveAndCancel(
            () => new TombSoulSpirit(288, -34, TombSpiritShot.RingSnapDelay, anchorY: 112, stayFrames: 140, initialShootDelay: 6),
            holdCheckFrame: 18, launchCheckFrame: 42);

        // 2) CatacombCaster (RitualVolley)：匀减速至下限 1.75
        var ritualCaster = new CatacombCaster(288, -36, CasterShot.RitualVolley, anchorY: 120, stayFrames: 120, initialShootDelay: 6);
        var rm = new EnemyManager();
        var rb = new BulletManager();
        rm.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { ritualCaster }));
        for (int f = 1; f <= 95; f++)
        {
            rb.Update(Dt, PlayerX, PlayerY);
            rm.Update(Dt, rb, PlayerX, PlayerY);
        }
        Assert.Contains(rb.EnemyBullets, b => b.Alive && Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) <= 1.80);

        // 3) CatacombCaster (WallEchoRitual)：侧墙单次反弹
        var wallCaster = new CatacombCaster(120, -36, CasterShot.WallEchoRitual, anchorY: 128, stayFrames: 120, initialShootDelay: 6);
        var wm = new EnemyManager();
        var wb = new BulletManager();
        wm.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { wallCaster }));

        bool sawBouncedRight = false;
        for (int f = 1; f <= 200; f++)
        {
            wb.Update(Dt, PlayerX, PlayerY);
            wm.Update(Dt, wb, PlayerX, PlayerY);
            foreach (BulletEntity b in wb.EnemyBullets)
            {
                if (b.Alive && b.BounceLeft == 0 && b.Vx > 0.5)
                    sawBouncedRight = true;
            }
        }
        Assert.True(sawBouncedRight, "Left CatacombCaster WallEchoRitual rice bullets should bounce off the left wall");
    }

    private static void AssertShapeThenMoveAndCancel(Func<Stage3ScriptedEnemy> makeEnemy,
                                                   int holdCheckFrame, int launchCheckFrame)
    {
        Stage3ScriptedEnemy enemy = makeEnemy();
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { enemy }));

        bool sawHoldZeroSpeed = false;
        bool sawAcceleratedAfterHold = false;
        int firedAt = -1;

        for (int f = 1; f <= 160; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            manager.Update(Dt, bullets, PlayerX, PlayerY);
            if (firedAt < 0 && bullets.EnemyAlive > 0)
                firedAt = f;

            if (firedAt > 0)
            {
                int age = f - firedAt;
                double maxSpd = bullets.EnemyBullets
                    .Where(b => b.Alive)
                    .Select(b => Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy))
                    .DefaultIfEmpty(0.0)
                    .Max();
                if (age == holdCheckFrame && maxSpd < 0.05)
                    sawHoldZeroSpeed = true;
                if (age == launchCheckFrame && maxSpd > 1.2)
                    sawAcceleratedAfterHold = true;
            }
        }

        Assert.True(sawHoldZeroSpeed, $"{enemy.GetType().Name} should pause bullets in formation");
        Assert.True(sawAcceleratedAfterHold, $"{enemy.GetType().Name} should accelerate bullets after hold");

        Stage3ScriptedEnemy enemy2 = makeEnemy();
        var m2 = new EnemyManager();
        var b2 = new BulletManager();
        m2.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { enemy2 }));
        int fired2 = -1;
        for (int f = 1; f <= 120; f++)
        {
            b2.Update(Dt, PlayerX, PlayerY);
            m2.Update(Dt, b2, PlayerX, PlayerY);
            if (fired2 < 0 && b2.EnemyAlive > 0)
                fired2 = f;
            if (fired2 > 0 && f - fired2 == holdCheckFrame)
            {
                b2.CancelAllEnemyBullets();
                break;
            }
        }
        Assert.True(fired2 > 0);
        for (int f = 0; f < 50; f++)
            b2.Update(Dt, PlayerX, PlayerY);
        Assert.Equal(0, b2.EnemyAlive);
        Assert.All(b2.EnemyBullets, b => Assert.False(b.Alive && Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) > 0.1));
    }

    [Fact]
    public void WatcherUsesSmoothEntryAndTimeoutFliesOffScreenBeforeDefeated()
    {
        StageTimeline timeline = StageCatalog3.Stage3();
        BossEntity watcher = timeline.CreateMidBoss!.Invoke();
        var bullets = new BulletManager();

        Assert.True(watcher.SmoothEntry);
        Assert.Equal(42, watcher.EntryTimer);
        for (int f = 0; f < 42; f++)
        {
            watcher.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.False(watcher.Entering);
        Assert.Equal(BossPhase.NonSpell, watcher.Phase);
        Assert.InRange(watcher.Y, 114.9, 115.1);

        // 零伤害跑满非符（26s = 1560 帧）应自动切入展符
        for (int f = 0; f < 26 * 60; f++)
        {
            watcher.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.Equal(BossPhase.Spell, watcher.Phase);
        Assert.True(watcher.Alive);
        Assert.False(watcher.Escaped);
        Assert.InRange(watcher.CountdownSecondsLeft() ?? -1, 31, 32);

        // 零伤害跑满符卡（32s = 1920 帧）后先进入 Escaping 飞离阶段
        for (int f = 0; f < 32 * 60 + 240; f++)
        {
            watcher.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
            if (watcher.Phase == BossPhase.Escaping)
                break;
        }
        Assert.Equal(BossPhase.Escaping, watcher.Phase);
        Assert.True(watcher.Escaped);
        Assert.True(watcher.Alive);
        Assert.False(watcher.CombatEnabled);
        Assert.False(watcher.TakeDamage(500));
        Assert.Null(watcher.CountdownSecondsLeft());

        double startEscapeY = watcher.Y;
        for (int f = 0; f < 80; f++)
        {
            watcher.Update(Dt, bullets, PlayerX, PlayerY);
            if (!watcher.Alive)
                break;
        }
        Assert.True(watcher.Y < startEscapeY);
        Assert.False(watcher.Alive);
        Assert.Equal(BossPhase.Defeated, watcher.Phase);

        // 练习模式下展符超时正常结算击破而非 Escaped
        BossEntity practiceWatcher = StageCatalog3.Stage3().CreateMidBoss!.Invoke();
        practiceWatcher = StageCatalog.MakePractice(StageCatalog3.Stage3(), midBoss: true, cardIndex: 0).CreateBoss!.Invoke();
        Assert.True(practiceWatcher.PracticeMode);
        for (int f = 0; f < 32 * 60 + 150; f++)
            practiceWatcher.Update(Dt, new BulletManager(), PlayerX, PlayerY);
        Assert.False(practiceWatcher.Alive);
        Assert.False(practiceWatcher.Escaped);
    }

    [Fact]
    public void Stage3TitleAndBgmTexturesExistWithBattleDimensions()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        foreach (string file in new[] { "stage3.png", "stage3_bgm.png", "stage3_boss_bgm.png" })
        {
            string path = Path.Combine(repoRoot, "assets", "titles", file);
            Assert.True(File.Exists(path), $"Missing title texture: {path}");
            byte[] header = File.ReadAllBytes(path)[..24];
            int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            Assert.Equal(576, width);
            Assert.Equal(670, height);
        }
    }
}
