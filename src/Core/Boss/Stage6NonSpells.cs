using System;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class Stage6Spells
{
    private const double Down = Math.PI / 2.0;
    private const double GoldenPhase = 0.6180339887498949;

    private static readonly BulletColor WitherViolet = new(192, 72, 248);
    private static readonly BulletColor WitherCrimson = new(240, 48, 60);
    private static readonly BulletColor WitherCyan = new(46, 224, 240);
    private static readonly BulletColor WitherGold = new(248, 200, 48);
    private static readonly BulletColor WitherEmerald = new(52, 224, 96);
    private static readonly BulletColor WitherAmber = new(248, 128, 40);

    private static readonly BulletColor[] RelicWaveColors =
    [
        WitherCrimson,
        WitherAmber,
        WitherEmerald,
        WitherCyan,
        WitherViolet,
    ];

    private static readonly (double X, double Y)[] KaemanAnchors1 =
    [
        (Center, 108.0), (192.0, 118.0), (384.0, 112.0), (224.0, 120.0), (352.0, 106.0),
    ];

    private static readonly (double X, double Y)[] KaemanAnchors2 =
    [
        (Center, 112.0), (186.0, 122.0), (390.0, 118.0), (232.0, 104.0), (344.0, 108.0),
    ];

    private static readonly (double X, double Y)[] KaemanAnchors3 =
    [
        (Center, 104.0), (198.0, 114.0), (378.0, 114.0), (238.0, 108.0), (338.0, 108.0),
    ];

    private static readonly (double X, double Y)[] KaemanAnchors4 =
    [
        (Center, 110.0), (182.0, 118.0), (394.0, 116.0), (228.0, 106.0), (348.0, 112.0),
    ];

    private static readonly (double X, double Y)[] KaemanAnchors5 =
    [
        (Center, 106.0), (206.0, 116.0), (370.0, 116.0), (242.0, 102.0), (334.0, 112.0),
    ];

    /// <summary>
    /// 六面一非（王符「Wither King's Dominion」前）：「王域双涡压境」。
    /// 主轴顺逆交替的 8 臂限时弯曲减速鳞流（Scale）；副轴换位拍双翼内弯减速重玉（Big / big24）。
    /// </summary>
    public static void NonSpell1(BossEntity boss, BulletManager bullets, int t, double px, double py)
    {
        const int cycle = 100;
        int elapsed = Math.Max(0, t - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.4;
        if (t == 1)
            boss.MoveTo(KaemanAnchors1[0].X, KaemanAnchors1[0].Y);
        if (local is 0 or 50)
            boss.CueGesture(0.55);

        Vector2 origin = Position(boss);

        // 主轴：5 拍顺旋 + 5 拍逆旋的 8 臂限时弯曲减速鳞流
        if (local % 10 == 0)
        {
            int beat = local / 10;
            bool cw = beat < 5;
            int sub = cw ? beat : beat - 5;
            double turnSign = cw ? 1.0 : -1.0;
            double baseAngle = wave * GoldenPhase * Math.Tau + (cw ? 0.0 : Math.Tau / 16.0) + turnSign * sub * 0.16;

            for (int i = 0; i < 8; i++)
            {
                double angle = baseAngle + i * Math.Tau / 8.0;
                BulletEntity scale = Fire(bullets, origin, angle, 4.35, BulletKind.Scale, 2.3, WitherViolet, 540);
                scale.Brake = 0.036;
                scale.BrakeFloor = 2.45;
                scale.TurnRate = turnSign * 0.0095;
                scale.TurnFrames = 42;
            }
        }

        // 副轴：换位拍对称双翼内弯减速重玉（big24）
        if (local is 44 or 94)
        {
            int step = local == 44 ? 0 : 1;
            double sway = Math.Sin(wave * 1.43 + step * 1.1) * 0.09;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 wing = origin + new Vector2(side * 30f, 10f);
                for (int k = 0; k < 3; k++)
                {
                    double angle = Down + side * (0.28 + k * 0.28) + sway;
                    double speed = k == 0 ? 4.55 : 4.15 - (k - 1) * 0.20;
                    BulletEntity orb = Fire(bullets, wing, angle, speed, BulletKind.Big, 4.5, WitherCrimson, 560);
                    orb.SlotOverride = "big24";
                    orb.Brake = 0.018;
                    orb.BrakeFloor = k == 0 ? 3.50 : 2.95 - (k - 1) * 0.30;
                    orb.TurnRate = -side * 0.0045;
                    orb.TurnFrames = 36;
                }
            }

            if (local == 94)
            {
                var next = KaemanAnchors1[(wave + 1) % KaemanAnchors1.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    /// <summary>
    /// 六面二非（冥符「Five Corrupted Relics」前）：「五芒遗物轮回」。
    /// 主轴每轮切换一种纯色，放出 4 拍 25 枚五芒星速度调制慢启加速米弹（Rice）；
    /// 副轴在五芒星顶点抛射受重力下坠的金色环玉（Circle / g02_00）。
    /// </summary>
    public static void NonSpell2(BossEntity boss, BulletManager bullets, int t, double px, double py)
    {
        const int cycle = 104;
        int elapsed = Math.Max(0, t - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.45;
        if (t == 1)
            boss.MoveTo(KaemanAnchors2[0].X, KaemanAnchors2[0].Y);
        if (local == 0)
            boss.CueGesture(0.60);

        Vector2 origin = Position(boss);
        BulletColor waveColor = RelicWaveColors[wave % RelicWaveColors.Length];

        // 主轴：4 拍五芒星速度调制环（慢启加速，交替旋转方向与相位）
        if (local is 8 or 32 or 56 or 80)
        {
            int beat = (local - 8) / 24;
            double rotDir = beat % 2 == 0 ? 1.0 : -1.0;
            double rot = wave * GoldenPhase * Math.Tau + rotDir * (beat * 0.21 + 0.12);
            const int count = 25;

            for (int i = 0; i < count; i++)
            {
                double frac = i * Math.Tau / count;
                double star = Math.Cos(5.0 * frac);
                double initSpeed = 1.25 + 0.55 * star;
                double maxSpeed = 2.65 + 0.95 * (0.5 + 0.5 * star);
                BulletEntity rice = Fire(bullets, origin, rot + frac, initSpeed, BulletKind.Rice, 2.3, waveColor, 540);
                rice.Accel = 0.038;
                rice.MaxSpeed = maxSpeed;
            }
        }

        // 副轴：第 2、4 拍在五芒星 5 个顶点处抛射带重力的金色环玉（g02_00）
        if (local is 44 or 92)
        {
            int step = local == 44 ? 0 : 1;
            double pentRot = -Math.PI / 2.0 + wave * 0.42 + step * (Math.Tau / 10.0);
            for (int i = 0; i < 5; i++)
            {
                double vertexAngle = pentRot + i * Math.Tau / 5.0;
                Vector2 point = origin + Direction(vertexAngle) * 48f;
                double vx = Math.Cos(vertexAngle) * 1.35 + Math.Sin(wave * 1.7 + i) * 0.22;
                double vy = Math.Sin(vertexAngle) * 1.05 - 0.85;
                double speed = Math.Sqrt(vx * vx + vy * vy);
                double angle = Math.Atan2(vy, vx);
                BulletEntity orb = Fire(bullets, point, angle, speed, BulletKind.Circle, 2.4, WitherGold, 560);
                orb.SlotOverride = "g02_00";
                orb.Ay = 3.2;
                orb.OnUpdate = static (b, _, _, _) =>
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        return;
                    if (b.Vy > 3.15)
                    {
                        b.Vy = 3.15;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                    }
                };
            }

            if (local == 92)
            {
                var next = KaemanAnchors2[(wave + 1) % KaemanAnchors2.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    /// <summary>
    /// 六面三非（龙符「Withered Dragon」前）：「古龙双翼鳞幕」。
    /// 主轴分外展、内收两幕对称射出 5 拍 × 每翼 5 条限时弯曲减速鳞带（Scale）；
    /// 副轴两幕之间双翼射出慢启加速龙牙箭矢（Arrow）。
    /// </summary>
    public static void NonSpell3(BossEntity boss, BulletManager bullets, int t, double px, double py)
    {
        const int cycle = 112;
        int elapsed = Math.Max(0, t - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.45;
        if (t == 1)
            boss.MoveTo(KaemanAnchors3[0].X, KaemanAnchors3[0].Y);
        if (local is 0 or 54)
            boss.CueGesture(0.58);

        Vector2 origin = Position(boss);
        double sway = Math.Sin(wave * GoldenPhase * Math.Tau) * 0.11;

        // 主轴：第一幕外展拱翼（local 4..28），第二幕内收拱翼（local 58..82）
        bool outwardBeat = local is >= 4 and <= 28 && (local - 4) % 6 == 0;
        bool inwardBeat = local is >= 58 and <= 82 && (local - 58) % 6 == 0;
        if (outwardBeat || inwardBeat)
        {
            int beat = outwardBeat ? (local - 4) / 6 : (local - 58) / 6;
            double speed = 3.95 - beat * 0.15;
            double leftTurn = outwardBeat ? 0.0072 : -0.0072;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 wing = origin + new Vector2(side * 22f, 6f);
                for (int k = 0; k < 5; k++)
                {
                    double spread = 0.22 + k * 0.22;
                    double angle = Down - side * spread + sway;
                    BulletEntity scale = Fire(bullets, wing, angle, speed, BulletKind.Scale, 2.3, WitherCyan, 540);
                    scale.Brake = 0.026;
                    scale.BrakeFloor = 2.35;
                    scale.TurnRate = side < 0 ? leftTurn : -leftTurn;
                    scale.TurnFrames = 48;
                }
            }
        }

        // 副轴：两幕之间双翼 2 拍加速龙牙箭矢（Arrow）+ 换位
        if (local is 38 or 48)
        {
            int step = local == 38 ? 0 : 1;
            double arrowSway = Math.Sin(wave * 1.6 + step * 0.9) * 0.08;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 fang = origin + new Vector2(side * 34f, 12f);
                for (int k = 0; k < 4; k++)
                {
                    double angle = Down + side * (-0.18 + k * 0.26) + arrowSway;
                    BulletEntity arrow = Fire(bullets, fang, angle, 1.15, BulletKind.Arrow, 2.3, WitherGold, 500);
                    arrow.Accel = 0.055;
                    arrow.MaxSpeed = 4.25;
                }
            }
        }

        if (local == 98)
        {
            var next = KaemanAnchors3[(wave + 1) % KaemanAnchors3.Length];
            boss.MoveTo(next.X, next.Y);
        }
    }

    /// <summary>
    /// 六面四非（裂符「Dimensional Slash」前）：「裂隙折返刃雨」。
    /// 主轴双翼 16 刃先散开急刹定型，短暂停留后沿交叉斩击角骤然加速飞刺（Knife）；
    /// 副轴三拍左右壁面单次反弹紫环玉（Circle / g02_00）。
    /// </summary>
    public static void NonSpell4(BossEntity boss, BulletManager bullets, int t, double px, double py)
    {
        const int cycle = 108;
        int elapsed = Math.Max(0, t - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.5;
        if (t == 1)
            boss.MoveTo(KaemanAnchors4[0].X, KaemanAnchors4[0].Y);
        if (local is 0 or 52)
            boss.CueGesture(0.62, special: local == 0);

        Vector2 origin = Position(boss);

        // 主轴：先摆形后启程的双翼 16 刃（刹车 18 帧 + 悬停 10 帧 + 交叉加速斩出）
        if (local is 6 or 60)
        {
            int half = local == 6 ? 0 : 1;
            double sway = Math.Sin(wave * GoldenPhase * Math.Tau + half * 1.15) * 0.14;
            const int brakeFrames = 18;
            const int holdFrames = 10;
            const int launchAge = brakeFrames + holdFrames;

            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 8; i++)
                {
                    double u = i / 7.0;
                    double fanAngle = Down - side * (0.45 + u * 1.05);
                    double v0 = 3.2 + u * 3.8;
                    double slashAngle = Down - side * (-0.32 + u * 0.92) + sway;

                    BulletEntity blade = Fire(bullets, origin + new Vector2(side * 12f, -4f),
                        fanAngle, v0, BulletKind.Knife, 2.3, WitherCrimson, 540);
                    blade.Brake = v0 / brakeFrames;
                    blade.BrakeFloor = 0.0;
                    blade.OnUpdate = (b, _, _, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Age == brakeFrames)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            b.Angle = slashAngle;
                        }
                        else if (b.Age == launchAge)
                        {
                            b.SetVelocity(slashAngle, 0.85);
                            b.Accel = 0.064;
                            b.MaxSpeed = 4.30;
                            b.BaseSpeed = 4.30;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                }
            }
        }

        // 副轴：3 拍左右侧壁单次反弹紫环玉（g02_00）+ 换位
        if (local is 24 or 52 or 80)
        {
            int beat = (local - 24) / 28;
            double tiltShift = Math.Sin(wave * 1.37 + beat * 0.95) * 0.09;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 4; k++)
                {
                    double angle = Down + side * (0.72 + k * 0.16) + tiltShift;
                    BulletEntity orb = Fire(bullets, origin + new Vector2(side * 16f, 6f),
                        angle, 4.05, BulletKind.Circle, 2.4, WitherViolet, 560);
                    orb.SlotOverride = "g02_00";
                    orb.Brake = 0.018;
                    orb.BrakeFloor = 2.55;
                    orb.BounceLeft = 1;
                    orb.BounceBottom = false;
                    orb.BounceMargin = 10.0;
                    orb.BounceSpeedScale = 0.90;
                }
            }

            if (local == 80)
            {
                var next = KaemanAnchors4[(wave + 1) % KaemanAnchors4.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    /// <summary>
    /// 六面五非（王符「Atomizing Ray」前）：「湮灭星阵·高密双螺旋」。
    /// 主轴每 5 帧放出双向 10 臂正弦相位摆动减速轻弯米弹螺旋（Rice）；
    /// 副轴每 38 帧双翼慢启加速紫重玉施压（Big / big24）。
    /// </summary>
    public static void NonSpell5(BossEntity boss, BulletManager bullets, int t, double px, double py)
    {
        int elapsed = Math.Max(0, t - 1);

        boss.MoveSpeed = 2.6;
        if (t == 1)
            boss.MoveTo(KaemanAnchors5[0].X, KaemanAnchors5[0].Y);
        if (elapsed % 114 == 0)
            boss.CueGesture(0.65);

        Vector2 origin = Position(boss);

        // 主轴：高密双旋 9 臂米弹螺旋（双速分层 + 轻弯 + 正弦角调制无死角）
        if (elapsed % 5 == 0)
        {
            int beat = elapsed / 5;
            bool fastTier = beat % 2 == 0;
            double dir = fastTier ? 1.0 : -1.0;
            double spin = beat * 0.17 * dir + Math.Sin(beat * 0.21) * 0.32;
            double v0 = fastTier ? 4.40 : 3.60;
            double floor = fastTier ? 2.40 : 2.05;
            double brake = (v0 - floor) / 52.0;

            for (int i = 0; i < 9; i++)
            {
                double angle = spin + i * Math.Tau / 9.0;
                BulletEntity rice = Fire(bullets, origin, angle, v0, BulletKind.Rice, 2.2, WitherCrimson, 520);
                rice.Brake = brake;
                rice.BrakeFloor = floor;
                rice.TurnRate = dir * 0.0055;
                rice.TurnFrames = 28;
            }
        }

        // 副轴：每 38 帧双翼慢启加速重玉（big24）+ 黄金角相移换位
        if (elapsed % 38 == 18)
        {
            int wave = elapsed / 38;
            double sway = Math.Sin(wave * GoldenPhase * Math.Tau) * 0.14;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 wing = origin + new Vector2(side * 34f, 8f);
                for (int k = 0; k < 4; k++)
                {
                    double angle = Down + side * (-0.15 + k * 0.26) + sway;
                    BulletEntity orb = Fire(bullets, wing, angle, 1.20, BulletKind.Big, 4.5, WitherViolet, 540);
                    orb.SlotOverride = "big24";
                    orb.Accel = 0.045;
                    orb.MaxSpeed = 4.05;
                }
            }

            if (wave % 3 == 2)
            {
                var next = KaemanAnchors5[((wave / 3) + 1) % KaemanAnchors5.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }
}
