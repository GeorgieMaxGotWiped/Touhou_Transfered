using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal const double Width = BossEntity.AreaWidth;
    internal const double Height = BossEntity.AreaHeight;
    private const double Center = Width / 2;
    private const double Down = Math.PI / 2;
    private const double Tau = Math.Tau;

    private static double Mix(double start, double end, double t) => start + (end - start) * t;
    private static double Aim(double x, double y, double px, double py) => Math.Atan2(py - y, px - x);

    private static BulletEntity Shot(BulletManager manager, double x, double y, double angle, double speed,
        BulletKind kind, double radius, BulletColor color, int life = 900)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, life);
        int previousCount = manager.EnemyBullets.Count;
        manager.AddEnemyBullet(bullet);
        if (manager.EnemyBullets.Count == previousCount)
            bullet.Alive = false;
        return bullet;
    }

    private static void Fan(BulletManager manager, double x, double y, double aim, int count, double spread,
        double speed, BulletKind kind, double radius, BulletColor color)
    {
        for (int i = 0; i < count; i++)
            Shot(manager, x, y, aim + (count == 1 ? 0 : spread * (i / (count - 1.0) - .5)),
                speed, kind, radius, color);
    }

    private static void Ring(BulletManager manager, double x, double y, double angle, int count, double speed,
        BulletKind kind, double radius, BulletColor color)
    {
        for (int i = 0; i < count; i++)
            Shot(manager, x, y, angle + i * Tau / count, speed, kind, radius, color);
    }

    private static void Velocity(BulletEntity bullet, double angle, double speed)
    {
        bullet.Angle = angle;
        bullet.Vx = Math.Cos(angle) * speed;
        bullet.Vy = Math.Sin(angle) * speed;
    }

    internal static void WizardmanNonSpell(BossEntity boss, BulletManager manager, int t, double px, double py)
    {
        if (t % 150 == 48)
            boss.CueGesture(.7);
        if (t % 24 == 0)
            Fan(manager, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 3, .44, 2.9,
                BulletKind.Knife, 2.5, new(240, 130, 160));
        if (t % 6 == 0)
            Ring(manager, boss.X, boss.Y, t * .028, 2, 1.75, BulletKind.Circle, 2.5, new(185, 100, 225));
        if (t % 150 == 60)
            for (int i = 0; i < 7; i++)
                Shot(manager, 78 + i * (Width - 156) / 6, -12, Down, 2.4, BulletKind.Rice, 2.5, new(255, 205, 95));
        if (t % 230 == 0)
            boss.MoveTo(Width * (boss.Random.Next() < .5 ? .27 : .73), 120);
    }

    internal static void BarryNonSpell(BossEntity boss, BulletManager manager, int t, double px, double py)
    {
        if (t % 300 == 228)
            boss.CueGesture(.68);
        if (t % 60 == 0)
        {
            int bracket = t % 300 / 60;
            Ring(manager, boss.X, boss.Y, t * .004, 8 + bracket * 4, 1.5 + bracket * .17,
                BulletKind.Circle, 2.5, new(255, 215, (byte)(120 + bracket * 12)));
        }
        if (t % 34 == 0)
            Fan(manager, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 2, .24, 3,
                BulletKind.Rice, 2.5, new(255, 250, 210));
        if (t % 120 == 40)
            for (int i = 0; i < 9; i++)
                Shot(manager, 60 + i * (Width - 120) / 8, Height + 10, -Down, 2,
                    BulletKind.Knife, 2.5, new(150, 200, 255));
        if (t % 8 == 0)
            Ring(manager, boss.X, boss.Y, t * .05, 2, 2.2, BulletKind.Knife, 2.5, new(130, 95, 205));
    }

    internal static bool EnemyCollisionPaused(BossEntity? boss) => boss?.ExtraPattern switch
    {
        RiftState rift => rift.HarmlessBeforeSkip.Count > 0,
        _ => false,
    };
}
