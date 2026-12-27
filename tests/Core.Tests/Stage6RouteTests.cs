using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage6RouteTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void FullStage6RouteHasZeroBottomLeaksCleanPhaseGapsAndNativeAssets()
    {
        StageTimeline timeline = StageCatalog6.Stage6();
        Assert.Equal(6, timeline.StageNum);
        Assert.True(timeline.WaitForIntroClear);

        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        var director = new StageDirector(timeline);
        var approach = new Stage6Approach();
        director.Start(enemies);

        int lastAct1ActiveFrame = 0;
        int lastAct2ActiveFrame = 0;
        int lastAct3ActiveFrame = 0;
        int peakAct1 = 0, peakAct2 = 0, peakAct3 = 0, peakAct4 = 0;
        double minBulletSpeed = double.MaxValue;
        double maxBulletSpeed = 0.0;
        double maxSpeedAtPlayer = 0.0;

        for (int frame = 1; frame <= StageCatalog6.FinalDefense + 400; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            enemies.Update(Dt, bullets, PlayerX, PlayerY);
            approach.Tick(frame, enemies, bullets, PlayerX, PlayerY);
            bullets.Compact();

            foreach (EnemyEntity enemy in enemies.ActiveEnemies)
            {
                if (!enemy.Alive)
                    continue;
                Assert.True(enemy.Y <= EnemyEntity.AreaHeight,
                    $"Enemy {enemy.GetType().Name} leaked to bottom Y={enemy.Y:F1} at frame {frame}");
                if (enemy is KaemanWatchSkull)
                    continue;
                if (frame <= StageCatalog6.MarchEnd)
                    lastAct1ActiveFrame = frame;
                else if (frame <= StageCatalog6.Fortress)
                    lastAct2ActiveFrame = frame;
                else if (frame < StageCatalog6.FinalDefense)
                    lastAct3ActiveFrame = frame;
            }

            if (frame <= StageCatalog6.MarchEnd)
                peakAct1 = Math.Max(peakAct1, bullets.EnemyAlive);
            else if (frame <= StageCatalog6.Fortress)
                peakAct2 = Math.Max(peakAct2, bullets.EnemyAlive);
            else if (frame < StageCatalog6.FinalDefense)
                peakAct3 = Math.Max(peakAct3, bullets.EnemyAlive);
            else
                peakAct4 = Math.Max(peakAct4, bullets.EnemyAlive);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                Assert.Null(b.SpriteTint);
                Assert.False(b.ModulateAtlasWithColor);
                Assert.False(b.HasCustomSprite);
                if (b.Kind is not (BulletKind.Big or BulletKind.BigOrb or BulletKind.Laser or BulletKind.Beam))
                    Assert.True(b.Radius <= 2.6, $"Small bullet {b.Kind} had Radius={b.Radius:F2} at frame {frame}");

                double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                if (spd > 0.05)
                {
                    minBulletSpeed = Math.Min(minBulletSpeed, spd);
                    maxBulletSpeed = Math.Max(maxBulletSpeed, spd);
                }
                if (Math.Abs(b.Y - PlayerY) <= 16.0)
                    maxSpeedAtPlayer = Math.Max(maxSpeedAtPlayer, spd);
            }

            StageSignal signal = director.Tick(enemies, midBossAlive: false, bossAlive: false);
            Assert.Equal(StageSignal.None, signal);
        }

        int gapBeforeMarchEnd = StageCatalog6.MarchEnd - lastAct1ActiveFrame;
        int gapBeforeFortress = StageCatalog6.Fortress - lastAct2ActiveFrame;
        Assert.True(gapBeforeMarchEnd >= 100,
            $"Expected >=100f breath before MarchEnd ({StageCatalog6.MarchEnd}), got {gapBeforeMarchEnd}f (last={lastAct1ActiveFrame})");
        Assert.True(gapBeforeFortress >= 90,
            $"Expected >=90f breath before Fortress ({StageCatalog6.Fortress}), got {gapBeforeFortress}f (last={lastAct2ActiveFrame})");
        Assert.True(lastAct3ActiveFrame < Stage6Approach.Ghosts[0].Start,
            $"Act 3 herald should clear before Maxor opens ({Stage6Approach.Ghosts[0].Start}), last active={lastAct3ActiveFrame}");

        Assert.InRange(peakAct1, 100, 460);
        Assert.InRange(peakAct2, 100, 460);
        Assert.InRange(peakAct3, 100, 460);
        Assert.InRange(peakAct4, 100, 460);
        Assert.True(minBulletSpeed <= 1.90, $"Expected slow terrain bullets <= 1.90, min was {minBulletSpeed:F2}");
        Assert.True(maxBulletSpeed >= 4.65, $"Expected fast Stage 6 bullets >= 4.65, max was {maxBulletSpeed:F2}");
        Assert.True(maxSpeedAtPlayer <= 5.50, $"Bullet too fast near player: {maxSpeedAtPlayer:F2}");

        // 清除最终防线后才能触发 BossSpawn
        EnemyWave finalWave = enemies.TimedWaves[^1].Wave;
        Assert.Equal("Final Defense", finalWave.Name);
        Assert.Equal(3, finalWave.Enemies.Count);
        Assert.True(finalWave.Spawned && !finalWave.AllDead);
        foreach (EnemyEntity e in finalWave.Enemies)
            e.Alive = false;
        Assert.Equal(StageSignal.BossSpawn, director.Tick(enemies, midBossAlive: false, bossAlive: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EachStage6GhostMovesHasPureVisualsSustainedPatternIsFairAndNoCornerAfk(int ghostIndex)
    {
        Stage6Approach.Ghost ghost = Stage6Approach.Ghosts[ghostIndex];
        float minX = float.MaxValue, maxX = float.MinValue;
        for (int age = 0; age < ghost.Duration; age++)
        {
            var pos = ghost.PositionAt(age);
            minX = Math.Min(minX, pos.X);
            maxX = Math.Max(maxX, pos.X);
        }
        Assert.True(maxX - minX >= 80f, $"{ghost.Name} should move significantly (span={maxX - minX:F1}px)");

        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        var approach = new Stage6Approach();

        const int positions = 257;
        var reachable = new bool[positions];
        var next = new bool[positions];
        var threatened = new bool[positions];
        var kindsSeen = new HashSet<BulletKind>();
        reachable[positions / 2] = true;

        int peakBullets = 0;
        int lastSpawnFrame = 0;
        int totalFrames = ghost.Duration + 180;
        double margin = PlayerState.DefaultHitboxRadius + 4.0;

        for (int t = 0; t < totalFrames; t++)
        {
            int frame = ghost.Start + t;
            int before = bullets.EnemyBullets.Count;
            bullets.Update(Dt, PlayerX, PlayerY);
            approach.Tick(frame, enemies, bullets, PlayerX, PlayerY);
            if (bullets.EnemyBullets.Count > before && t < ghost.Duration)
                lastSpawnFrame = t;
            bullets.Compact();

            peakBullets = Math.Max(peakBullets, bullets.EnemyAlive);

            for (int i = 0; i < positions; i++)
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                Assert.Null(b.SpriteTint);
                Assert.False(b.ModulateAtlasWithColor);
                Assert.False(b.HasCustomSprite);
                if (t < ghost.Duration && approach.CurrentGhost?.Name == ghost.Name)
                    kindsSeen.Add(b.Kind);

                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + margin)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, margin))
                        {
                            threatened[i] = true;
                            next[i] = false;
                        }
                    }
                }
            }

            (reachable, next) = (next, reachable);
        }

        Assert.True(kindsSeen.Count <= 2,
            $"{ghost.Name} used {kindsSeen.Count} bullet kinds ({string.Join(", ", kindsSeen)}); max allowed is 2");
        Assert.True(lastSpawnFrame > 300, $"{ghost.Name} stopped firing too early at t={lastSpawnFrame}");
        Assert.InRange(peakBullets, 100, 460);
        int threatenedCount = threatened.Count(hit => hit);
        Assert.True(threatenedCount >= positions * 0.55,
            $"{ghost.Name} only threatened {threatenedCount}/{positions} horizontal positions");
        Assert.True(reachable.Any(open => open),
            $"{ghost.Name} had no +4px margin reachable path (peak={peakBullets})");

        // 消弹安全性验证（覆盖 Maxor 蓄爆三角母弹与 Storm 平行星列）
        var bombEnemies = new EnemyManager();
        var bombBullets = new BulletManager();
        var bombApproach = new Stage6Approach();
        for (int t = 0; t <= 60; t++)
        {
            bombBullets.Update(Dt, PlayerX, PlayerY);
            bombApproach.Tick(ghost.Start + t, bombEnemies, bombBullets, PlayerX, PlayerY);
        }
        Assert.True(bombBullets.EnemyAlive > 0);
        bombBullets.CancelAllEnemyBullets();
        for (int f = 0; f < 60; f++)
            bombBullets.Update(Dt, PlayerX, PlayerY);
        Assert.Equal(0, bombBullets.EnemyAlive);
    }

    [Fact]
    public void FinalDefenseRoyalTrinityIsFairWithMarginAndHoldsFormation()
    {
        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        StageTimeline timeline = StageCatalog6.Stage6();
        timeline.BuildIntroWaves(enemies);
        EnemyWave finalWave = enemies.TimedWaves[^1].Wave;
        Assert.Equal("Final Defense", finalWave.Name);

        var defenseEnemies = new EnemyManager();
        defenseEnemies.AddTimedWave(1, finalWave);

        const int positions = 257;
        var reachable = new bool[positions];
        var next = new bool[positions];
        var threatened = new bool[positions];
        reachable[positions / 2] = true;

        int peakBullets = 0;
        double margin = PlayerState.DefaultHitboxRadius + 4.0;

        for (int f = 1; f <= 900; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            defenseEnemies.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
            peakBullets = Math.Max(peakBullets, bullets.EnemyAlive);

            foreach (EnemyEntity e in finalWave.Enemies)
            {
                Assert.True(e.Alive, $"Final Defense defender {e.GetType().Name} retreated at frame {f}");
                Assert.True(e.Y <= EnemyEntity.AreaHeight);
            }

            for (int i = 0; i < positions; i++)
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + margin)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, margin))
                        {
                            threatened[i] = true;
                            next[i] = false;
                        }
                    }
                }
            }

            (reachable, next) = (next, reachable);
        }

        Assert.InRange(peakBullets, 100, 460);
        Assert.True(threatened.Count(hit => hit) >= positions * 0.55,
            $"Final Defense threatened too few positions: {threatened.Count(hit => hit)}/{positions}");
        Assert.True(reachable.Any(open => open),
            $"Final Defense had no +4px margin reachable path (peak={peakBullets})");
    }

    [Fact]
    public void WatchSkullHexagramSymmetryPivotAndBreakCancelStopTrains()
    {
        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        var approach = new Stage6Approach();

        int spawnFrame = 0;
        bool sawPause = false;
        bool sawResumed = false;
        int detonateFrame = -1;

        for (int frame = StageCatalog6.MarchEnd + 1; frame <= StageCatalog6.MarchEnd + 360; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            approach.Tick(frame, enemies, bullets, PlayerX, PlayerY);
            if (spawnFrame == 0 && approach.Skull != null)
                spawnFrame = frame;
            if (approach.Skull is { } sk && sk.Age == Stage6Approach.Watch + Stage6Approach.Lock)
                detonateFrame = frame;
            if (detonateFrame > 0 && approach.Skull != null)
            {
                int since = frame - detonateFrame;
                var hexKnives = bullets.EnemyBullets
                    .Where(b => b.Alive && b.Kind == BulletKind.Knife && b.OwnerId == approach.Skull.Id)
                    .ToList();
                if (since == 18 && hexKnives.Count == 36 && hexKnives.All(b => Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) < 0.05))
                    sawPause = true;
                if (since == 30 && hexKnives.Count == 36 && hexKnives.All(b => Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) > 2.0))
                    sawResumed = true;
            }
        }

        Assert.True(spawnFrame > 0, "Watch skull should spawn during Act 2");
        Assert.True(detonateFrame > 0, "Watch skull should reach detonation");
        Assert.True(sawPause, "Watch skull frozen hexagram (36 knives) should stop cleanly into straight edges");
        Assert.True(sawResumed, "Watch skull hexagram knives should resume tangentially in unison");

        // Bomb 消弹安全：六芒星停驻期间清弹，60 帧后无残留
        var bEnemies = new EnemyManager();
        var bBullets = new BulletManager();
        var bApproach = new Stage6Approach();
        int bDetonate = -1;
        for (int frame = StageCatalog6.MarchEnd + 1; frame <= StageCatalog6.MarchEnd + 360; frame++)
        {
            bBullets.Update(Dt, PlayerX, PlayerY);
            bApproach.Tick(frame, bEnemies, bBullets, PlayerX, PlayerY);
            if (bApproach.Skull is { } sk && sk.Age == Stage6Approach.Watch + Stage6Approach.Lock)
                bDetonate = frame;
            if (bDetonate > 0 && frame == bDetonate + 18)
            {
                bBullets.CancelAllEnemyBullets();
                break;
            }
        }
        Assert.True(bDetonate > 0);
        for (int f = 0; f < 60; f++)
            bBullets.Update(Dt, PlayerX, PlayerY);
        Assert.Equal(0, bBullets.EnemyAlive);

        // 击破巨颅（BreakSkull）立即取消所有归属敌弹并终止尚未吐完的 BulletTrain！
        var kEnemies = new EnemyManager();
        var kBullets = new BulletManager();
        var kApproach = new Stage6Approach();
        KaemanWatchSkull? activeSkull = null;
        for (int frame = StageCatalog6.MarchEnd + 1; frame <= StageCatalog6.MarchEnd + 320; frame++)
        {
            kBullets.Update(Dt, PlayerX, PlayerY);
            kApproach.Tick(frame, kEnemies, kBullets, PlayerX, PlayerY);
            if (kApproach.Skull is { } sk && sk.Age == Stage6Approach.Watch + Stage6Approach.Lock)
            {
                activeSkull = sk;
                break;
            }
        }
        Assert.NotNull(activeSkull);
        int ownerId = activeSkull!.Id;
        activeSkull.Alive = false;
        kApproach.BreakSkull(activeSkull, kBullets);
        Assert.All(kBullets.EnemyBullets.Where(b => b.Alive && b.OwnerId == ownerId),
            b => Assert.True(b.CancelTimer > 0));
        int ownedAfterBreak = kBullets.EnemyBullets.Count(b => b.OwnerId == ownerId);
        for (int f = 0; f < 20; f++)
        {
            kBullets.Update(Dt, PlayerX, PlayerY);
            kApproach.Tick(StageCatalog6.MarchEnd + 321 + f, kEnemies, kBullets, PlayerX, PlayerY);
        }
        Assert.Equal(ownedAfterBreak, kBullets.EnemyBullets.Count(b => b.OwnerId == ownerId));
    }

    [Fact]
    public void Stage6PolygonGeometryAndEnemiesEnforceCancelDropsAndSafety()
    {
        // 直边正三角形验证：同边各弹的法向距离 ((x-cx)*nx + (y-cy)*ny) 应严格相等！
        var polyBullets = new BulletManager();
        const double cx = 288.0, cy = 335.0;
        Stage6Danmaku.EmitPolygon(polyBullets, cx, cy, sides: 3, perEdge: 6,
            rotation: -Math.PI / 2.0, baseSpeed: 2.0, BulletKind.Circle, 2.3, BulletColor.White);
        Assert.Equal(18, polyBullets.EnemyBullets.Count);
        for (int f = 0; f < 20; f++)
            polyBullets.Update(Dt, PlayerX, PlayerY);
        var edge0 = polyBullets.EnemyBullets.Skip(0).Take(6).ToArray();
        // 每条边法向量为边中点方向，点到边所在直线距离应高度一致
        double nx = Math.Cos(-Math.PI / 2.0 + Math.Tau / 6.0);
        double ny = Math.Sin(-Math.PI / 2.0 + Math.Tau / 6.0);
        double[] dists = edge0.Select(b => (b.X - cx) * nx + (b.Y - cy) * ny).ToArray();
        Assert.InRange(dists.Max() - dists.Min(), 0.0, 1e-6);

        StageTimeline timeline = StageCatalog6.Stage6();
        var enemies = new EnemyManager();
        timeline.BuildIntroWaves(enemies);

        var allEnemies = new List<EnemyEntity>();
        foreach ((int _, EnemyWave wave) in enemies.TimedWaves)
            allEnemies.AddRange(wave.Enemies);

        foreach (EnemyEntity enemy in allEnemies)
        {
            switch (enemy)
            {
                case WitherVanguard v:
                    Assert.Equal(EnemyDeathCancelMode.None, v.DeathCancelMode);
                    Assert.Equal(1, v.PowerDropCount);
                    break;
                case WitherSoul s:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, s.DeathCancelMode);
                    Assert.Equal(3, s.PowerDropCount);
                    break;
                case WitherSkeletor sk:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, sk.DeathCancelMode);
                    Assert.Equal(5, sk.PowerDropCount);
                    break;
                case WitherCaster c:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, c.DeathCancelMode);
                    Assert.Equal(4, c.PowerDropCount);
                    break;
                case WitherGuard g:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, g.DeathCancelMode);
                    Assert.Equal(5, g.PowerDropCount);
                    break;
                case WitherLordSovereign l:
                    Assert.Equal(EnemyDeathCancelMode.OwnedBullets, l.DeathCancelMode);
                    Assert.Equal(5, l.PowerDropCount);
                    break;
                case WitherColossus col:
                    Assert.Equal(EnemyDeathCancelMode.OwnedAndRadius, col.DeathCancelMode);
                    Assert.Equal(8, col.PowerDropCount);
                    break;
                default:
                    Assert.Fail($"Unexpected Stage 6 enemy type: {enemy.GetType().Name}");
                    break;
            }
        }

        // WitherSkeletor 变身双重合八芒星（32 枚）+ 超时撤退
        var skel = new WitherSkeletor(288, -34, anchorY: 118, stayFrames: 140, initialShootDelay: 30);
        var sm = new EnemyManager();
        var sb = new BulletManager();
        sm.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { skel }));
        for (int f = 1; f <= 40; f++)
        {
            sb.Update(Dt, PlayerX, PlayerY);
            sm.Update(Dt, sb, PlayerX, PlayerY);
        }
        Assert.False(skel.TakeDamage(500.0));
        Assert.True(skel.Transformed && skel.Alive);
        Assert.Equal("stage6/skeletor", skel.SpriteSetName);
        Assert.Equal(270.0, skel.Hp);

        int beforeBurst = sb.EnemyBullets.Count;
        sb.Update(Dt, PlayerX, PlayerY);
        sm.Update(Dt, sb, PlayerX, PlayerY);
        Assert.Equal(32, sb.EnemyBullets.Count - beforeBurst);
        for (int f = 0; f < 260 && skel.Alive; f++)
        {
            sb.Update(Dt, PlayerX, PlayerY);
            sm.Update(Dt, sb, PlayerX, PlayerY);
            Assert.True(skel.Y <= EnemyEntity.AreaHeight);
        }
        Assert.False(skel.Alive);

        // WitherCaster 壁面反弹丝带 + ParallelGoldWing Bomb 安全
        var echoCaster = new WitherCaster(104, -36, WitherCasterShot.WallEchoRibbon, anchorY: 120, stayFrames: 140, initialShootDelay: 6);
        var em = new EnemyManager();
        var eb = new BulletManager();
        em.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { echoCaster }));
        bool bounced = false;
        for (int f = 1; f <= 220; f++)
        {
            eb.Update(Dt, PlayerX, PlayerY);
            em.Update(Dt, eb, PlayerX, PlayerY);
            bounced |= eb.EnemyBullets.Any(b => b.Alive && b.BounceLeft == 0 && b.Vx > 0.5);
        }
        Assert.True(bounced, "Left WitherCaster rice ribbon should bounce off the left wall");

        var wingCaster = new WitherCaster(288, -36, WitherCasterShot.ParallelGoldWing, anchorY: 96, stayFrames: 140, initialShootDelay: 6);
        var wm = new EnemyManager();
        var wb = new BulletManager();
        wm.AddTimedWave(1, new EnemyWave(new EnemyEntity[] { wingCaster }));
        int firedAt = -1;
        for (int f = 1; f <= 120; f++)
        {
            wb.Update(Dt, PlayerX, PlayerY);
            wm.Update(Dt, wb, PlayerX, PlayerY);
            if (firedAt < 0 && wb.EnemyAlive > 0)
                firedAt = f;
            if (firedAt > 0 && f - firedAt == 6)
            {
                wb.CancelAllEnemyBullets();
                break;
            }
        }
        Assert.True(firedAt > 0);
        for (int f = 0; f < 60; f++)
            wb.Update(Dt, PlayerX, PlayerY);
        Assert.Equal(0, wb.EnemyAlive);
    }
}
