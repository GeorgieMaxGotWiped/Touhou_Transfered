using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage6DominionTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 560.0;

    private static bool IsInsideField(BulletEntity bullet) =>
        bullet.X >= 0 && bullet.X <= BulletManager.AreaWidth &&
        bullet.Y >= 0 && bullet.Y <= BulletManager.AreaHeight;

    private static double DistanceToBoss(BossEntity boss, BulletEntity bullet)
    {
        double dx = bullet.X - boss.X;
        double dy = bullet.Y - boss.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    [Fact]
    public void DominionRingContinuouslyCoveredAcrossShrinkAndBreathingCycles()
    {
        BossEntity boss = StageCatalog.BuildPracticeBoss(StageCatalog6.Stage6().CreateBoss!, 0);
        var bullets = new BulletManager();

        bool entered = false;
        for (int frame = 0; frame < 900; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();

            if (boss.Stage6Pattern is not Stage6Spells.DominionState state)
                continue;

            entered = true;
            Assert.NotEmpty(state.Waves);

            bool hasHoldWaveOnRing = false;
            bool hasVisibleBorderBulletOnRing = false;
            foreach (Stage6Spells.DominionWave wave in state.Waves)
            {
                bool allHoldOnRing = true;
                int aliveCount = 0;
                foreach (BulletEntity? bullet in wave.Bullets)
                {
                    if (bullet is not { Alive: true } || bullet.CancelTimer > 0)
                        continue;

                    aliveCount++;
                    Assert.Equal(BulletKind.Big, bullet.Kind);
                    double dist = DistanceToBoss(boss, bullet);
                    if (Math.Abs(dist - state.Radius) > 1e-3)
                        allHoldOnRing = false;
                    else if (IsInsideField(bullet))
                        hasVisibleBorderBulletOnRing = true;
                }

                if (aliveCount > 0 && allHoldOnRing)
                    hasHoldWaveOnRing = true;
            }

            Assert.True(hasHoldWaveOnRing, $"Frame {frame}: expected at least one wave holding at radius {state.Radius:F2}");
            if (state.Radius <= 550)
                Assert.True(hasVisibleBorderBulletOnRing, $"Frame {frame}: expected visible Big bullet on ring radius {state.Radius:F2}");
        }

        Assert.True(entered);
    }

    [Fact]
    public void DominionWaveEntersFromOffscreenHoldsExitsOffscreenAndCleansUp()
    {
        BossEntity boss = StageCatalog.BuildPracticeBoss(StageCatalog6.Stage6().CreateBoss!, 0);
        var bullets = new BulletManager();

        Stage6Spells.DominionState? state = null;
        Stage6Spells.DominionWave? trackedWave = null;
        var seenWaves = new HashSet<Stage6Spells.DominionWave>();

        double? prevInflowRadialGap = null;
        double? prevOutflowRadialGap = null;
        bool sawHold = false;
        bool sawOutflowOffscreen = false;
        bool waveRemoved = false;

        for (int frame = 0; frame < 600; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();

            if (boss.Stage6Pattern is not Stage6Spells.DominionState dominion)
                continue;

            if (state == null)
            {
                state = dominion;
                foreach (Stage6Spells.DominionWave initialWave in state.Waves)
                    seenWaves.Add(initialWave);
                continue;
            }

            if (trackedWave == null)
            {
                foreach (Stage6Spells.DominionWave wave in state.Waves)
                {
                    if (seenWaves.Add(wave) && wave.Age == 1)
                    {
                        trackedWave = wave;
                        foreach (BulletEntity? bullet in wave.Bullets)
                        {
                            Assert.NotNull(bullet);
                            Assert.True(bullet!.Alive);
                            Assert.False(IsInsideField(bullet));
                        }
                        break;
                    }
                }
                continue;
            }

            if (!state.Waves.Contains(trackedWave))
            {
                waveRemoved = true;
                Assert.True(sawHold);
                Assert.True(sawOutflowOffscreen);
                foreach (BulletEntity? bullet in trackedWave.Bullets)
                    Assert.True(bullet == null || !bullet.Alive);
                break;
            }

            // wave.Age was incremented at the end of Dominion(), so last applied age is wave.Age - 1.
            int appliedAge = trackedWave.Age - 1;
            BulletEntity sample = trackedWave.Bullets.First(b => b is { Alive: true })!;
            double dist = DistanceToBoss(boss, sample);
            double gap = dist - state.Radius;

            if (appliedAge < 84)
            {
                if (prevInflowRadialGap.HasValue)
                    Assert.True(gap <= prevInflowRadialGap.Value + 1e-3,
                        $"Inflow gap should shrink: prev={prevInflowRadialGap.Value:F3}, curr={gap:F3}");
                prevInflowRadialGap = gap;
            }
            else if (appliedAge < 180)
            {
                sawHold = true;
                Assert.True(Math.Abs(gap) <= 1e-3, $"Hold phase should stay on ring: gap={gap:F3}");
            }
            else
            {
                if (prevOutflowRadialGap.HasValue)
                    Assert.True(gap >= prevOutflowRadialGap.Value - 1e-3,
                        $"Outflow gap should grow: prev={prevOutflowRadialGap.Value:F3}, curr={gap:F3}");
                prevOutflowRadialGap = gap;

                if (appliedAge >= 260)
                {
                    sawOutflowOffscreen = true;
                    foreach (BulletEntity? bullet in trackedWave.Bullets)
                    {
                        Assert.NotNull(bullet);
                        Assert.False(IsInsideField(bullet!));
                    }
                }
            }
        }

        Assert.NotNull(trackedWave);
        Assert.True(waveRemoved, "Tracked wave should be removed and cleaned up after leaving offscreen");
    }

    [Fact]
    public void CancelledDominionBulletsDoNotMoveOrResurrectAndNewWaveRestoresRing()
    {
        BossEntity boss = StageCatalog.BuildPracticeBoss(StageCatalog6.Stage6().CreateBoss!, 0);
        var bullets = new BulletManager();

        Stage6Spells.DominionState? state = null;
        for (int frame = 0; frame < 240; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
            state = boss.Stage6Pattern as Stage6Spells.DominionState;
        }

        Assert.NotNull(state);
        var cancelledSnapshots = state!.Waves
            .SelectMany(w => w.Bullets)
            .Where(b => b is { Alive: true })
            .Select(b => (Bullet: b!, b!.X, b.Y))
            .ToList();
        Assert.NotEmpty(cancelledSnapshots);

        bullets.CancelAllEnemyBullets(PlayerX, PlayerY);
        foreach ((BulletEntity bullet, _, _) in cancelledSnapshots)
            Assert.True(bullet.CancelTimer > 0);

        bool ringRestored = false;
        // CancelAllEnemyBullets clears both the active ring wave and any incoming offscreen wave,
        // so the next freshly spawned wave arrives on the ring within Interval (70) + InFrames (84) frames.
        for (int frame = 0; frame < 160; frame++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();

            foreach ((BulletEntity bullet, double x, double y) in cancelledSnapshots)
            {
                if (bullet.Alive)
                {
                    Assert.True(bullet.CancelTimer > 0);
                    Assert.Equal(x, bullet.X);
                    Assert.Equal(y, bullet.Y);
                }
            }

            foreach (Stage6Spells.DominionWave wave in state.Waves)
            {
                foreach (BulletEntity? bullet in wave.Bullets)
                {
                    if (bullet is not { Alive: true } || bullet.CancelTimer > 0)
                        continue;
                    if (Math.Abs(DistanceToBoss(boss, bullet) - state.Radius) <= 1e-3 && IsInsideField(bullet))
                        ringRestored = true;
                }
            }
        }

        foreach ((BulletEntity bullet, _, _) in cancelledSnapshots)
            Assert.False(bullet.Alive);

        Assert.True(ringRestored, "A new wave should reach the ring within one wave interval after cancel");
    }
}
