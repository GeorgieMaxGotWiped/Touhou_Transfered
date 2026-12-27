using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    private static readonly BulletColor Pink = new(255, 92, 200);
    private static readonly BulletColor Blue = new(92, 170, 255);
    private static readonly BulletColor Violet = new(190, 120, 255);
    private static readonly BulletColor Pale = new(240, 235, 255);

    internal sealed class TemporalState
    {
        public int Track, Lap, Rewind, Flash, Rows;
        public double Travel = 23;
        public readonly List<TemporalBullet> Bullets = new();
    }

    internal sealed class TemporalBullet(BulletEntity bullet, double direction, double speed)
    {
        public readonly BulletEntity Bullet = bullet;
        public readonly double Direction = direction, Speed = speed;
        public double CurrentSpeed;
        public bool Launched;
    }

    private static (double X, double Y, double Phase) TrackPoint(int tick)
    {
        double theta = tick * Tau / 195;
        double phase = theta + .05 * Math.Sin(2 * theta);
        return (Center + 178 * Math.Cos(phase), 132 + 66 * Math.Sin(phase), phase);
    }

    internal static void TemporalRace(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not TemporalState state)
            boss.ExtraPattern = state = new TemporalState();

        state.Bullets.RemoveAll(static entry => !entry.Bullet.Alive || entry.Bullet.CancelTimer > 0);
        if (state.Rewind > 0)
        {
            (boss.X, boss.Y, _) = TrackPoint(state.Track--);
            double scale = Math.Sin(Math.PI * (1 - state.Rewind / 105.0));
            foreach (TemporalBullet entry in state.Bullets)
                Velocity(entry.Bullet, entry.Direction + Math.PI, scale * entry.Speed);
            if (--state.Rewind == 0)
            {
                state.Track++;
                foreach (TemporalBullet entry in state.Bullets)
                {
                    entry.Launched = true;
                    entry.CurrentSpeed = 0;
                    Velocity(entry.Bullet, entry.Direction, 0);
                }
                state.Flash = 26;
            }
            return;
        }

        state.Flash = Math.Max(0, state.Flash - 1);
        foreach (TemporalBullet entry in state.Bullets)
        {
            if (!entry.Launched || entry.CurrentSpeed >= entry.Speed)
                continue;
            entry.CurrentSpeed = Math.Min(entry.Speed, entry.CurrentSpeed + .22);
            Velocity(entry.Bullet, entry.Direction, entry.CurrentSpeed);
        }

        (double x0, double y0, _) = TrackPoint(state.Track++);
        (double x, double y, double phase) = TrackPoint(state.Track);
        (boss.X, boss.Y) = (x, y);
        state.Travel += Math.Sqrt((x - x0) * (x - x0) + (y - y0) * (y - y0));
        if (state.Travel >= 23)
        {
            state.Travel -= 23;
            state.Rows++;
            double tangent = phase + Down;
            TemporalRow(state, manager, x, y, tangent, 2.3, new(105, 220, 255), 7, .115, 14);
            if (state.Rows % 4 == 0)
            {
                TemporalRow(state, manager, x, y, tangent - .38, 2.65, new(185, 150, 255), 3, .10, 16);
                TemporalRow(state, manager, x, y, tangent + .38, 2.65, new(185, 150, 255), 3, .10, 16);
            }
            if (state.Rows % 7 == 0)
                for (int i = 0; i < 14; i++)
                    TemporalShot(state, manager, x, y, i * Tau / 14 + phase * .35, 1.65, 30, 0,
                        BulletKind.Big, 5, new(38, 52, 186));
        }
        if (++state.Lap == 195)
        {
            state.Lap = 0;
            state.Rewind = 105;
        }
    }

    private static void TemporalRow(TemporalState state, BulletManager manager, double x, double y, double angle,
        double speed, BulletColor color, int lanes, double spread, double spacing)
    {
        for (int i = 0; i < lanes; i++)
        {
            double lane = i - (lanes - 1) / 2.0;
            TemporalShot(state, manager, x, y, angle + lane * spread, speed + Math.Abs(lane) * .035,
                20 - Math.Abs(lane) * 2.5, lane * spacing, BulletKind.Rice, 2.8, color);
        }
    }

    private static void TemporalShot(TemporalState state, BulletManager manager, double x, double y, double angle,
        double speed, double front, double side, BulletKind kind, double radius, BulletColor color)
    {
        BulletEntity bullet = Shot(manager, x + Math.Cos(angle) * front - Math.Sin(angle) * side,
            y + Math.Sin(angle) * front + Math.Cos(angle) * side, angle, 0, kind, radius, color, 1800);
        state.Bullets.Add(new TemporalBullet(bullet, angle, speed));
    }

    internal sealed class BrawlState(double x, double y)
    {
        public int Phase, Frame, Cycles;
        public double X = x, Y = y;
        public readonly List<(BulletEntity Bullet, double Rate)> Curves = new();
        public readonly List<(BulletEntity Orb, int Wave, double Distance, bool Finale)> Cannons = new();
        public readonly List<BulletEntity> DuelOrbs = new();
        public double HpFloor => Cycles == 0 ? BrawlFloors[Phase] : 0;
    }

    private static readonly int[] BrawlDurations = [150, 150, 180, 240];
    private static readonly double[] BrawlFloors = [.30, .20, .14, .11];
    private static readonly double[] BrawlCannonDistances = [84, 108, 132];
    private static readonly BulletColor[] BrawlColors = [Pink, Blue, Violet];

    internal static void WizardBrawl(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not BrawlState state)
            boss.ExtraPattern = state = new BrawlState(boss.X, boss.Y);

        int t = state.Frame;
        (double x, double y) = state.Phase switch
        {
            0 => (118 * Math.Sin(t * .022), 114 + 14 * Math.Sin(t * .035)),
            1 => (52 * Math.Cos(t * .019), 122 + 10 * Math.Sin(t * .027)),
            2 => (148 * Math.Sin(t * .021), 124 + 12 * Math.Sin(t * .033)),
            _ => (26 * Math.Sin(t * .013), 110 + 8 * Math.Sin(t * .021)),
        };
        double blend = Math.Min(1, t / 20.0);
        blend *= blend * (3 - 2 * blend);
        boss.X = Mix(state.X, Center + x, blend);
        boss.Y = Mix(state.Y, y, blend);

        // 动作提前起手，弹幕仍由下方各阶段的原定时触发。
        int volleyPeriod = state.Phase switch { 0 => 54, 2 => 55, 3 => 105, _ => 0 };
        if (volleyPeriod > 0 && (t == 0 || (t + 12) % volleyPeriod == 0))
            boss.CueGesture(.65);

        switch (state.Phase)
        {
            case 0 when t % 54 == 0:
                int wave = t / 54;
                for (int i = 0; i < 6; i++)
                    BrawlCannon(state, manager, boss, Down + wave * .22 + (i - 2.5) * .42, 1.45,
                        BrawlCannonDistances[(wave + i) % 3], BrawlColors[i % 2], wave, finale: false);
                break;
            case 1:
                BrawlArray(state, boss, manager, t);
                break;
            case 2 when t % 55 == 0:
                for (int i = 0; i < 3; i++)
                {
                    double angle = Down + t / 55 * .85 + (i - 1) * .55;
                    BulletEntity orb = BrawlKey(manager, boss.X, boss.Y, angle, .40, i == 0 ? Pink : Blue, 1800);
                    orb.ShootableHp = 55;
                    orb.OrbExplosionRadius = 34;
                    orb.SlotOverride = "big16";
                    state.DuelOrbs.Add(orb);
                }
                break;
            case 3 when t % 105 == 0:
                int layer = t / 105;
                int arms = layer < 2 ? 8 : 12;
                double rotation = layer == 0 ? 0 : Math.PI / arms;
                for (int i = 0; i < arms; i++)
                    BrawlCannon(state, manager, boss, rotation + i * Tau / arms,
                        1.55, 108 + 38 * layer, BrawlColors[i % 3], layer, finale: true);
                break;
        }

        foreach (var (bullet, rate) in state.Curves)
            bullet.TurnRate = rate * Math.Max(0, 1 - bullet.Age / 120.0);
        state.Curves.RemoveAll(static e => !e.Bullet.Alive || e.Bullet.Age >= 120 || e.Bullet.CancelTimer > 0);
        for (int i = 0; i < state.DuelOrbs.Count;)
        {
            BulletEntity orb = state.DuelOrbs[i];
            if (orb.Alive && orb.CancelTimer == 0)
            {
                i++;
                continue;
            }
            state.DuelOrbs.RemoveAt(i);
            if (orb.Alive)
                for (int j = 0; j < 14; j++)
                    Shot(manager, orb.X, orb.Y, orb.Angle * .35 + j * Tau / 14,
                        1.25 + j % 3 * .22, BulletKind.Circle, 2.8, BrawlColors[j % 2], 800);
        }
        for (int i = state.Cannons.Count - 1; i >= 0; i--)
        {
            var (orb, wave, distance, finale) = state.Cannons[i];
            bool live = orb.Alive && orb.CancelTimer == 0;
            if (live && orb.Age * orb.BaseSpeed < distance)
                continue;
            state.Cannons.RemoveAt(i);
            if (live)
            {
                orb.Alive = false;
                BrawlBurst(manager, orb, wave, finale);
            }
        }

        if (++state.Frame == BrawlDurations[state.Phase])
        {
            state.Frame = 0;
            (state.X, state.Y) = (boss.X, boss.Y);
            if (++state.Phase == BrawlDurations.Length)
            {
                state.Phase = 0;
                state.Cycles++;
            }
        }
    }

    private static BulletEntity BrawlKey(BulletManager manager, double x, double y, double angle, double speed,
        BulletColor color, int life)
    {
        BulletEntity orb = BulletEntity.CreateAngle(x, y, angle, speed, BulletKind.Big, 6, color, life);
        orb.Harmless = true;
        manager.AddEnemyBullet(orb);
        orb.Harmless = false;
        return orb;
    }

    private static void BrawlCannon(BrawlState state, BulletManager manager, BossEntity boss,
        double angle, double speed, double distance, BulletColor color, int wave, bool finale)
    {
        double dx = Math.Cos(angle), dy = Math.Sin(angle);
        double xEdge = Math.Abs(dx) < 1e-6 ? double.PositiveInfinity : (dx > 0 ? Width - 14 - boss.X : 14 - boss.X) / dx;
        double yEdge = Math.Abs(dy) < 1e-6 ? double.PositiveInfinity : (dy > 0 ? Height - 14 - boss.Y : 14 - boss.Y) / dy;
        double edge = Math.Min(xEdge, yEdge);
        BulletEntity orb = BrawlKey(manager, boss.X, boss.Y, angle, speed, color, 800);
        state.Cannons.Add((orb, wave, Math.Max(finale ? 46 : 42, Math.Min(distance, .86 * edge)), finale));
    }

    private static void BrawlArray(BrawlState state, BossEntity boss, BulletManager manager, int t)
    {
        if (t % 90 == 18)
            boss.CueGesture(.65);
        double spin = (t + 1) * .020;
        void Curve(double angle, double speed, BulletColor color, double rate)
        {
            BulletEntity shot = Shot(manager, boss.X, boss.Y, angle, speed, BulletKind.Rice, 2.6, color, 800);
            shot.TurnRate = rate;
            state.Curves.Add((shot, rate));
        }
        if (t % 6 == 0)
            for (int side = 0; side < 2; side++)
                for (int arm = 0; arm < 3; arm++)
                {
                    int sign = 1 - 2 * side;
                    Curve(spin * sign + side * Math.PI + arm * Tau / 3,
                        1.28 + arm % 2 * .22, side == 0 ? Blue : Pink, sign * .008);
                }
        if (t % 90 == 30)
            for (int i = 0; i < 16; i++)
                Curve(spin * .5 + i * Tau / 16, 1.10 + i % 2 * .30,
                    i % 2 == 0 ? Violet : Blue, i % 2 == 0 ? .0055 : -.0055);
    }

    private static void BrawlBurst(BulletManager manager, BulletEntity orb, int wave, bool finale)
    {
        if (!finale || wave == 0)
        {
            int count = finale ? 9 : wave % 2 == 0 ? 8 : 10;
            for (int i = 0; i < count; i++)
                Shot(manager, orb.X, orb.Y, orb.Angle + (i / (count - 1.0) - .5) * (finale ? .95 : 1.15),
                    (finale ? 1.55 : 1.25) + i % 3 * .18, BulletKind.Rice, 2.4, BrawlColors[i % 2]);
            return;
        }
        void Layer(int count, double speed, double angle, BulletColor color)
        {
            for (int i = 0; i < count; i++)
                Shot(manager, orb.X, orb.Y, angle + i * Tau / count, speed + i % 2 * .15,
                    BulletKind.Rice, 2.7, i % 3 == 0 ? Pale : color);
        }
        Layer(10 + wave * 2, 1.36 + wave * .06, 0, wave == 1 ? Pink : Blue);
        Layer(4 + wave * 2, .92 + wave * .06, Math.PI / (4 + wave * 2), wave == 1 ? Blue : Pink);
    }
}
