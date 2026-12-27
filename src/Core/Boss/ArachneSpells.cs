using System;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Boss;

/// <summary>一面 Boss「Arachne」的道中非符与道中符卡。</summary>
public static class ArachneSpells
{
    private const double Tau = Math.PI * 2.0;
    private const double Down = Math.PI / 2.0;
    private const double GoldenPhase = 0.6180339887498949;
    private static readonly double[] MidAnchors = { 288.0, 212.0, 364.0, 244.0, 332.0 };
    private static readonly BulletColor SpoolPurple = new(192, 92, 248);
    private static readonly BulletColor SpoolEmerald = new(72, 232, 112);

    /// <summary>
    /// 一面道中非符：「经纬织布」（原创主题）。
    /// 经丝（Rice）：自 Arachne 两侧 6 个等距喷丝口分段垂落形成竖向经线；
    /// 纬梭（Circle）：交替从左右场边中上高度发射三连斜穿纬线梭子横穿经丝网。
    /// </summary>
    public static void NonSpellMidBoss(BossEntity boss, BulletManager manager, int timer,
                                        double playerX, double playerY)
    {
        const int cycle = 108;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 1.85;
        boss.TargetY = 108.0 + Math.Sin(timer * 0.024) * 3.5;
        if (timer == 1)
            boss.TargetX = MidAnchors[0];
        if (local == 0)
            boss.CueGesture(0.55);

        // 经丝：3 拍自 6 个等距喷丝口垂落绿色米弹（Rice），波次相移覆盖全部经距
        if (local is 8 or 24 or 40)
        {
            int step = (local - 8) / 16;
            double[] offsets = { -120.0, -72.0, -24.0, 24.0, 72.0, 120.0 };
            double shift = Math.Sin(wave * GoldenPhase * Tau + step * 0.85) * 32.0;
            double angleSway = Math.Sin(wave * 1.31 + step * 0.52) * 0.14;
            double speed = 2.45 + step * 0.22;
            double floor = 1.25 + step * 0.16;
            for (int idx = 0; idx < offsets.Length; idx++)
            {
                double sx = Math.Clamp(boss.X + offsets[idx] + shift, 22.0, BossEntity.AreaWidth - 22.0);
                double angle = Down + (idx - 2.5) * 0.24 + angleSway;
                BulletEntity warp = BulletEntity.CreateAngle(
                    sx, boss.Y + 6.0, angle, speed, BulletKind.Rice, 2.3, SpoolEmerald, lifetime: 540);
                warp.Brake = 0.022;
                warp.BrakeFloor = floor;
                manager.AddEnemyBullet(warp);
            }
        }

        // 纬梭：4 拍交替从左右侧壁斜向发射四连紫弹梭子（Circle / g02_00）
        if (local is 52 or 62 or 72 or 82)
        {
            int beat = (local - 52) / 10;
            bool fromLeft = (wave + beat) % 2 == 0;
            double wallX = fromLeft ? 18.0 : BossEntity.AreaWidth - 18.0;
            double wallY = 112.0 + beat * 36.0;
            double pitch = 0.56 + (beat - 1.5) * 0.18 + Math.Sin(wave * 1.35) * 0.14;
            double angle = fromLeft ? pitch : Math.PI - pitch;

            for (int k = 0; k < 4; k++)
            {
                BulletEntity shuttle = BulletEntity.CreateAngle(
                    wallX, wallY, angle, 1.15 - k * 0.06,
                    BulletKind.Circle, 2.4, SpoolPurple, lifetime: 540);
                shuttle.SlotOverride = "g02_00";
                shuttle.Accel = 0.024;
                shuttle.MaxSpeed = 2.55 - k * 0.12;
                manager.AddEnemyBullet(shuttle);
            }

            if (local == 82)
                boss.TargetX = MidAnchors[(wave + 1) % MidAnchors.Length];
        }
    }

    /// <summary>
    /// 罠符「Luxurious Spool」：蜘蛛网状的旋转弹幕。
    ///
    /// 两段叠加：5 条辐条上的丝线弹（3 层速度）缓慢旋转 + 每 45 帧一圈扩张的绿环。
    /// 绿环那段在源版里**同一发弹被加了两次**（重复 add_enemy_bullet），
    /// 所以同一位置会有两发完全重合的弹——照抄，否则弹幕密度会少一半。
    /// </summary>
    public static void LuxuriousSpool(BossEntity boss, BulletManager manager, int timer,
                                      double dt, double playerX, double playerY)
    {
        if (timer % 135 == 33)
            boss.CueGesture(.7, special: true);
        if (timer % 12 == 0)
        {
            const int spokes = 5;
            double baseAngle = timer * 0.02;
            for (int i = 0; i < spokes; i++)
            {
                double angle = baseAngle + i * Math.PI * 2.0 / spokes;
                for (int j = 0; j < 3; j++)
                {
                    BulletColor color = j % 2 == 0
                        ? new BulletColor(192, 64, 255)
                        : new BulletColor(255, 255, 48);
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        boss.X, boss.Y, angle, 1.0 + j * 0.35,
                        BulletKind.Rice, 2.5, color));
                }
            }
        }

        if (timer % 45 == 0)
        {
            for (int i = 0; i < 10; i++)
            {
                double angle = i * Math.PI * 2.0 / 10.0;
                for (int dup = 0; dup < 2; dup++)
                {
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        boss.X, boss.Y, angle, 0.7, BulletKind.Circle, 3.0,
                        new BulletColor(48, 255, 128)));
                }
            }
        }
    }
}
