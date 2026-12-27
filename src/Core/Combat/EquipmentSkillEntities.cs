using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Combat;

internal sealed partial class EquipmentActiveSkill
{
    private static readonly BulletColor[] MinionColors =
        [new(90, 200, 255), new(255, 180, 90), new(190, 120, 255)];

    internal sealed class Shield(double x, double y, double angle)
    {
        public double X = x, Y = y;
        public int Frames = LongEffect;
        private double _angle = angle;

        public void Step(PlayerState player)
        {
            Frames--;
            _angle += .06;
            const double distance = PlayerState.GrazeRadius + 4;
            X = player.X + Math.Cos(_angle) * distance;
            Y = player.Y + Math.Sin(_angle) * distance;
        }
    }

    internal sealed class Balloon(double x, double y, double vx, double vy, int animation)
    {
        public double X = x, Y = y, Vx = vx, Vy = vy;
        public int Frames = 360, Animation = animation;

        public void Step()
        {
            if (--Frames <= 0)
                return;
            X += Vx;
            Y += Vy;
            if (X < 8 || X > BossEntity.AreaWidth - 8)
                Vx *= -1;
            if (Y < 8 || Y > BossEntity.AreaHeight - 8)
                Vy *= -1;
            Animation++;
        }
    }

    internal sealed class Rose(double x, double y)
    {
        public double X = x, Y = y;
        public int Frames = 900, Hits;

        public bool Approach(double x, double y, double speed)
        {
            double dx = x - X, dy = y - Y;
            double distance = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            double ratio = Math.Min(speed, distance) / distance;
            X += dx * ratio;
            Y += dy * ratio;
            return distance <= speed;
        }
    }

    internal sealed class Orb(double x, double y)
    {
        public readonly double X = x, Y = y;
        public int Charge, Frames = 1200;
    }

    internal sealed class Minion(double x, double y, int cadence, BulletColor color)
    {
        public double X = x, Y = y;
        public int Frames = 900;
        public readonly BulletColor Color = color;
        private int _cadence = cadence;

        public void Step(BulletManager bullets, BossEntity? boss)
        {
            if (--Frames <= 0)
                return;
            _cadence++;
            Y = Math.Min(BossEntity.AreaHeight - 20, Y + .8);
            X += Math.Sin(_cadence * .08) * .5;
            if (_cadence % 26 != 0)
                return;
            double dx = (boss?.X ?? X) - X, dy = (boss?.Y ?? (Y - 200)) - Y;
            double distance = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            BulletEntity shot = PlayerShotEmitter.CreatePlayerBullet(X, Y, dx * 8 / distance, dy * 8 / distance);
            shot.Damage = 150;
            shot.Radius = 5;
            shot.CancelsEnemyBullets = true;
            bullets.AddPlayerBullet(shot);
        }
    }

    internal sealed class Spark(double x, double y, double vx, double vy, int frames, int size, BulletColor color)
    {
        public double X = x, Y = y, Vy = vy;
        public readonly double Vx = vx;
        public int Frames = frames;
        public readonly int Size = size;
        public readonly BulletColor Color = color;
    }

    internal sealed class Burst(double x, double y, bool dragon)
    {
        public readonly double X = x, Y = y;
        public readonly bool Dragon = dragon;
        public int Age;
        public int Duration => Dragon ? 50 : 66;
        public readonly List<Spark> Sparks = new();

        public void Step(Random random)
        {
            if (++Age > Duration)
                return;
            if (Age % 2 == 0)
            {
                if (Dragon)
                    for (int i = 0; i < 2; i++)
                        Sparks.Add(new Spark(X + random.NextDouble() * 48 - 24, Y - random.NextDouble() * 12 - 6,
                            0, -6 + random.NextDouble() * 3.2, random.Next(14, 27), random.Next(3, 8),
                            new BulletColor(255, (byte)random.Next(120, 201), (byte)random.Next(40, 111))));
                else if (Age > 20)
                    for (int i = 0; i < 3; i++)
                    {
                        double angle = random.NextDouble() * Math.Tau - Math.PI;
                        double speed = 1.5 + 5 * random.NextDouble();
                        Sparks.Add(new Spark(X, Y, Math.Cos(angle) * speed, Math.Sin(angle) * speed - 1,
                            random.Next(16, 31), random.Next(2, 6),
                            new BulletColor(255, (byte)random.Next(170, 231), (byte)random.Next(60, 121))));
                    }
            }
            foreach (Spark spark in Sparks)
            {
                spark.X += spark.Vx;
                spark.Y += spark.Vy;
                if (!Dragon)
                    spark.Vy += .12;
                spark.Frames--;
            }
            Sparks.RemoveAll(static spark => spark.Frames <= 0 || spark.Y < -20);
        }
    }

    private void TickRose(BossEntity? boss)
    {
        if (Flower is not { } rose)
            return;
        if (--rose.Frames <= 0)
        {
            Flower = null;
            return;
        }

        if (rose.Hits >= 3)
        {
            if (boss != null)
            {
                if (rose.Approach(boss.X, boss.Y, 9))
                {
                    DamageBoss(boss, 1200);
                    Flower = null;
                }
                return;
            }
        }
        else
        {
            BulletEntity? target = null;
            double closest = double.PositiveInfinity;
            foreach (BulletEntity bullet in _bullets.EnemyBullets)
            {
                if (!CanCancel(bullet) || bullet.Harmless)
                    continue;
                double dx = bullet.X - rose.X, dy = bullet.Y - rose.Y;
                double distance = dx * dx + dy * dy;
                if (distance < closest)
                    (target, closest) = (bullet, distance);
            }
            if (target != null)
            {
                if (rose.Approach(target.X, target.Y, 6))
                {
                    target.StartCancel();
                    rose.Hits++;
                }
                return;
            }
        }

        rose.Y -= rose.Hits < 3 ? 3.6 : 4.5;
        if (rose.Y < 20)
            Flower = null;
    }

    private void TickOrb()
    {
        if (PowerOrb is not { } orb)
            return;
        if (--orb.Frames <= 0)
        {
            PowerOrb = null;
            return;
        }

        orb.Charge = CollisionMath.CircleCircle(orb.X, orb.Y, OrbRadius, _player.X, _player.Y, _player.HitboxRadius)
            ? orb.Charge + 1 : 0;
        if (orb.Charge < OrbChargeFrames)
            return;
        if (_player.Lives < PlayerState.MaxLives)
        {
            _player.Lives++;
            SetMessage("能量核心充能完成：+1 残机");
        }
        else
        {
            SetMessage("能量核心充能完成，残机已达上限");
        }
        PowerOrb = null;
    }
}
