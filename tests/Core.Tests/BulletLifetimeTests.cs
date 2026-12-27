using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Tests;

public class BulletLifetimeTests
{
    private const double Dt = 1.0 / 60;

    [Fact]
    public void SlowSpoolRingRemainsActiveUntilTheWholeSpriteLeaves()
    {
        var shots = new BulletManager();
        var boss = new BossEntity("Arachne", 100, 288, 100);
        ArachneSpells.LuxuriousSpool(boss, shots, 45, Dt, 288, 560);
        var shot = shots.EnemyBullets.First(b => b.Vy > .65);
        for (int frame = 0; frame < 1000; frame++)
        {
            shots.Update(Dt, 288, 560);
            shots.Compact();
            if (shot.Y - shot.VisualRadius <= BulletManager.AreaHeight)
                Assert.Contains(shot, shots.EnemyBullets);
            if (frame == 600)
            {
                Assert.False(shot.Harmless);
                Assert.True(BulletManager.HitsPlayer(shot, shot.X, shot.Y, 1));
            }
        }
        Assert.Empty(shots.EnemyBullets);
    }

    [Fact]
    public void NecronEmbersFireInWavesWithLongPauses()
    {
        var shots = new BulletManager();
        var boss = new BossEntity("Necron", 100);
        for (int frame = 0; frame < 168; frame++)
        {
            shots.Update(Dt, 288, 560);
            Stage5Spells.NecronFrenzy(boss, shots, frame + 1, Dt, 288, 560);
            var fresh = shots.EnemyBullets.Where(b => b.Kind == BulletKind.Dot && b.Age == 0).ToArray();
            int step = frame % 84;
            Assert.Equal(step <= 16 && step % 2 == 0 ? 10 : 0, fresh.Length);
            Assert.Equal(frame % 28 == 0 ? 24 : 0,
                shots.EnemyBullets.Count(b => b.Kind == BulletKind.Big && b.Age == 0));
            Assert.Equal(fresh.Length / 2, fresh.Count(b => b.TurnRate > 0));
            Assert.Equal(fresh.Length / 2, fresh.Count(b => b.TurnRate < 0));
            foreach (var b in fresh)
            {
                Assert.InRange(b.BaseSpeed, 2.5, 3.7);
                Assert.InRange(b.MaxSpeed, 4, 5.2);
            }
        }

        var live = shots.EnemyBullets.Where(b => b.Kind == BulletKind.Dot && b.Alive).ToArray();
        Assert.NotEmpty(live);
        foreach (var b in live)
        {
            Assert.Equal(0, b.TurnRate);
            Assert.Equal(b.MaxSpeed, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy), 6);
        }
    }

    [Fact]
    public void NecronEmbersFlyOutBeforeRemoval()
    {
        var shots = new BulletManager();
        var boss = new BossEntity("Necron", 100);
        Stage5Spells.NecronFrenzy(boss, shots, 1, Dt, 288, 560);
        var embers = shots.EnemyBullets.Where(b => b.Kind == BulletKind.Dot).ToArray();
        Assert.Equal(10, embers.Length);
        for (int frame = 0; frame < 1500; frame++)
        {
            shots.Update(Dt, 288, 560);
            shots.Compact();
            foreach (var b in embers)
            {
                double r = b.VisualRadius;
                if (b.X >= -r && b.X <= BulletManager.AreaWidth + r &&
                    b.Y >= -r && b.Y <= BulletManager.AreaHeight + r)
                    Assert.True(b.Alive);
            }
        }
        Assert.Empty(shots.EnemyBullets);
    }

    [Fact]
    public void ExpandingRingPassesEdgeBeforeRemoval()
    {
        var shot = new BulletEntity(50, 50, 0, 0)
        {
            Orbiting = true, OrbitCenterX = 50, OrbitCenterY = 50, OrbitGrow = 2, Lifetime = 2
        };
        for (int i = 0; i < 26; i++)
            shot.Update(Dt, 0, 0, 100, 100);
        Assert.True(shot.Alive);
        Assert.Equal(102, shot.X);
        for (int i = 0; i < 40 && shot.Alive; i++)
            shot.Update(Dt, 0, 0, 100, 100);
        Assert.False(shot.Alive);
    }

    [Fact]
    public void TurningShotExitsInsteadOfLoopingForever()
    {
        var shot = BulletEntity.CreateAngle(288, 350, 0, 2, lifetime: 20);
        shot.TurnRate = .04;
        for (int i = 0; i < 21; i++)
            shot.Update(Dt, 0, 0);
        Assert.True(shot.Alive);
        Assert.Equal(.8, shot.Angle, 8);
        for (int i = 0; i < 500 && shot.Alive; i++)
            shot.Update(Dt, 0, 0);
        Assert.False(shot.Alive);
        Assert.True(shot.X > BulletManager.AreaWidth || shot.Y > BulletManager.AreaHeight);
    }

    [Fact]
    public void CancellationStillWorksAfterLifetime()
    {
        var shot = BulletEntity.CreateAngle(100, 100, 0, 1, lifetime: 1);
        shot.Update(Dt, 0, 0);
        shot.Update(Dt, 0, 0);
        Assert.True(shot.Alive);
        shot.StartCancel();
        for (int frame = 0; frame < shot.CancelDuration; frame++)
            shot.Update(Dt, 0, 0);
        Assert.False(shot.Alive);
        Assert.Equal(102, shot.X);
    }

    [Fact]
    public void TimedEffectsAndCancellationStillEndOnSchedule()
    {
        var shots = new BulletManager();
        shots.AddPlayerBullet(new BulletEntity(10, 10, 1, 0) { Lifetime = 1 });
        shots.AddEnemyBullet(new BulletEntity(10, 10, 1, 0) { Lifetime = 1, Harmless = true });
        shots.AddEnemyBullet(new BulletEntity(10, 10, 1, 0) { Lifetime = 1, IgnoreOffscreen = true });
        shots.AddEnemyBullet(new BulletEntity(10, 10, 0, 0) { Lifetime = 1 });
        shots.AddEnemyBullet(new BulletEntity(10, 10, 1, 0) { Lifetime = 1, Kind = BulletKind.Beam });
        var timed = new BulletEntity(10, 10, 1, 0) { Lifetime = 1, ExplodeOnExpire = true };
        shots.AddEnemyBullet(timed);
        shots.Update(Dt, 0, 0);
        shots.Update(Dt, 0, 0);
        shots.Compact();
        Assert.Empty(shots.PlayerBullets);
        Assert.Same(timed, Assert.Single(shots.EnemyBullets));
        Assert.True(timed.CancelTimer > 0);
    }
}
