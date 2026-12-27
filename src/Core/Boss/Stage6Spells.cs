using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class Stage6Spells
{
    private const float Width = 576;
    private const float Height = 670;
    private const float Center = Width / 2;
    private static readonly Vector2 RelicCenter = new(Center, 258);
    internal static readonly BulletColor[] RelicColors =
        [new(255, 74, 74), new(255, 148, 58), new(66, 208, 98), new(66, 176, 228), new(186, 84, 238)];

    private static Vector2 Position(BossEntity boss) => new((float)boss.X, (float)boss.Y);
    internal static Vector2 Direction(double angle) => new((float)Math.Cos(angle), (float)Math.Sin(angle));
    private static double Bearing(Vector2 delta) => Math.Atan2(delta.Y, delta.X);
    private static double PositiveAngle(double angle) => (angle % Math.Tau + Math.Tau) % Math.Tau;
    private static double Ease(double value) => value * value * (3 - 2 * value);
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    internal static BulletEntity Fire(BulletManager bullets, Vector2 origin, double angle, double speed,
        BulletKind kind, double radius, BulletColor color, int lifetime = 600)
    {
        var bullet = BulletEntity.CreateAngle(origin.X, origin.Y, angle, speed, kind, radius, color);
        bullet.Lifetime = lifetime;
        bullets.AddEnemyBullet(bullet);
        return bullet;
    }

    internal static void Ring(BulletManager bullets, Vector2 origin, int count, double angle, double speed,
        BulletKind kind, double radius, BulletColor color, int lifetime = 600)
    {
        for (int i = 0; i < count; i++)
            Fire(bullets, origin, angle + i * Math.Tau / count, speed, kind, radius, color, lifetime);
    }

    internal static void Fan(BulletManager bullets, Vector2 origin, int count, double angle, double spacing,
        double speed, BulletKind kind, double radius, BulletColor color, int lifetime = 600)
    {
        for (int i = 0; i < count; i++)
            Fire(bullets, origin, angle + (i - (count - 1) / 2.0) * spacing, speed, kind, radius, color, lifetime);
    }

    public static void NonSpell(BossEntity boss, BulletManager bullets, int t, double px, double py) =>
        NonSpell1(boss, bullets, t, px, py);

    private const int DominionRingSlots = 60;
    private const int DominionArcCount = 40;
    private const int DominionWaveInFrames = 84;
    private const int DominionWaveHoldFrames = 96;
    private const int DominionWaveOutFrames = 84;
    private const int DominionWaveTotalFrames = DominionWaveInFrames + DominionWaveHoldFrames + DominionWaveOutFrames;
    private const int DominionWaveInterval = 70;
    private const double DominionSpinSpeed = 0.003;
    private const double DominionSwirlAmp = 0.10;
    private const double DominionOuterMinRadius = 700.0;
    private const double DominionOuterExtra = 160.0;

    internal sealed class DominionWave
    {
        public readonly int StartSlot;
        public readonly double PhaseOffset;
        public readonly BulletEntity?[] Bullets;
        public int Age;

        public DominionWave(int startSlot, double phaseOffset, int count)
        {
            StartSlot = startSlot;
            PhaseOffset = phaseOffset;
            Bullets = new BulletEntity?[count];
        }
    }

    internal sealed class DominionState
    {
        public readonly List<DominionWave> Waves = new();
        public double Radius;
        public double Angle = Math.PI / 6;
        public int WaveSerial;
        public int NextWaveIn;
        public bool Initialized;

        public int ActiveBorderCount
        {
            get
            {
                int count = 0;
                foreach (DominionWave wave in Waves)
                    foreach (BulletEntity? bullet in wave.Bullets)
                        if (bullet is { Alive: true })
                            count++;
                return count;
            }
        }
    }

    private static (double RadialFrac, double Swirl) DominionWaveProfile(int age)
    {
        if (age < DominionWaveInFrames)
        {
            double u = age / (double)DominionWaveInFrames;
            double frac = 1.0 - Math.Sin(u * (Math.PI * 0.5));
            return (frac, -DominionSwirlAmp * frac);
        }

        if (age < DominionWaveInFrames + DominionWaveHoldFrames)
            return (0.0, 0.0);

        double outU = Math.Min(1.0, (age - DominionWaveInFrames - DominionWaveHoldFrames) / (double)DominionWaveOutFrames);
        double outFrac = 1.0 - Math.Cos(outU * (Math.PI * 0.5));
        return (outFrac, DominionSwirlAmp * outFrac);
    }

    private static void SpawnDominionWave(DominionState state, BulletManager bullets, Vector2 origin,
        double rOuter, BulletColor color, int initialAge)
    {
        double step = Math.Tau / DominionRingSlots;
        double phaseOffset = (state.WaveSerial++ % 2) * (step * 0.5);
        double spawnBaseAngle = state.Angle - initialAge * DominionSpinSpeed + phaseOffset - DominionSwirlAmp;
        int startSlot = (int)Math.Floor((-0.84 - spawnBaseAngle) / step);

        var wave = new DominionWave(startSlot, phaseOffset, DominionArcCount) { Age = initialAge };
        (double radialFrac, double swirl) = DominionWaveProfile(initialAge);
        double radius = Lerp(state.Radius, rOuter, radialFrac);
        double baseAngle = state.Angle + phaseOffset + swirl;

        for (int i = 0; i < DominionArcCount; i++)
        {
            double angle = baseAngle + (startSlot + i) * step;
            Vector2 point = origin + Direction(angle) * (float)radius;
            var bullet = Fire(bullets, point, 0, 0, BulletKind.Big, 6, color, DominionWaveTotalFrames + 30);
            bullet.IgnoreOffscreen = true;
            wave.Bullets[i] = bullet;
        }

        state.Waves.Add(wave);
    }

    public static void Dominion(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        if (boss.Stage6Pattern is not DominionState state)
            boss.Stage6Pattern = state = new DominionState();

        boss.MoveTo(Center, 112 + Math.Sin(t * .021) * 8);
        var origin = Position(boss);
        int cycle = Math.Max(0, t - 210) % 420;
        state.Radius = t < 210 ? Lerp(620, 380, Ease(t / 210.0))
            : cycle < 180 ? 380
            : cycle < 360 ? Lerp(380, 332, Ease((cycle - 180) / 180.0))
            : Lerp(332, 380, Ease((cycle - 360) / 60.0));
        state.Angle += DominionSpinSpeed;
        var dark = new BulletColor(26, 12, 48);
        double rOuter = Math.Max(DominionOuterMinRadius, state.Radius + DominionOuterExtra);

        if (!state.Initialized)
        {
            state.Initialized = true;
            // 首帧预先铺开一圈已在环上的浪与一圈刚从屏外涌入的浪，使首帧即有持续边界环并与第 70 帧的波次节拍无缝衔接
            SpawnDominionWave(state, bullets, origin, rOuter, dark, DominionWaveInFrames);
            SpawnDominionWave(state, bullets, origin, rOuter, dark, DominionWaveInFrames - (DominionWaveInterval - 1));
            state.NextWaveIn = 2 * DominionWaveInterval - DominionWaveInFrames - 1;
        }
        else
        {
            state.NextWaveIn--;
            if (state.NextWaveIn <= 0)
            {
                SpawnDominionWave(state, bullets, origin, rOuter, dark, 0);
                state.NextWaveIn = DominionWaveInterval;
            }
        }

        double step = Math.Tau / DominionRingSlots;
        for (int w = state.Waves.Count - 1; w >= 0; w--)
        {
            DominionWave wave = state.Waves[w];
            if (wave.Age >= DominionWaveTotalFrames)
            {
                for (int i = 0; i < wave.Bullets.Length; i++)
                {
                    if (wave.Bullets[i] is { Alive: true, CancelTimer: 0 } bullet)
                        bullet.Alive = false;
                }
                state.Waves.RemoveAt(w);
                continue;
            }

            (double radialFrac, double swirl) = DominionWaveProfile(wave.Age);
            double radius = Lerp(state.Radius, rOuter, radialFrac);
            double baseAngle = state.Angle + wave.PhaseOffset + swirl;
            for (int i = 0; i < wave.Bullets.Length; i++)
            {
                if (wave.Bullets[i] is not { Alive: true, CancelTimer: 0 } bullet)
                    continue;
                Vector2 point = origin + Direction(baseAngle + (wave.StartSlot + i) * step) * (float)radius;
                bullet.X = point.X;
                bullet.Y = point.Y;
            }
            wave.Age++;
        }

        if (t % 70 == 0)
            for (int i = 0; i < 24; i++)
            {
                double angle = state.Angle + i * Math.Tau / 24;
                var bullet = Fire(bullets, origin + Direction(angle) * (float)state.Radius, angle + Math.PI,
                    .92 + i % 4 * .14, BulletKind.Big, 6, dark, 520);
                bullet.Accel = .02;
                bullet.IgnoreOffscreen = true;
            }
        if (t % 150 == 138)
            boss.CueGesture(.65);
        if (t % 150 == 0)
            for (int i = 0; i < 3; i++)
                for (int side = -1; side <= 1; side += 2)
                    for (int j = 0; j < 2; j++)
                        Fire(bullets, origin, state.Angle + i * Math.Tau / 3 + side * .03,
                            1.4 + j * .24, BulletKind.Knife, 2.3, new(150, 64, 215), 400).TurnRate = .003;
    }

    internal sealed class RelicState
    {
        public readonly Vector2[] Points = new Vector2[5];
        public double Angle = -Math.PI / 2;
        public int Volley;
    }

    public static void Relics(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        if (boss.Stage6Pattern is not RelicState state)
            boss.Stage6Pattern = state = new RelicState();

        boss.MoveTo(Center, 112 + Math.Sin(t * .021) * 8);
        state.Angle += .0052;
        float radius = (float)(140 * (1 + .10 * Math.Sin(t * .013)));
        var center = RelicCenter + new Vector2(0, (float)(Math.Sin(t * .023) * 8));
        for (int i = 0; i < state.Points.Length; i++)
            state.Points[i] = center + Direction(state.Angle + i * Math.Tau / 5) * radius;
        if (t % 8 != 0)
            return;
        for (int i = 0; i < state.Points.Length; i++)
            Ring(bullets, state.Points[i], 5, state.Angle + state.Volley * .16, 1.85, BulletKind.Rice, 2.6, RelicColors[i], 300);
        state.Volley++;
    }

    internal sealed class RayState
    {
        public Vector2 Origin;
        public readonly List<double> Angles = [Math.PI / 2];
        public int Frame;
        public int Count = 1;
        public double Angle = Math.PI / 2;
        public double Charge;
        public float Length;
        public double HalfWidth;
        public bool Active;

        public bool Hits(Vector2 player, double radius)
        {
            if (!Active || Length <= 0)
                return false;
            foreach (double angle in Angles)
            {
                var direction = Direction(angle);
                var offset = player - Origin;
                float along = Math.Clamp(Vector2.Dot(offset, direction), 0, Length);
                if ((offset - direction * along).LengthSquared() < (HalfWidth + radius) * (HalfWidth + radius))
                    return true;
            }
            return false;
        }

        public void UpdateAngles()
        {
            Angles.Clear();
            for (int k = 0; k < Count; k++)
                Angles.Add(Angle + k * Math.Tau / Count);
        }
    }

    private static readonly BulletColor[] RayColors = [new(148, 18, 32), new(192, 34, 52), new(112, 12, 24), new(86, 8, 18)];

    public static void AtomizingRay(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        const int chargeFrames = 104;
        const int rotationFrames = 540;
        if (boss.Stage6Pattern is not RayState state)
            boss.Stage6Pattern = state = new RayState();

        boss.MoveTo(Center, 305 + Math.Sin(t * .021) * 8);
        state.Origin = Position(boss);
        state.Length = new Vector2(Math.Max(state.Origin.X, Width - state.Origin.X),
            Math.Max(state.Origin.Y, Height - state.Origin.Y)).Length() + 60;
        state.Frame++;
        if (!state.Active)
        {
            state.Charge = state.Frame / (double)chargeFrames;
            if (state.Frame == chargeFrames - 30)
                boss.CueGesture(.85, special: true);
            if (state.Frame == chargeFrames)
            {
                state.Active = true;
                state.Frame = 0;
            }
            else
                return;
        }
        if (state.Frame == rotationFrames - 22 && state.Count < 6)
            boss.CueGesture(.75, special: true);
        if (state.Frame > 0)
            state.Angle += Math.Tau / state.Count / rotationFrames;
        state.UpdateAngles();
        if (state.Frame == rotationFrames)
        {
            double player = Bearing(new Vector2((float)px, (float)py) - state.Origin);
            double best = Math.Tau;
            foreach (double angle in state.Angles)
            {
                double arc = PositiveAngle(player - angle);
                if (arc < best)
                {
                    best = arc;
                    state.Angle = angle;
                }
            }
            state.Frame = 0;
            state.Count = Math.Min(6, state.Count + 1);
            state.UpdateAngles();
        }
        double reach = LaserMotion.Reach(state.Frame, rotationFrames, 18);
        state.Length *= (float)reach;
        state.HalfWidth = 8 * Math.Sqrt(reach);
        if (state.Frame > 0 && state.Frame % (10 + 4 * (state.Count - 1)) == 0)
            ScatterRayResidue(bullets, state, boss.Random);
    }

    private static void ScatterRayResidue(BulletManager bullets, RayState state, RandomSource random)
    {
        foreach (double angle in state.Angles)
            for (int d = 34; d < state.Length; d += 46 + 6 * (state.Count - 1))
            {
                var p = state.Origin + Direction(angle) * d +
                    new Vector2((float)random.Uniform(-12, 12), (float)random.Uniform(-12, 12));
                if (p.X < 10 || p.X > Width - 10 || p.Y < 10 || p.Y > Height - 10)
                    continue;
                var bullet = Fire(bullets, p, random.Uniform(0, Math.Tau), random.Uniform(.16, .72),
                    BulletKind.Rice, 2.6, RayColors[(int)random.Uniform(0, RayColors.Length)], 300);
                bullet.WobbleAmp = random.Uniform(.9, 2.4);
                bullet.WobbleFreq = random.Uniform(.014, .042);
                bullet.WobblePhase = random.Uniform(0, Math.Tau);
            }
    }

    internal sealed class SlumberState
    {
        public readonly List<BulletEntity> Incoming = new();
        public int Frame;
        public int Cycle;
        public int Absorbed;
        public int EruptLeft;
        public int EruptPerFrame;
        public bool Releasing;
    }

    private static readonly BulletColor[] SlumberColors = [new(150, 60, 220), new(125, 45, 205), new(175, 95, 255), new(100, 48, 175)];

    public static void FinalSlumber(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        if (boss.Stage6Pattern is not SlumberState state)
        {
            boss.Stage6Pattern = state = new SlumberState();
            boss.MoveTo(boss.X, boss.Y);
        }

        var origin = Position(boss);
        RandomSource random = boss.Random;
        BulletColor Shade() => SlumberColors[(int)random.Uniform(0, SlumberColors.Length)];
        state.Frame++;
        if (state.Releasing)
        {
            for (int i = 0; i < state.EruptPerFrame && state.EruptLeft > 0; i++, state.EruptLeft--)
            {
                double speed = 3.8 + state.Cycle * .4;
                double angle = random.Uniform(0, Math.Tau);
                double shotSpeed = random.Uniform(speed - 1.2, speed + 1.8);
                bool big = random.Next() < .28;
                var bullet = Fire(bullets, origin, angle, shotSpeed,
                    big ? BulletKind.Big : BulletKind.Circle, big ? 6 : 2.6, Shade(), 420);
                if (random.Next() < .35)
                    bullet.TurnRate = random.Uniform(-.04, .04);
            }
            if (state.Frame >= 175)
            {
                state.Frame = state.Absorbed = 0;
                state.Cycle++;
                state.Releasing = false;
            }
            return;
        }

        state.Incoming.RemoveAll(b => !b.Alive || b.CancelTimer > 0);
        if (state.Frame % 7 == 0 && state.Incoming.Count < 340)
            for (int i = 0; i < Math.Min(18, 9 + state.Cycle * 3); i++)
            {
                Vector2 spawn = ((int)random.Uniform(0, 4)) switch
                {
                    0 => new((float)random.Uniform(10, Width - 10), (float)random.Uniform(-46, -18)),
                    1 => new((float)random.Uniform(10, Width - 10), (float)random.Uniform(Height + 18, Height + 46)),
                    2 => new((float)random.Uniform(-46, -18), (float)random.Uniform(10, Height - 10)),
                    _ => new((float)random.Uniform(Width + 18, Width + 46), (float)random.Uniform(10, Height - 10)),
                };
                bool big = random.Next() < .30;
                BulletColor color = Shade();
                int countBefore = bullets.EnemyBullets.Count;
                var bullet = Fire(bullets, spawn, Bearing(origin - spawn), random.Uniform(1.1, 1.7),
                    big ? BulletKind.Big : BulletKind.Circle, big ? 6 : 2.6, color, 520);
                bullet.IgnoreOffscreen = true;
                if (bullets.EnemyBullets.Count > countBefore)
                    state.Incoming.Add(bullet);
            }

        foreach (BulletEntity bullet in state.Incoming)
        {
            double dx = boss.X - bullet.X;
            double dy = boss.Y - bullet.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < .001)
                continue;

            double pull = .030 + .005 * state.Cycle;
            bullet.Vx += dx / distance * pull;
            bullet.Vy += dy / distance * pull;
            double speed = Math.Sqrt(bullet.Vx * bullet.Vx + bullet.Vy * bullet.Vy);
            if (speed > 6.2)
            {
                bullet.Vx *= 6.2 / speed;
                bullet.Vy *= 6.2 / speed;
            }
            if (distance < 26)
            {
                bullet.Harmless = true;
                bullet.StartCancel();
                state.Absorbed++;
            }
        }
        state.Incoming.RemoveAll(bullet => bullet.CancelTimer > 0);

        if (state.Frame == 275)
            boss.CueGesture(.85);
        if (state.Frame < 300)
            return;

        state.Releasing = true;
        state.Frame = 0;
        foreach (BulletEntity bullet in state.Incoming)
        {
            double angle = Math.Atan2(bullet.Y - origin.Y, bullet.X - origin.X) + random.Uniform(-.28, .28);
            Vector2 v = Direction(angle) * (float)random.Uniform(3.6, 6.6);
            (bullet.Vx, bullet.Vy) = (v.X, v.Y);
            bullet.IgnoreOffscreen = false;
        }
        state.Incoming.Clear();
        state.EruptLeft = Math.Min(240, state.Absorbed);
        state.EruptPerFrame = (state.EruptLeft + 59) / 60;

        void Nova(int count, double angle, double low, double high, BulletKind kind, double radius, double turn, bool outer = false)
        {
            for (int i = 0; i < count; i++)
            {
                double jitter = outer ? .04 : .03;
                var shot = Fire(bullets, origin, angle + i * Math.Tau / count + random.Uniform(-jitter, jitter),
                    random.Uniform(low, high), kind, radius, Shade(), outer ? 460 : 420);
                shot.TurnRate = (random.Next() < .5 ? -1 : 1) * turn * (.6 + state.Cycle * .15);
                shot.Accel = outer ? .012 : 0;
            }
        }
        Nova(26, 0, 2.1, 2.9, BulletKind.Big, 6, .010);
        Nova(36, 0, 2.6, 3.6, BulletKind.Circle, 2.6, .018);
        Nova(20, .24, 1.6, 2.2, BulletKind.Big, 6, .012, outer: true);
    }
}
