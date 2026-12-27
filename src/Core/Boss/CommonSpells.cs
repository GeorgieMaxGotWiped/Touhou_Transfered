using System;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 源版 `boss.py` 末尾那批「通用符卡弹幕函数」。
///
/// 这几张是给占位/试做 Boss 用的标准件，结构各不相同：
/// 追踪雨（随机）、旋转六臂（相位推进）、十字大玉（旋转步进）、
/// 箭弹扇（多列差角）。C5 先用它们验证符卡容器，真 Boss 的符卡在 C6 逐张搬。
/// </summary>
public static class CommonSpells
{
    /// <summary>追踪雨：每 8 帧从随机方向撒两发米弹（源版 `spell_rain_homing`）。</summary>
    public static void RainHoming(BossEntity boss, BulletManager manager, int timer,
                                  double dt, double playerX, double playerY)
    {
        if (timer % 8 != 0)
            return;

        double angle = boss.Random.Uniform(-0.5, 0.5) - Math.PI / 2.0;
        double jitter = boss.Random.Uniform(-0.1, 0.1);
        foreach (double offset in new[] { 0.0, jitter })
        {
            manager.AddEnemyBullet(BulletEntity.CreateAngle(
                boss.X, boss.Y, angle + offset, 3.5, BulletKind.Rice, 2.5, EnemyColors.Blue));
        }
    }

    /// <summary>旋转六臂：每 12 帧一圈 6 发，角度相位随符卡计时推进。</summary>
    public static void SpiralWave(BossEntity boss, BulletManager manager, int timer,
                                  double dt, double playerX, double playerY)
    {
        if (timer % 12 != 0)
            return;

        for (int i = 0; i < 6; i++)
        {
            double angle = timer * 0.04 + i * Math.PI * 2.0 / 6.0;
            manager.AddEnemyBullet(BulletEntity.CreateAngle(
                boss.X, boss.Y, angle, 1.8, BulletKind.Circle, 3.0, EnemyColors.Purple));
        }
    }

    /// <summary>十字大玉：每 20 帧 8 发旋转大玉。</summary>
    public static void CrossRings(BossEntity boss, BulletManager manager, int timer,
                                  double dt, double playerX, double playerY)
    {
        if (timer % 20 != 0)
            return;

        double baseAngle = timer * 0.03;
        for (int i = 0; i < 8; i++)
        {
            double angle = baseAngle + i * Math.PI / 4.0;
            manager.AddEnemyBullet(BulletEntity.CreateAngle(
                boss.X, boss.Y, angle, 2.5, BulletKind.Big, 5.0, EnemyColors.Orange));
        }
    }

    /// <summary>箭弹网：每 30 帧 3 个主向 × 5 发扇形箭弹。</summary>
    public static void LaserWeb(BossEntity boss, BulletManager manager, int timer,
                                double dt, double playerX, double playerY)
    {
        if (timer % 30 != 0)
            return;

        for (int i = 0; i < 3; i++)
        {
            double angle = timer * 0.02 + i * Math.PI * 2.0 / 3.0;
            for (int j = 0; j < 5; j++)
            {
                double offset = (j - 2) * 0.15;
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    boss.X, boss.Y, angle + offset, 3.0, BulletKind.Arrow, 3.0, EnemyColors.Green));
            }
        }
    }
}
