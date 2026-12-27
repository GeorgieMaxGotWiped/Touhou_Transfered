using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Tests;

public class LaserMotionTests
{
    [Fact]
    public void TravelingLaserClipsCollisionToVisibleSegment()
    {
        const double dt = 1.0 / 60;
        var shots = new BulletManager();
        var laser = BulletEntity.CreateTravelingLaser(288, 100, Math.PI / 2, 10);
        shots.AddEnemyBullet(laser);
        bool entered = false, full = false, left = false, clipped = true;
        for (int i = 0; i < 120 && laser.Alive; i++)
        {
            var span = LaserMotion.Segment(laser);
            if (span.Length > 0)
            {
                entered |= span.Y < 1 && span.Length < 80 && span.Radius < laser.CollisionRadius;
                full |= Math.Abs(span.Length - 2 * laser.LaserHalfLength) < 1e-6 && span.Radius == laser.CollisionRadius;
                left |= span.Y > 600 && span.Radius < laser.CollisionRadius;
                clipped &= span.Y >= -1e-6 && span.Y + span.Length <= 670.000001 &&
                    BulletManager.HitsPlayer(laser, 288, span.Y + span.Length / 2, 1) &&
                    !BulletManager.HitsPlayer(laser, 288, span.Y + span.Length + 8, 1);
            }
            shots.Update(dt, 288, 560);
        }
        Assert.True(entered);
        Assert.True(full);
        Assert.True(left);
        Assert.True(clipped);
        Assert.False(laser.Alive);
    }

    [Fact]
    public void WatcherWarningMatchesBeamAndRetracts()
    {
        const double dt = 1.0 / 60;
        var shots = new BulletManager();
        var boss = new BossEntity("Watcher", 500)
        {
            Phase = BossPhase.NonSpell, NonSpellFunc = Stage3Spells.WatcherGaze, NonSpellTimer = 54
        };
        double? warningAngle = Stage3Spells.GazeWarning(boss);
        boss.NonSpellTimer = 72;
        Stage3Spells.WatcherGaze(boss, shots, 72, 288, 560);
        var beam = shots.EnemyBullets.First(b => b.Kind == BulletKind.Beam);
        Assert.Equal(warningAngle, beam.Angle);
        Assert.Null(Stage3Spells.GazeWarning(boss));
        double start = beam.BeamLength;
        for (int i = 0; i < 12; i++)
            shots.Update(dt, 288, 560);
        bool extended = start < 40 && beam.BeamLength == 430 && beam.CollisionRadius == 3;
        for (int i = 0; i < 13; i++)
            shots.Update(dt, 288, 560);
        Assert.True(extended);
        Assert.True(beam.Alive);
        Assert.Equal(start, beam.BeamLength);
    }

    [Fact]
    public void AtomizingRayHitsOnlyWhenBeamReachesTarget()
    {
        const double dt = 1.0 / 60;
        var shots = new BulletManager();
        var boss = new BossEntity("Kaeman", 500);
        for (int i = 1; i <= 104; i++)
            Stage6Spells.AtomizingRay(boss, shots, i, dt, 288, 560);
        var ray = (Stage6Spells.RayState)boss.Stage6Pattern!;
        var target = ray.Origin + new System.Numerics.Vector2(0, 200);
        bool charging = !ray.Hits(target, 1.5);
        for (int i = 105; i <= 121; i++)
            Stage6Spells.AtomizingRay(boss, shots, i, dt, 288, 560);
        bool live = ray.Hits(ray.Origin + Stage6Spells.Direction(ray.Angle) * 200, 1.5);
        for (int i = 122; i <= 643; i++)
            Stage6Spells.AtomizingRay(boss, shots, i, dt, 288, 560);
        Assert.True(charging);
        Assert.True(live);
        Assert.True(ray.Length < 10);
        Assert.False(ray.Hits(target, 1.5));
    }
}
