using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    private sealed record SeedPattern(int[] Positions, double Left, double Right, double Reach, double Drop, int Y);
    private static readonly SeedPattern[] SeedPatterns =
    [
        new([72, 144, 288, 432, 528], .90, .90, 92, 142, 34),
        new([24, 96, 192, 288, 384, 480], -.75, -.75, 84, 156, 46),
        new([72, 216, 288, 360, 504], .70, -.70, 108, 132, 30),
        new([72, 144, 240, 312, 408, 480, 552], -.45, .45, 78, 162, 54),
        new([36, 168, 240, 312, 456, 540], .55, .95, 96, 146, 38),
        new([24, 120, 192, 264, 336, 408, 504], -.95, -.50, 88, 168, 50),
    ];

    private sealed class Vine
    {
        private readonly (double X, double Y)[] _points = new (double, double)[23];
        private readonly double[] _distance = new double[23];
        public double Length => _distance[^1];

        public Vine(double x, double y, double reach, double drop, double bend)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                double t = i / 22.0, u = 1 - t;
                double a = 3 * u * u * t, b = 3 * u * t * t, c = t * t * t;
                _points[i] = (x + reach * (a * (.52 + .26 * bend) + b * (.96 - .30 * bend) + c),
                    y + drop * (a * .06 + b * .62 + c));
                if (i > 0)
                {
                    double dx = _points[i].X - _points[i - 1].X, dy = _points[i].Y - _points[i - 1].Y;
                    _distance[i] = _distance[i - 1] + Math.Sqrt(dx * dx + dy * dy);
                }
            }
        }

        public (double X, double Y, double Angle) Sample(double distance)
        {
            int i = Array.BinarySearch(_distance, distance);
            i = Math.Clamp(i < 0 ? ~i : i, 1, _points.Length - 1);
            double t = Math.Clamp((distance - _distance[i - 1]) / (_distance[i] - _distance[i - 1]), 0, 1);
            var (x0, y0) = _points[i - 1];
            var (x1, y1) = _points[i];
            return (Mix(x0, x1, t), Mix(y0, y1, t), Aim(x0, y0, x1, y1));
        }
    }

    private sealed class Seed(double x, double y, int landing, SeedPattern pattern, double reach)
    {
        public readonly double X = x;
        public double Y = y;
        public readonly int Landing = landing;
        public readonly SeedPattern Pattern = pattern;
        public readonly double Reach = reach;
        public int Age;
        public Vine? Left, Right;
        public int LeftClock, RightClock;
    }

    private sealed class VineShot(BulletEntity bullet, Vine path, double speed)
    {
        public readonly BulletEntity Bullet = bullet;
        public readonly Vine Path = path;
        public readonly double Speed = speed;
        public double Distance;
    }

    private sealed class WoodsState
    {
        public int Round, RoundClock = 220, Seek = 10, SeekIndex, Shots;
        public readonly List<Seed> Seeds = new();
        public readonly List<Seed> Ready = new();
        public readonly List<VineShot> ShotsOnVines = new();
    }

    internal static void WyldWoods(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not WoodsState state)
            boss.ExtraPattern = state = new WoodsState();
        double ramp = Math.Min(1, t / 3720.0);
        int interval = (int)Math.Round(Mix(11, 6, ramp));
        state.Seeds.RemoveAll(static seed => seed.Age >= 270);
        state.Ready.Clear();
        foreach (Seed seed in state.Seeds)
        {
            if (seed.Y < seed.Landing)
            {
                seed.Y = Math.Min(seed.Landing, seed.Y + 2.4);
                if (seed.Y >= seed.Landing)
                    state.Ready.Add(seed);
                continue;
            }
            int age = ++seed.Age;
            if (age == 14)
            {
                seed.Left = new Vine(seed.X, seed.Y, -seed.Reach, seed.Pattern.Drop, seed.Pattern.Left * (1 + .85 * ramp));
                seed.Right = new Vine(seed.X, seed.Y, seed.Reach, seed.Pattern.Drop, seed.Pattern.Right * (1 + .85 * ramp));
            }
            if (age > 240)
                continue;
            if (age < 240)
                state.Ready.Add(seed);
            if (age == 30)
            {
                seed.LeftClock = seed.RightClock = interval;
            }
            if (age > 34 && seed.Left is { } left && ++seed.LeftClock >= interval)
            {
                WoodsShot(manager, state, left, 2.1 + .5 * ramp);
                seed.LeftClock = 0;
            }
            if (age > 34 + Math.Max(1, interval / 2) && seed.Right is { } right && ++seed.RightClock >= interval)
            {
                WoodsShot(manager, state, right, 2.1 + .5 * ramp);
                seed.RightClock = 0;
            }
        }
        AdvanceWoodsShots(state);
        if (state.Ready.Count > 0 && --state.Seek == 0)
        {
            Seed seed = state.Ready[state.SeekIndex++ % state.Ready.Count];
            Shot(manager, seed.X, seed.Y, Aim(seed.X, seed.Y, px, py), 2.3 + .7 * ramp,
                BulletKind.Scale, 2.5, new(150, 235, 130));
            state.Seek = (int)Math.Round(Mix(12, 8, ramp));
        }
        if (++state.RoundClock >= (int)Math.Round(Mix(220, 150, ramp)))
        {
            SeedPattern pattern = SeedPatterns[state.Round++ % SeedPatterns.Length];
            for (int i = 0; i < pattern.Positions.Length; i++)
                state.Seeds.Add(new Seed(pattern.Positions[i], -26 - i % 2 * 16,
                    pattern.Y + i % 3 * 10, pattern, pattern.Reach * (1 + .28 * ramp)));
            state.RoundClock = 0;
        }
    }

    private static void WoodsShot(BulletManager manager, WoodsState state, Vine path, double speed)
    {
        var (x, y, angle) = path.Sample(0);
        BulletEntity bullet = Shot(manager, x, y, angle, 0, BulletKind.Circle, 2.4,
            state.Shots++ % 3 == 0 ? new(216, 255, 176) : new(152, 226, 120));
        state.ShotsOnVines.Add(new VineShot(bullet, path, speed));
    }

    private static void AdvanceWoodsShots(WoodsState state)
    {
        for (int i = state.ShotsOnVines.Count - 1; i >= 0; i--)
        {
            VineShot shot = state.ShotsOnVines[i];
            BulletEntity bullet = shot.Bullet;
            if (!bullet.Alive || bullet.CancelTimer > 0)
            {
                state.ShotsOnVines.RemoveAt(i);
                continue;
            }
            shot.Distance += shot.Speed;
            var (x, y, angle) = shot.Path.Sample(shot.Distance);
            (bullet.X, bullet.Y, bullet.Angle) = (x, y, angle);
            if (shot.Distance >= shot.Path.Length)
            {
                Velocity(bullet, angle, shot.Speed);
                state.ShotsOnVines.RemoveAt(i);
            }
        }
    }

    private static readonly (int X, int Y, int Wait)[][] MinePatterns =
    [
        [(288, 292, 0)],
        [(96, 300, 0), (192, 262, 10), (288, 238, 20), (384, 262, 10), (480, 300, 0)],
        [(72, 320, 0), (160, 250, 10), (248, 300, 20), (328, 300, 20), (416, 250, 10), (504, 320, 0)],
        [(48, 214, 0), (128, 296, 10), (208, 226, 20), (288, 320, 30), (368, 226, 20), (448, 296, 10), (528, 214, 0)],
        [(60, 320, 10), (150, 250, 0), (240, 214, 20), (336, 214, 20), (426, 250, 0), (516, 320, 10), (288, 340, 30)],
    ];

    internal sealed class Ripple(double x, double y, double size = 1, int alpha = 170)
    {
        public readonly double X = x, Y = y, Size = size;
        public readonly int Alpha = alpha;
        public int Age;
    }

    internal sealed class LeechState
    {
        public int Round, RoundClock = 1, KnifeClock = 1, Waves, Serial;
        public double KnifePhase = -Down;
        public readonly List<(int X, double Y, int Frame)> Pending = new();
        public readonly List<Mine> Mines = new();
        public readonly List<Ripple> Splashes = new();
    }

    internal sealed class Mine(BulletEntity bullet, double stop)
    {
        public readonly BulletEntity Bullet = bullet;
        public readonly double Stop = stop;
        public int Charge;
    }

    internal static void LeechSupreme(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not LeechState state)
            boss.ExtraPattern = state = new LeechState();
        boss.MoveTo(Center, 112);
        double ramp = Math.Min(1, t / 3240.0);
        state.Splashes.RemoveAll(static splash => ++splash.Age >= 66);
        if (--state.RoundClock == 0)
        {
            state.RoundClock = (int)Math.Round(Mix(258, 186, ramp));
            int pattern = state.Round == 0 ? 0 : 1 + (state.Round - 1) % (MinePatterns.Length - 1);
            state.Round++;
            foreach (var (x, y, wait) in MinePatterns[pattern])
                state.Pending.Add((x, y + 16 * ramp, t + Math.Max(0, wait - 1)));
        }
        for (int i = 0; i < state.Mines.Count;)
        {
            Mine mine = state.Mines[i];
            BulletEntity bullet = mine.Bullet;
            if (!bullet.Alive || bullet.CancelTimer > 0)
            {
                state.Mines.RemoveAt(i);
                continue;
            }
            if (mine.Charge == 0 && bullet.Y >= mine.Stop)
            {
                bullet.Y = mine.Stop;
                bullet.Vy = 0;
                mine.Charge = 22;
                state.Splashes.Add(new Ripple(bullet.X, bullet.Y, .55, 93));
            }
            else if (mine.Charge > 0 && --mine.Charge == 0)
            {
                bullet.Alive = false;
                state.Mines.RemoveAt(i);
                double angle = state.Waves * 2.399963;
                LeechWave(manager, bullet, 20 + (int)Math.Round(2 * ramp), angle, 2.05 + .45 * ramp, 3,
                    state.Waves++ % 2 == 0 ? new(214, 255, 238) : new(128, 235, 196));
                int inner = 10 + (int)Math.Round(ramp);
                LeechWave(manager, bullet, inner, angle + Math.PI / inner, 1.35 + .45 * ramp, 2.4, new(128, 235, 196));
                state.Splashes.Add(new Ripple(bullet.X, bullet.Y));
                continue;
            }
            i++;
        }
        for (int i = 0; i < state.Pending.Count && state.Mines.Count < 9;)
        {
            var (x, y, frame) = state.Pending[i];
            if (frame > t)
            {
                i++;
                continue;
            }
            state.Pending.RemoveAt(i);
            var bomb = Shot(manager, x, -34, Down, 2.15 + .55 * ramp, BulletKind.Big, 5.2,
                state.Serial++ % 2 == 0 ? new(104, 208, 120) : new(196, 255, 176), 1200);
            state.Mines.Add(new Mine(bomb, y));
        }
        if (--state.KnifeClock == 0)
        {
            state.KnifeClock = (int)Math.Round(Mix(5, 3, ramp));
            for (int arm = 0; arm < 6; arm++)
            {
                var knife = Shot(manager, boss.X, boss.Y, state.KnifePhase + arm * Tau / 6, 3.05 + .45 * ramp,
                    BulletKind.Knife, 2.5, new(170, 246, 214));
                knife.WobbleAmp = .9;
                knife.WobbleFreq = .34;
                knife.Brake = .009;
                knife.BrakeFloor = 2.1;
            }
            state.KnifePhase += .30 + .10 * ramp;
        }
    }

    private static void LeechWave(BulletManager manager, BulletEntity bomb, int count, double angle,
        double speed, double radius, BulletColor color)
    {
        for (int i = 0; i < count; i++)
        {
            double direction = angle + i * Tau / count;
            var bullet = Shot(manager, bomb.X + 6 * Math.Cos(direction), bomb.Y + 6 * Math.Sin(direction),
                direction, speed, BulletKind.Circle, radius, color, 1200);
            bullet.Brake = .014;
            bullet.BrakeFloor = .60;
        }
    }
}
