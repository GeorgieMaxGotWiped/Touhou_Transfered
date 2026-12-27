using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage4RouteTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void FullRouteRetreatsCleanlyWithoutBottomLeakAndEscalatesOverStage3()
    {
        StageTimeline timeline = StageCatalog4.Stage4();
        Assert.Equal(4, timeline.StageNum);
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

        for (int frame = 1; frame <= 7500; frame++)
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
                int gapBeforeMid = StageCatalog4.ScarfFrame - lastIntroActiveFrame;
                Assert.True(gapBeforeMid >= 90,
                    $"Expected >=90f breath window before Scarf, got {gapBeforeMid}f (last active {lastIntroActiveFrame})");
                Assert.True(enemies.IsCleared(), "Intro enemies should all retreat cleanly before Scarf spawns");
            }
            else if (signal == StageSignal.BossSpawn)
            {
                bossSpawned = true;
                break;
            }
        }

        Assert.True(bossSpawned, "Stage 4 route should reach BossSpawn cleanly");
        Assert.True(director.PostWavesCleared(), "Post-midboss waves should all retreat cleanly before Sadan spawns");
        Assert.InRange(peakIntroBullets, 40, 460);
        Assert.True(minBulletSpeedSeen <= 1.65, $"Expected slow terrain bullets <= 1.65, min was {minBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedSeen >= 4.40, $"Expected fast Stage 4 sniper bullets >= 4.40, max was {maxBulletSpeedSeen:F2}");
        Assert.True(maxBulletSpeedAtPlayer <= 5.20, $"Too fast bullet near player: {maxBulletSpeedAtPlayer:F2}");

        // 单独验证后半道中末尾存在 >= 75 帧静默滑行窗
        var postEnemies = new EnemyManager();
        var postBullets = new BulletManager();
        EnemyWave[] postWaves = timeline.BuildPostWaves(postEnemies, 0);
        int lastPostActiveFrame = 0;
        for (int f = 1; f <= StageCatalog4.PostStageDurationFrames; f++)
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
        Assert.True(postWaves.All(w => w.AllDead), "All post waves must clear before Sadan arrives");
        int gapBeforeBoss = StageCatalog4.PostStageDurationFrames - lastPostActiveFrame;
        Assert.True(gapBeforeBoss >= 75,
            $"Expected >=75f quiet glide window before Sadan, got {gapBeforeBoss}f (last active {lastPostActiveFrame})");

        int stage3Count = CountEnemies(StageCatalog3.Stage3());
        int stage4Count = CountEnemies(StageCatalog4.Stage4());
        Assert.True(stage4Count > stage3Count,
            $"Stage 4 should exceed Stage 3 enemy density ({stage4Count} vs {stage3Count})");
    }

    private static int CountEnemies(StageTimeline tl)
    {
        var em = new EnemyManager();
        tl.BuildIntroWaves(em);
        tl.BuildPostWaves(em, 0);
        return em.TimedWaves.Sum(w => w.Wave.Enemies.Count);
    }

    [Fact]
    public void EachStage4EnemyUsesSingleShapeTacticalCancelDropsAndPatterns()
    {
        StageTimeline timeline = StageCatalog4.Stage4();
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
                case CryptThrall thrall:
                    Assert.Equal(EnemyDeathCancelMode.None, thrall.DeathCancelMode);
                    Assert.Equal(1, thrall.PowerDropCount);
                    break;
                case CryptReaper reaper:
                    Assert.Equal(EnemyDeathCancelMode.None, reaper.DeathCancelMode);
                    Assert.Equal(1, reaper.PowerDropCount);
                    break;
                case NecroSoul soul:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, soul.DeathCancelMode);
                    Assert.Equal(3, soul.PowerDropCount);
                    break;
                case CryptSkeletor skeletor:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, skeletor.DeathCancelMode);
                    Assert.Equal(4, skeletor.PowerDropCount);
                    break;
                case AbyssalCaster caster:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, caster.DeathCancelMode);
                    Assert.Equal(4, caster.PowerDropCount);
                    break;
                case CatacombSovereign sovereign:
                    Assert.Equal(EnemyDeathCancelMode.OwnedAndRadius, sovereign.DeathCancelMode);
                    Assert.Equal(7, sovereign.PowerDropCount);
                    break;
                default:
                    Assert.Fail($"Unexpected Stage 4 enemy type: {enemy.GetType().Name}");
                    break;
            }
        }

        // Act 6 双 AbyssalHaloWarden 错拍开火校验
        var wardens = allEnemies
            .OfType<CatacombSovereign>()
            .Where(g => g.GuardPattern == SovereignPattern.AbyssalHaloWarden)
            .ToArray();
        Assert.Equal(2, wardens.Length);
        Assert.NotEqual(wardens[0].ShootTimer, wardens[1].ShootTimer);

        int thrallChainBullets = AssertSingleShapeAndBounds(
            new CryptThrall(-28, 52, ThrallTrack.ArcSweep, ThrallShot.TwinAimedVolley, initialShootDelay: 20, maxShots: 1),
            BulletKind.Circle, expectOwner: false);
        Assert.Equal(2, thrallChainBullets);

        int knifeChainBullets = AssertSingleShapeAndBounds(
            new CryptReaper(-26, 72, ReaperShot.SingleSniperKnife, initialShootDelay: 20),
            BulletKind.Knife, expectOwner: false);
        Assert.Equal(1, knifeChainBullets);

        int arcCurtainBullets = AssertSingleShapeAndBounds(
            new CryptReaper(-26, 74, ReaperShot.TwinArcCurtain, initialShootDelay: 20),
            BulletKind.Scale, expectOwner: false);
        Assert.Equal(4, arcCurtainBullets);

        AssertSingleShapeAndBounds(new CryptThrall(120, -26, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new CryptThrall(120, -26, ThrallTrack.DiveAndUturn, ThrallShot.AbyssRain, seed: 77), BulletKind.Circle, expectOwner: false);
        AssertSingleShapeAndBounds(new NecroSoul(120, -34, NecroSoulShot.OddEvenKnife78), BulletKind.Knife, expectOwner: true);
        AssertSingleShapeAndBounds(new NecroSoul(148, -34, NecroSoulShot.SteppedBurst5), BulletKind.Arrow, expectOwner: true);
        AssertSingleShapeAndBounds(new NecroSoul(288, -34, NecroSoulShot.RingSnapDelay), BulletKind.Arrow, expectOwner: true);
        AssertSingleShapeAndBounds(new CryptSkeletor(288, -34), BulletKind.Circle, expectOwner: true);
        AssertSingleShapeAndBounds(new AbyssalCaster(132, -36, AbyssCasterShot.WallEcho5), BulletKind.Rice, expectOwner: true);
        AssertSingleShapeAndBounds(new AbyssalCaster(164, -36, AbyssCasterShot.CrossfireRitual), BulletKind.Rice, expectOwner: true);
        AssertSingleShapeAndBounds(new CatacombSovereign(288, -42, SovereignPattern.BoneCataclysm), BulletKind.Scale, expectOwner: true);
        AssertSingleShapeAndBounds(new CatacombSovereign(156, -42, SovereignPattern.AbyssalHaloWarden), BulletKind.Big, expectOwner: true);

        // RingSnapDelay 锁角冲刺 + Bomb 消弹安全性 + WallEcho5 壁面折返校验
        AssertRingSnapBombSafe();
        AssertWallEchoBouncesOffWall();
    }

    private static int AssertSingleShapeAndBounds(Stage4ScriptedEnemy enemy, BulletKind expectedKind, bool expectOwner)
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

    private static void AssertRingSnapBombSafe()
    {
        NecroSoul MakeSnap() => new(288, -34, NecroSoulShot.RingSnapDelay, anchorY: 108, stayFrames: 140, initialShootDelay: 6);

        NecroSoul soul = MakeSnap();
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { soul }));

        bool sawHoldZero = false;
        bool sawAccelerated = false;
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
                if (age == 17 && maxSpd < 0.05)
                    sawHoldZero = true;
                if (age == 42 && maxSpd > 1.5)
                    sawAccelerated = true;
            }
        }
        Assert.True(sawHoldZero, "RingSnapDelay arrows should pause before locking onto player");
        Assert.True(sawAccelerated, "RingSnapDelay arrows should accelerate after snap launch");

        NecroSoul soul2 = MakeSnap();
        var m2 = new EnemyManager();
        var b2 = new BulletManager();
        m2.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { soul2 }));
        int fired2 = -1;
        for (int f = 1; f <= 120; f++)
        {
            b2.Update(Dt, PlayerX, PlayerY);
            m2.Update(Dt, b2, PlayerX, PlayerY);
            if (fired2 < 0 && b2.EnemyAlive > 0)
                fired2 = f;
            if (fired2 > 0 && f - fired2 == 17)
            {
                b2.CancelAllEnemyBullets();
                break;
            }
        }
        Assert.True(fired2 > 0);
        for (int f = 0; f < 50; f++)
            b2.Update(Dt, PlayerX, PlayerY);
        Assert.Equal(0, b2.EnemyAlive);
    }

    private static void AssertWallEchoBouncesOffWall()
    {
        var caster = new AbyssalCaster(132, -36, AbyssCasterShot.WallEcho5, anchorY: 128, stayFrames: 120, initialShootDelay: 6);
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { caster }));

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
        Assert.True(sawBouncedRight, "Left AbyssalCaster rice bullets should bounce off the left wall");
    }

    [Fact]
    public void CryptSkeletorTransformsEmitsCounterBurstAndStillRetreatsCleanly()
    {
        var skeletor = new CryptSkeletor(288, -34, anchorY: 120, stayFrames: 140, initialShootDelay: 30);
        var manager = new EnemyManager();
        var bullets = new BulletManager();
        manager.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { skeletor }));

        for (int f = 1; f <= 40; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            manager.Update(Dt, bullets, PlayerX, PlayerY);
        }
        Assert.Equal(Stage4Phase.Active, skeletor.BehaviorPhase);
        Assert.False(skeletor.Transformed);

        bool firstKill = skeletor.TakeDamage(300.0);
        Assert.False(firstKill);
        Assert.True(skeletor.Alive);
        Assert.True(skeletor.Transformed);
        Assert.Equal("stage4/skeletor", skeletor.SpriteSetName);
        Assert.Equal(240.0, skeletor.Hp);

        // 下一帧立即释放 12+16=28 粒变身反击环，且全部归属自身
        int beforeBurst = bullets.EnemyBullets.Count;
        bullets.Update(Dt, PlayerX, PlayerY);
        manager.Update(Dt, bullets, PlayerX, PlayerY);
        int burstCount = bullets.EnemyBullets.Count - beforeBurst;
        Assert.Equal(28, burstCount);
        for (int i = beforeBurst; i < bullets.EnemyBullets.Count; i++)
        {
            Assert.Equal(BulletKind.Circle, bullets.EnemyBullets[i].Kind);
            Assert.Equal(skeletor.Id, bullets.EnemyBullets[i].OwnerId);
        }

        // 推进到二阶段主攻击：应发射加速鳞弹 Scale
        for (int f = 0; f < 30; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            manager.Update(Dt, bullets, PlayerX, PlayerY);
        }
        Assert.Contains(bullets.EnemyBullets, b => b.Kind == BulletKind.Scale && b.OwnerId == skeletor.Id);

        // 二阶段可击破
        Assert.True(skeletor.TakeDamage(1000.0));
        Assert.False(skeletor.Alive);

        // 未被二阶段击破也必须在滞留结束后向上安全退场（绝不无限驻留或沉底）
        var runaway = new CryptSkeletor(200, -34, anchorY: 120, stayFrames: 120, initialShootDelay: 20);
        var rm = new EnemyManager();
        var rb = new BulletManager();
        rm.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { runaway }));
        for (int f = 1; f <= 42; f++)
        {
            rb.Update(Dt, PlayerX, PlayerY);
            rm.Update(Dt, rb, PlayerX, PlayerY);
        }
        Assert.False(runaway.TakeDamage(300.0));
        for (int f = 0; f < 240 && runaway.Alive; f++)
        {
            rb.Update(Dt, PlayerX, PlayerY);
            rm.Update(Dt, rb, PlayerX, PlayerY);
            Assert.True(runaway.Y <= EnemyEntity.AreaHeight);
        }
        Assert.False(runaway.Alive);
    }

    [Fact]
    public void MidBossScarfUsesSmoothEntryAndTimeoutFliesOffScreen()
    {
        StageTimeline timeline = StageCatalog4.Stage4();
        BossEntity scarf = timeline.CreateMidBoss!.Invoke();
        var bullets = new BulletManager();

        Assert.True(scarf.SmoothEntry);
        Assert.Equal(42, scarf.EntryTimer);
        for (int f = 0; f < 42; f++)
        {
            scarf.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.False(scarf.Entering);
        Assert.Equal(BossPhase.NonSpell, scarf.Phase);
        Assert.InRange(scarf.Y, 107.9, 108.1);

        // 零伤害跑满非符（28s = 1680 帧）应自动切入 队符「Necrotic Squad」
        for (int f = 0; f < 28 * 60; f++)
        {
            scarf.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
        }
        Assert.Equal(BossPhase.Spell, scarf.Phase);
        Assert.True(scarf.Alive);
        Assert.False(scarf.Escaped);
        Assert.InRange(scarf.CountdownSecondsLeft() ?? -1, 35, 36);

        // 零伤害跑满 36s 符卡后先进入 Escaping 飞离阶段
        for (int f = 0; f < 36 * 60 + 240; f++)
        {
            scarf.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Update(Dt, PlayerX, PlayerY);
            if (scarf.Phase == BossPhase.Escaping)
                break;
        }
        Assert.Equal(BossPhase.Escaping, scarf.Phase);
        Assert.True(scarf.Escaped);
        Assert.True(scarf.Alive);
        Assert.False(scarf.CombatEnabled);
        Assert.False(scarf.TakeDamage(500));
        Assert.Null(scarf.CountdownSecondsLeft());

        double startEscapeY = scarf.Y;
        for (int f = 0; f < 80; f++)
        {
            scarf.Update(Dt, bullets, PlayerX, PlayerY);
            if (!scarf.Alive)
                break;
        }
        Assert.True(scarf.Y < startEscapeY);
        Assert.False(scarf.Alive);
        Assert.Equal(BossPhase.Defeated, scarf.Phase);

        // 练习模式下符卡超时正常结算击破而非 Escaped
        BossEntity practiceScarf = StageCatalog.MakePractice(StageCatalog4.Stage4(), midBoss: true, cardIndex: 0).CreateBoss!.Invoke();
        Assert.True(practiceScarf.PracticeMode);
        for (int f = 0; f < 36 * 60 + 180; f++)
            practiceScarf.Update(Dt, new BulletManager(), PlayerX, PlayerY);
        Assert.False(practiceScarf.Alive);
        Assert.False(practiceScarf.Escaped);
    }

    [Fact]
    public void Stage4TitleAndBgmTexturesExistWithBattleDimensions()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        foreach (string file in new[] { "stage4.png", "stage4_bgm.png", "stage4_boss_bgm.png" })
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
