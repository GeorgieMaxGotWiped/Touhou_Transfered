using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    private static readonly BulletColor RiftPurple = new(151, 104, 255);
    private static readonly BulletColor RiftBlue = new(74, 173, 255);
    private static readonly BulletColor RiftWhite = new(218, 229, 255);

    internal sealed class RiftState
    {
        public int Skip, Flash, Charges, ChargeDecay, Rings, Route;
        public int JumpClock = 390, RingClock = 1, SeekClock = 1, CrumbClock = 1;
        public readonly List<RiftTrail> Trails = new();
        public readonly List<RiftPlatform> Platforms = new();
        public readonly Dictionary<BulletEntity, bool> HarmlessBeforeSkip = new();
    }

    internal sealed class RiftPlatform(int route)
    {
        public readonly int Route = route;
        public int Age;
        public double X, Y, Angle, Progress;
        public bool Collected;
    }

    internal sealed class RiftTrail(BulletEntity bullet)
    {
        private readonly Vector2[] _positions = new Vector2[242];
        private int _head, _count;
        public readonly BulletEntity Bullet = bullet;

        public void Record()
        {
            _positions[_head] = new((float)Bullet.X, (float)Bullet.Y);
            _head = (_head + 1) % _positions.Length;
            _count = Math.Min(_count + 1, _positions.Length);
        }

        public (Vector2 Position, double Angle) LookBack(int frames)
        {
            if (_count <= 1)
                return (new Vector2((float)Bullet.X, (float)Bullet.Y), Bullet.Angle);
            int offset = Math.Min(frames, _count - 1);
            int index = (_head + _positions.Length - 1 - offset) % _positions.Length;
            Vector2 position = _positions[index];
            if (offset == _count - 1)
                return (position, Bullet.Angle);
            Vector2 delta = position - _positions[(index + _positions.Length - 1) % _positions.Length];
            return (position, delta.LengthSquared() > 0 ? Math.Atan2(delta.Y, delta.X) : Bullet.Angle);
        }
    }

    internal static void Riftwalker(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not RiftState state)
            boss.ExtraPattern = state = new RiftState();
        double ramp = Math.Min(1, t / 3300.0);
        state.Flash = Math.Max(0, state.Flash - 1);
        boss.MoveTo(Center + Math.Sin(t * .007) * 84, 118 + Math.Sin(t * .011) * 18);
        state.Trails.RemoveAll(static entry => !entry.Bullet.Alive || entry.Bullet.CancelTimer > 0);
        if (state.Charges > 0 && --state.ChargeDecay == 0)
        {
            state.Charges--;
            state.ChargeDecay = 600;
        }
        if (--state.CrumbClock == 0)
        {
            state.Platforms.Add(new RiftPlatform(state.Route++ % 5));
            state.CrumbClock = 96;
        }
        UpdateRiftPlatforms(state, px, py, ramp);
        if (--state.RingClock == 0)
        {
            state.RingClock = 16;
            RiftRing(boss, manager, state, t, ramp);
        }
        if (--state.SeekClock == 0)
        {
            state.SeekClock = (int)Mix(52, 34, ramp);
            double aim = Aim(boss.X, boss.Y, px, py);
            for (int i = -2; i <= 2; i++)
            {
                BulletEntity bullet = Shot(manager, boss.X, boss.Y, aim + i * .15, 3 + .55 * ramp,
                    BulletKind.Rice, 2.7, i == 0 ? RiftPurple : RiftBlue, 1200);
                bullet.TurnRate = i * .0016;
                state.Trails.Add(new RiftTrail(bullet));
            }
        }
        foreach (RiftTrail trail in state.Trails)
        {
            trail.Bullet.IgnoreOffscreen = trail.Bullet.Orbiting;
            trail.Record();
        }
        if (state.Skip > 0)
        {
            state.Skip--;
            manager.EnemyPauseFrames = Math.Max(manager.EnemyPauseFrames, state.Skip);
            RiftSuppressCollision(manager, state);
        }
        else
        {
            RestoreRiftCollision(state);
        }
        if (--state.JumpClock == 0)
        {
            state.JumpClock = RiftJumpInterval(state, ramp);
            state.Skip = 18;
            state.Flash = 72;
            manager.EnemyPauseFrames = Math.Max(manager.EnemyPauseFrames, state.Skip);
            int rewind = (int)Mix(180, 240, ramp);
            int count = state.Trails.Count;
            for (int i = 0; i < count; i++)
            {
                RiftTrail trail = state.Trails[i];
                BulletEntity original = trail.Bullet;
                if (!original.Alive || original.Orbiting)
                    continue;
                var (position, angle) = trail.LookBack(rewind);
                BulletEntity echo = BulletEntity.CreateAngle(position.X, position.Y, angle, 0,
                    original.Kind, original.Radius, RiftPurple, original.Lifetime);
                echo.Angle = angle;
                echo.Vx = original.Vx;
                echo.Vy = original.Vy;
                echo.BaseSpeed = original.BaseSpeed;
                echo.Age = original.Age;
                echo.TurnRate = original.TurnRate;
                echo.SpriteTint = RiftPurple;
                // 复制件保留原弹速度，直接加入敌弹列表，和源版一样不参与难度抽稀。
                echo.Harmless = true;
                manager.AddEnemyBullet(echo);
                echo.Harmless = original.Harmless;
                state.Trails.Add(new RiftTrail(echo));
            }
            RiftSuppressCollision(manager, state);
        }
    }

    private static int RiftJumpInterval(RiftState state, double ramp) =>
        Math.Max(150, (int)(Mix(390, 205, ramp) * (1 + .12 * state.Charges)));

    private static void RiftRing(BossEntity boss, BulletManager manager, RiftState state, int t, double ramp)
    {
        double phase = ++state.Rings * .19 + t * .0018;
        double spin = .012 * (1 + 1.15 * ramp) * Math.Max(.52, 1 - .095 * state.Charges);
        for (int i = 0; i < 32; i++)
        {
            double angle = phase + i * Tau / 32;
            if (state.Platforms.Exists(platform =>
                Math.Abs(Math.IEEERemainder(angle - Aim(boss.X, boss.Y, platform.X, platform.Y), Tau)) < .34))
                continue;
            double radius = 54 + i % 3 * 5;
            var bullet = Shot(manager, boss.X + radius * Math.Cos(angle), boss.Y + radius * Math.Sin(angle),
                angle, 0, BulletKind.Rice, 2.8, i % 4 == 0 ? RiftPurple : i % 5 == 0 ? RiftWhite : RiftBlue, 1200);
            bullet.Orbiting = true;
            bullet.IgnoreOffscreen = true;
            bullet.OrbitCenterX = boss.X;
            bullet.OrbitCenterY = boss.Y;
            bullet.OrbitAngle = angle;
            bullet.OrbitRadius = radius;
            bullet.OrbitSpeed = spin;
            bullet.OrbitGrow = 1.08 * (.88 + i % 4 * .07);
            bullet.OrbitBreak = 224;
            bullet.OrbitBreakSpeed = 2.45;
            bullet.OrbitBreakInField = true;
            state.Trails.Add(new RiftTrail(bullet));
        }
    }

    private static void UpdateRiftPlatforms(RiftState state, double px, double py, double ramp)
    {
        for (int i = 0; i < state.Platforms.Count;)
        {
            RiftPlatform platform = state.Platforms[i];
            platform.Age++;
            double progress = platform.Progress += 1.0 / 270;
            if (progress >= 1)
            {
                state.Platforms.RemoveAt(i);
                continue;
            }
            i++;
            (platform.X, platform.Y) = RiftRoute(platform.Route, progress);
            var (prevX, prevY) = RiftRoute(platform.Route, Math.Max(0, progress - .003));
            var (nextX, nextY) = RiftRoute(platform.Route, Math.Min(1, progress + .003));
            platform.Angle = Aim(prevX, prevY, nextX, nextY);
            double c = Math.Cos(platform.Angle), s = Math.Sin(platform.Angle);
            bool OnPlatform(double x, double y, double padding)
            {
                double dx = x - platform.X, dy = y - platform.Y;
                return Math.Abs(c * dx + s * dy) <= 16 + padding &&
                    Math.Abs(-s * dx + c * dy) <= 12 + padding;
            }
            if (!platform.Collected && OnPlatform(px, py, 5))
            {
                platform.Collected = true;
                state.Charges = Math.Min(5, state.Charges + 1);
                state.ChargeDecay = 600;
                state.JumpClock = Math.Min(RiftJumpInterval(state, ramp), state.JumpClock + 34);
            }
            foreach (RiftTrail trail in state.Trails)
                if (!trail.Bullet.Harmless && OnPlatform(trail.Bullet.X, trail.Bullet.Y, 8))
                    trail.Bullet.Alive = false;
        }
    }

    private static void RiftSuppressCollision(BulletManager manager, RiftState state)
    {
        foreach (BulletEntity bullet in manager.EnemyBullets)
        {
            state.HarmlessBeforeSkip.TryAdd(bullet, bullet.Harmless);
            bullet.Harmless = true;
        }
    }

    internal static void RestoreRiftCollision(RiftState state)
    {
        foreach (var (bullet, harmless) in state.HarmlessBeforeSkip)
            bullet.Harmless = harmless;
        state.HarmlessBeforeSkip.Clear();
    }

    private static (double X, double Y) RiftRoute(int route, double p) => route switch
    {
        0 => (24 + (Width - 48) * p, Height * (.46 + .17 * Math.Sin(Tau * p))),
        1 => (Width - 24 - (Width - 48) * p, Height * (.34 + .22 * Math.Sin(Tau * p + .8))),
        2 => (Width * (.18 + .64 * Math.Pow(Math.Sin(Math.PI * p), 2)), -8 + (Height + 16) * p),
        3 => (24 + (Width - 48) * p, Height * (.80 - .58 * p) + 42 * Math.Sin(Tau * p)),
        _ => (Center + Width * .35 * Math.Sin(Tau * p + .3), 26 + (Height - 52) * p),
    };
}
