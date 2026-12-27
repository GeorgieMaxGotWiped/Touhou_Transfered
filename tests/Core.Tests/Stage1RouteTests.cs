using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage1RouteTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void FullRouteRetreatsCleanlyWithBreathWindowsAndGentlerProfileThanStage2()
    {
        StageTimeline timeline = StageCatalog.Stage1();
        Assert.Equal(1, timeline.StageNum);
        Assert.True(timeline.SkipMidBossDialogue);
        Assert.True(timeline.AnchorPostWavesAfterDialogue);
        Assert.False(timeline.DismissEnemiesOnBossSpawn);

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
                if (spd > 0.01)
                {
                    minBulletSpeedSeen = Math.Min(minBulletSpeedSeen, spd);
                    maxBulletSpeedSeen = Math.Max(maxBulletSpeedSeen, spd);
                }
                if (Math.Abs(b.Y - PlayerY) <= 16.0)
                    maxBulletSpeedAtPlayer = Math.Max(maxBulletSpeedAtPlayer, spd);
            }

            StageSignal signal = director.Tick(enemies, midBossAlive: false, bossAlive: false);
            if (signal == StageSignal.MidBossSpawn)
            {
                int gapBeforeMid = StageCatalog.MidBossAppearFrame - lastIntroActiveFrame;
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

        Assert.True(bossSpawned, "Stage 1 route should reach BossSpawn cleanly");
        Assert.True(director.PostWavesCleared(), "Post-midboss waves should all retreat cleanly before BossSpawn");
        Assert.InRange(peakIntroBullets, 15, 240);
        Assert.True(minBulletSpeedSeen <= 1.65, $"Expected slow web terrain bullets <= 1.65, min was {minBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedSeen >= 2.95, $"Expected fast sniper bullets >= 2.95, max was {maxBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedAtPlayer <= 3.50, $"Stage 1 bullet near player exceeded ceiling: {maxBulletSpeedAtPlayer:F2}");

        // 单独验证后半道中末尾存在 >= 75 帧静默滑行窗
        var postEnemies = new EnemyManager();
        var postBullets = new BulletManager();
        EnemyWave[] postWaves = timeline.BuildPostWaves(postEnemies, 0);
        int lastPostActiveFrame = 0;
        for (int f = 1; f <= StageCatalog.PostStageDurationFrames; f++)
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
        Assert.True(postWaves.All(w => w.AllDead), "All post waves must clear before final Arachne arrives");
        int gapBeforeBoss = StageCatalog.PostStageDurationFrames - lastPostActiveFrame;
        Assert.True(gapBeforeBoss >= 75,
            $"Expected >=75f quiet glide window before final Arachne, got {gapBeforeBoss}f (last active {lastPostActiveFrame})");

        // 一面道中敌机数量严格低于二面，维持 Stage1 < Stage2 难度梯度
        int stage1Count = CountAllStageEnemies(StageCatalog.Stage1());
        int stage2Count = CountAllStageEnemies(StageCatalog2.Stage2());
        Assert.True(stage1Count >= 100 && stage1Count < stage2Count,
            $"Expected Stage1 enemy count >= 100 and < Stage2 ({stage2Count}), got {stage1Count}");
    }

    private static int CountAllStageEnemies(StageTimeline timeline)
    {
        var em = new EnemyManager();
        timeline.BuildIntroWaves(em);
        timeline.BuildPostWaves(em, 0);
        int count = 0;
        foreach ((int _, EnemyWave wave) in em.TimedWaves)
            count += wave.Enemies.Count;
        return count;
    }

    [Fact]
    public void EachStage1EnemyUsesSingleShapeTacticalCancelAndCorrectDrops()
    {
        StageTimeline timeline = StageCatalog.Stage1();
        var enemies = new EnemyManager();
        timeline.BuildIntroWaves(enemies);
        timeline.BuildPostWaves(enemies, 0);

        var allEnemies = new List<EnemyEntity>();
        foreach ((int _, EnemyWave wave) in enemies.TimedWaves)
            allEnemies.AddRange(wave.Enemies);

        foreach (EnemyEntity enemy in allEnemies)
        {
            switch (enemy)
            {
                case DenFairy fairy:
                    Assert.Equal(EnemyDeathCancelMode.None, fairy.DeathCancelMode);
                    Assert.Equal(1, fairy.PowerDropCount);
                    break;
                case SilkSwooper swoop:
                    Assert.Equal(EnemyDeathCancelMode.None, swoop.DeathCancelMode);
                    Assert.Equal(1, swoop.PowerDropCount);
                    break;
                case WebWeaverSpirit spirit:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, spirit.DeathCancelMode);
                    Assert.Equal(3, spirit.PowerDropCount);
                    break;
                case BroodGuardian guard:
                    Assert.Equal(EnemyDeathCancelMode.OwnedAndRadius, guard.DeathCancelMode);
                    Assert.Equal(5, guard.PowerDropCount);
                    break;
                default:
                    Assert.Fail($"Unexpected Stage 1 enemy type: {enemy.GetType().Name}");
                    break;
            }
        }

        // Act 6 双 SpoolWarden 错拍开火校验
        var spoolWardens = allEnemies
            .OfType<BroodGuardian>()
            .Where(g => g.GuardPattern == BroodPattern.SpoolWarden)
            .ToArray();
        Assert.Equal(2, spoolWardens.Length);
        Assert.NotEqual(spoolWardens[0].ShootTimer, spoolWardens[1].ShootTimer);

        // 单发整队弹链严格只发 1 轮弹
        int chainBullets = AssertSingleShapeAndBounds(
            new DenFairy(-28, 56, DenFairyTrack.ArcSweep, DenFairyShot.SingleAimed, initialShootDelay: 24, maxShots: 1),
            BulletKind.Circle, expectOwner: false);
        Assert.Equal(1, chainBullets);

        int needleBullets = AssertSingleShapeAndBounds(
            new SilkSwooper(-26, 72, SilkSwooperShot.SingleNeedle, initialShootDelay: 28),
            BulletKind.Rice, expectOwner: false);
        Assert.Equal(1, needleBullets);

        int arcBullets = AssertSingleShapeAndBounds(
            new SilkSwooper(-26, 74, SilkSwooperShot.GentleWebArc, initialShootDelay: 28),
            BulletKind.Rice, expectOwner: false);
        Assert.Equal(2, arcBullets);

        AssertSingleShapeAndBounds(new DenFairy(120, -26, DenFairyTrack.DiveAndUturn, DenFairyShot.Aimed3Way), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new DenFairy(120, -26, DenFairyTrack.DiveAndUturn, DenFairyShot.WebRain, seed: 42), BulletKind.Rice, expectOwner: false);
        AssertSingleShapeAndBounds(new WebWeaverSpirit(160, -32, WebSpiritShot.OddEven34), BulletKind.Rice, expectOwner: true);
        AssertSingleShapeAndBounds(new WebWeaverSpirit(160, -32, WebSpiritShot.Stepped2Burst), BulletKind.Circle, expectOwner: true);
        AssertSingleShapeAndBounds(new WebWeaverSpirit(288, -32, WebSpiritShot.SilkBloomDelay), BulletKind.Circle, expectOwner: true);
        AssertSingleShapeAndBounds(new BroodGuardian(288, -40, BroodPattern.WebSpinner), BulletKind.Scale, expectOwner: true);
        AssertSingleShapeAndBounds(new BroodGuardian(168, -40, BroodPattern.SpoolWarden), BulletKind.Big, expectOwner: true);
    }

    private static int AssertSingleShapeAndBounds(Stage1ScriptedEnemy enemy, BulletKind expectedKind, bool expectOwner)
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
    public void SilkBloomDelayHoldsFormationThenBloomsAndCancelsCleanly()
    {
        Stage1ScriptedEnemy MakeBloom() =>
            new WebWeaverSpirit(288, -32, WebSpiritShot.SilkBloomDelay, anchorY: 112, stayFrames: 140, initialShootDelay: 6);

        Stage1ScriptedEnemy enemy = MakeBloom();
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { enemy }));

        bool sawHoldZeroSpeed = false;
        bool sawBloomed = false;
        int firedAt = -1;

        for (int f = 1; f <= 140; f++)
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
                if (age == 12 && maxSpd < 0.05)
                    sawHoldZeroSpeed = true;
                if (age == 32 && maxSpd > 1.5)
                    sawBloomed = true;
            }
        }

        Assert.True(sawHoldZeroSpeed, "SilkBloomDelay bullets should hold at zero speed before blooming");
        Assert.True(sawBloomed, "SilkBloomDelay bullets should bloom cleanly after 26 frames");

        // Bomb / 消弹打断保护：CancelTimer > 0 后不会被 OnUpdate 恢复速度
        Stage1ScriptedEnemy enemy2 = MakeBloom();
        var m2 = new EnemyManager();
        var b2 = new BulletManager();
        m2.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { enemy2 }));
        int fired2 = -1;
        for (int f = 1; f <= 100; f++)
        {
            b2.Update(Dt, PlayerX, PlayerY);
            m2.Update(Dt, b2, PlayerX, PlayerY);
            if (fired2 < 0 && b2.EnemyAlive > 0)
                fired2 = f;
            if (fired2 > 0 && f - fired2 == 12)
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
    public void MidBossArachneUsesSmoothEntryAndTimeoutFliesOffScreen()
    {
        StageTimeline timeline = StageCatalog.Stage1();
        BossEntity arachne = timeline.CreateMidBoss!.Invoke();
        var bullets = new BulletManager();

        Assert.True(arachne.SmoothEntry);
        Assert.Equal(42, arachne.EntryTimer);
        for (int f = 0; f < 42; f++)
        {
            arachne.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.False(arachne.Entering);
        Assert.Equal(BossPhase.NonSpell, arachne.Phase);
        Assert.InRange(arachne.Y, 109.9, 110.1);

        // 零伤害跑满非符（22s = 1320 帧）应自动切入 罠符「Luxurious Spool」
        for (int f = 0; f < 22 * 60; f++)
        {
            arachne.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.Equal(BossPhase.Spell, arachne.Phase);
        Assert.True(arachne.Alive);
        Assert.False(arachne.Escaped);
        Assert.InRange(arachne.CountdownSecondsLeft() ?? -1, 27, 28);

        // 零伤害跑满 28s 符卡后先进入 Escaping 飞离阶段（无血条、无敌、不可受伤）
        for (int f = 0; f < 28 * 60 + 240; f++)
        {
            arachne.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
            if (arachne.Phase == BossPhase.Escaping)
                break;
        }
        Assert.Equal(BossPhase.Escaping, arachne.Phase);
        Assert.True(arachne.Escaped);
        Assert.True(arachne.Alive);
        Assert.False(arachne.CombatEnabled);
        Assert.False(arachne.TakeDamage(500));
        Assert.Null(arachne.CountdownSecondsLeft());

        double startEscapeY = arachne.Y;
        for (int f = 0; f < 80; f++)
        {
            arachne.Update(Dt, bullets, PlayerX, PlayerY);
            if (!arachne.Alive)
                break;
        }
        Assert.True(arachne.Y < startEscapeY);
        Assert.False(arachne.Alive);
        Assert.Equal(BossPhase.Defeated, arachne.Phase);

        // 练习模式下符卡超时正常结算击破而非 Escaped
        BossEntity practiceArachne = StageCatalog.Practice(midBoss: true, cardIndex: 0).CreateBoss!.Invoke();
        Assert.True(practiceArachne.PracticeMode);
        for (int f = 0; f < 28 * 60 + 150; f++)
            practiceArachne.Update(Dt, new BulletManager(), PlayerX, PlayerY);
        Assert.False(practiceArachne.Alive);
        Assert.False(practiceArachne.Escaped);
    }

    [Fact]
    public void Stage1TitleAndBgmTexturesExistWithBattleDimensions()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        foreach (string file in new[] { "stage1.png", "stage1_bgm.png", "stage1_boss_bgm.png" })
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
