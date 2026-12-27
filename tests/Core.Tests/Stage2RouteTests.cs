using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage2RouteTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void FullRouteRetreatsCleanlyWithoutBottomLeakAndRespectsSpeedStratification()
    {
        StageTimeline timeline = StageCatalog2.Stage2();
        Assert.True(timeline.SkipMidBossDialogue);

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

        for (int frame = 1; frame <= 6000; frame++)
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
                int gapBeforeMid = StageCatalog2.MidBossAppearFrame - lastIntroActiveFrame;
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

        Assert.True(bossSpawned, "Stage 2 route should reach BossSpawn cleanly");
        Assert.True(director.PostWavesCleared(), "Post-midboss waves should all retreat cleanly before BossSpawn");
        Assert.InRange(peakIntroBullets, 20, 320);
        Assert.True(minBulletSpeedSeen <= 1.70, $"Expected slow terrain bullets <= 1.7, min was {minBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedSeen >= 3.40, $"Expected fast sniper bullets >= 3.4, max was {maxBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedAtPlayer <= 4.2, $"Too fast bullet near player: {maxBulletSpeedAtPlayer:F2}");

        // 单独验证后半道中末尾存在 >= 75 帧静默收点窗
        var postEnemies = new EnemyManager();
        var postBullets = new BulletManager();
        EnemyWave[] postWaves = timeline.BuildPostWaves(postEnemies, 0);
        int lastPostActiveFrame = 0;
        for (int f = 1; f <= StageCatalog2.PostStageDurationFrames; f++)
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
        Assert.True(postWaves.All(w => w.AllDead), "All post waves must clear before Ender Dragon arrives");
        int gapBeforeBoss = StageCatalog2.PostStageDurationFrames - lastPostActiveFrame;
        Assert.True(gapBeforeBoss >= 75,
            $"Expected >=75f quiet glide window before Ender Dragon, got {gapBeforeBoss}f (last active {lastPostActiveFrame})");
    }

    [Fact]
    public void EachStage2EnemyUsesSingleShapeTacticalCancelAndNewPatterns()
    {
        StageTimeline timeline = StageCatalog2.Stage2();
        var enemies = new EnemyManager();
        timeline.BuildIntroWaves(enemies);
        timeline.BuildPostWaves(enemies, 0);

        var allEnemies = new List<EnemyEntity>();
        foreach ((int _, EnemyWave wave) in enemies.TimedWaves)
            allEnemies.AddRange(wave.Enemies);

        Assert.True(allEnemies.Count >= 110, $"Expected Touhou-density minion count >= 110, got {allEnemies.Count}");

        foreach (EnemyEntity enemy in allEnemies)
        {
            switch (enemy)
            {
                case EndMothFairy moth:
                    Assert.Equal(EnemyDeathCancelMode.None, moth.DeathCancelMode);
                    Assert.Equal(1, moth.PowerDropCount);
                    break;
                case EndWingSwooper swoop:
                    Assert.Equal(EnemyDeathCancelMode.None, swoop.DeathCancelMode);
                    Assert.Equal(1, swoop.PowerDropCount);
                    break;
                case VoidSniperSpirit sniper:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, sniper.DeathCancelMode);
                    Assert.Equal(3, sniper.PowerDropCount);
                    break;
                case EndCrystalWisp wisp:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, wisp.DeathCancelMode);
                    Assert.Equal(2, wisp.PowerDropCount);
                    break;
                case ObsidianAnchorGuard guard:
                    Assert.Equal(EnemyDeathCancelMode.OwnedAndRadius, guard.DeathCancelMode);
                    Assert.Equal(6, guard.PowerDropCount);
                    break;
                default:
                    Assert.Fail($"Unexpected Stage 2 enemy type: {enemy.GetType().Name}");
                    break;
            }
        }

        // Act 6 双 EndRingWarden 错拍开火校验
        var ringWardens = allEnemies
            .OfType<ObsidianAnchorGuard>()
            .Where(g => g.GuardPattern == AnchorPattern.EndRingWarden)
            .ToArray();
        Assert.Equal(2, ringWardens.Length);
        Assert.NotEqual(ringWardens[0].ShootTimer, ringWardens[1].ShootTimer);

        // 单发整队弹链严格只发 1 轮弹
        int chainBullets = AssertSingleShapeAndBounds(
            new EndMothFairy(-28, 64, MothTrack.ArcSweep, MothShot.SingleAimed, initialShootDelay: 24, maxShots: 1),
            BulletKind.Circle, expectOwner: false);
        Assert.Equal(1, chainBullets);

        // EndRingWarden 为轻量 8 玉环
        int wardenBullets = AssertSingleShapeAndBounds(
            new ObsidianAnchorGuard(160, -42, AnchorPattern.EndRingWarden, stayFrames: 110, initialShootDelay: 20),
            BulletKind.Big, expectOwner: true);
        Assert.Equal(16, wardenBullets); // 2 轮 × 8 玉

        AssertSingleShapeAndBounds(new EndMothFairy(120, -26, MothTrack.DiveAndUturn, MothShot.Aimed3Way), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new EndMothFairy(120, -26, MothTrack.DiveAndUturn, MothShot.RainScatter, seed: 42), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new EndWingSwooper(-26, 76, SwooperShot.SingleChainAimed), BulletKind.Scale, expectOwner: false);
        AssertSingleShapeAndBounds(new EndWingSwooper(-26, 76, SwooperShot.FixedArcCurtain), BulletKind.Scale, expectOwner: false);
        AssertSingleShapeAndBounds(new VoidSniperSpirit(160, -34, SpiritShot.OddEvenSwitch), BulletKind.Arrow, expectOwner: true);
        AssertSingleShapeAndBounds(new VoidSniperSpirit(288, -34, SpiritShot.ChevronBurst), BulletKind.Arrow, expectOwner: true);
        AssertSingleShapeAndBounds(new ObsidianAnchorGuard(288, -42, AnchorPattern.ObsidianSpinner), BulletKind.Scale, expectOwner: true);
        AssertSingleShapeAndBounds(new EndCrystalWisp(124, 128), BulletKind.Rice, expectOwner: true);

        // VoidSniperSpirit (AimedBurst3Step)：3 拍差速爆发（2.55 -> 3.15 -> 3.75）
        var burstSniper = new VoidSniperSpirit(168, -34, SpiritShot.AimedBurst3Step, stayFrames: 160, initialShootDelay: 10);
        var bm = new BulletManager();
        var em = new EnemyManager();
        em.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { burstSniper }));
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
        Assert.Equal(new[] { 2.55, 3.15, 3.75 }, burstSpeeds);
    }

    private static int AssertSingleShapeAndBounds(Stage2ScriptedEnemy enemy, BulletKind expectedKind, bool expectOwner)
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
    public void ChevronBurstIsBombSafeAndCrystalWispBouncesOffWall()
    {
        AssertShapeThenMoveAndCancel(
            () => new VoidSniperSpirit(288, -34, SpiritShot.ChevronBurst, anchorY: 120, stayFrames: 140, initialShootDelay: 6),
            holdCheckFrame: 19, launchCheckFrame: 42);

        var wisp = new EndCrystalWisp(124, 128, stayFrames: 120, initialShootDelay: 6);
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { wisp }));

        bool sawBouncedRight = false;
        for (int f = 1; f <= 200; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            manager.Update(Dt, bullets, PlayerX, PlayerY);
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (b.Alive && b.BounceLeft == 0 && b.Vx > 0.5)
                    sawBouncedRight = true;
            }
        }
        Assert.True(sawBouncedRight, "Left EndCrystalWisp rice bullets should bounce off the left wall");
    }

    private static void AssertShapeThenMoveAndCancel(Func<Stage2ScriptedEnemy> makeEnemy,
                                                   int holdCheckFrame, int launchCheckFrame)
    {
        Stage2ScriptedEnemy enemy = makeEnemy();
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

        Stage2ScriptedEnemy enemy2 = makeEnemy();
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
    public void MidBossUsesSmoothEntryAndTimeoutFliesOffScreenBeforeDefeated()
    {
        StageTimeline timeline = StageCatalog2.Stage2();
        BossEntity protector = timeline.CreateMidBoss!.Invoke();
        var bullets = new BulletManager();

        Assert.True(protector.SmoothEntry);
        Assert.Equal(42, protector.EntryTimer);
        for (int f = 0; f < 42; f++)
        {
            protector.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.False(protector.Entering);
        Assert.Equal(BossPhase.NonSpell, protector.Phase);
        Assert.InRange(protector.Y, 109.9, 110.1);

        // 零伤害跑满非符（24s = 1440 帧）应自动切入石符
        for (int f = 0; f < 24 * 60; f++)
        {
            protector.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.Equal(BossPhase.Spell, protector.Phase);
        Assert.True(protector.Alive);
        Assert.False(protector.Escaped);
        Assert.InRange(protector.CountdownSecondsLeft() ?? -1, 29, 30);

        // 零伤害跑满石符（30s = 1800 帧）后先进入 Escaping 飞离阶段（无血条、无敌、不可受伤）
        for (int f = 0; f < 30 * 60 + 240; f++)
        {
            protector.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
            if (protector.Phase == BossPhase.Escaping)
                break;
        }
        Assert.Equal(BossPhase.Escaping, protector.Phase);
        Assert.True(protector.Escaped);
        Assert.True(protector.Alive);
        Assert.False(protector.CombatEnabled);
        Assert.False(protector.TakeDamage(500));
        Assert.Null(protector.CountdownSecondsLeft());

        double startEscapeY = protector.Y;
        for (int f = 0; f < 80; f++)
        {
            protector.Update(Dt, bullets, PlayerX, PlayerY);
            if (!protector.Alive)
                break;
        }
        Assert.True(protector.Y < startEscapeY);
        Assert.False(protector.Alive);
        Assert.Equal(BossPhase.Defeated, protector.Phase);

        // 练习模式下石符超时正常结算击破而非 Escaped
        BossEntity practiceProtector = StageCatalog2.Practice(midBoss: true, cardIndex: 0).CreateBoss!.Invoke();
        Assert.True(practiceProtector.PracticeMode);
        for (int f = 0; f < 30 * 60 + 150; f++)
            practiceProtector.Update(Dt, new BulletManager(), PlayerX, PlayerY);
        Assert.False(practiceProtector.Alive);
        Assert.False(practiceProtector.Escaped);
    }

    [Fact]
    public void Stage2TitleAndBgmTexturesExistWithBattleDimensions()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        foreach (string file in new[] { "stage2.png", "stage2_bgm.png", "stage2_boss_bgm.png" })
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
