using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage4Spells
{
    private const double W = BulletManager.AreaWidth;
    private const double H = BulletManager.AreaHeight;
    private const double Down = Math.PI / 2;
    private const double Tau = Math.Tau;
    private const double GoldenPhase = 0.6180339887498949;
    public const int BridgeDuration = 25 * 60;
    public const string PrecursorsName = "巨符「Precursors' Return」";
    public const string GiantOneName = "王符「The Giant One」";

    private static readonly BulletColor SilverFlash = new(248, 250, 255);
    private static readonly BulletColor NecroCrimson = new(236, 52, 62);
    private static readonly BulletColor NecroPurple = new(192, 92, 248);
    private static readonly BulletColor NecroCyan = new(64, 224, 240);
    private static readonly BulletColor NecroGreen = new(72, 196, 104);
    private static readonly BulletColor NecroGold = new(248, 212, 64);

    private static readonly (double X, double Y)[] ScarfAnchors =
    [
        (W * 0.50, 108.0), (192.0, 118.0), (384.0, 114.0), (224.0, 120.0), (352.0, 106.0),
    ];

    private static readonly (double X, double Y)[] Sadan1Anchors =
    [
        (W * 0.50, 106.0), (176.0, 118.0), (400.0, 114.0), (218.0, 122.0), (358.0, 106.0),
    ];

    private static readonly (double X, double Y)[] Sadan2Anchors =
    [
        (W * 0.50, 108.0), (184.0, 124.0), (392.0, 120.0), (232.0, 106.0), (344.0, 106.0),
    ];

    private static readonly (double X, double Y)[] Sadan3Anchors =
    [
        (W * 0.50, 104.0), (190.0, 118.0), (386.0, 118.0), (236.0, 110.0), (340.0, 110.0),
    ];

    internal sealed class State
    {
        public Squad? Squad;
        public Soldier[]? Army;
        public Golem[]? Golems;
        public Giants? Giants;
        public double? DarknessFront;
    }

    private static BulletEntity Shot(BulletManager manager, double x, double y, double angle,
        double speed, BulletKind kind, double radius, BulletColor color, int lifetime = 600)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, lifetime);
        manager.AddEnemyBullet(bullet);
        return bullet;
    }

    private static void Ring(BulletManager manager, double x, double y, int count, double speed,
        BulletKind kind, double radius, BulletColor color, int lifetime = 600, double offset = 0)
    {
        for (int i = 0; i < count; i++)
            Shot(manager, x, y, offset + i * Math.Tau / count, speed, kind, radius, color, lifetime);
    }

    private static double Aim(double x, double y, double px, double py) => Math.Atan2(py - y, px - x);
    private static int Roll(BossEntity boss, int count) => (int)(boss.Random.Next() * count);
    private static bool At(int frame, int first, int interval) => frame >= first && (frame - first) % interval == 0;

    /// <summary>
    /// 四面道中非符：「翻页手稿」（原创主题 · Scarf）。
    /// 主轴分 3 拍射出等纵向速度 Vy、等差横向速度 Vx 的米弹书页线（Rice 全程保持水平齐平下压）；
    /// 副轴双侧斜向射出高速穿页书签矢弹（Arrow）。
    /// </summary>
    public static void ScarfNonSpell(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        const int cycle = 96;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.2;
        if (timer == 1)
            boss.MoveTo(ScarfAnchors[0].X, ScarfAnchors[0].Y);
        if (local == 2)
            boss.CueGesture(0.60);

        // 主轴：等 Vy 水平展开的「翻页线」米弹（Rice），统一竖直重力加速（Ay > 0）并封顶
        if (local is 8 or 24 or 40)
        {
            int step = (local - 8) / 16;
            const int cols = 8;
            double vy = 1.15 + step * 0.16;
            double maxVy = 2.50 + step * 0.18;
            double shift = Math.Sin(wave * 1.25 + step * 0.45) * 0.32;
            BulletColor col = step % 2 == 0 ? NecroPurple : NecroCyan;

            for (int k = 0; k < cols; k++)
            {
                double vx = (-2.05 + 4.10 * k / (cols - 1)) + shift;
                double speed = Math.Sqrt(vx * vx + vy * vy);
                double angle = Math.Atan2(vy, vx);
                BulletEntity page = Shot(manager, boss.X, boss.Y + 6.0, angle, speed, BulletKind.Rice, 2.3, col, 520);
                page.Ay = 2.6;
                page.OnUpdate = (b, _, _, _) =>
                {
                    if (b.CancelTimer > 0 || !b.Alive)
                        return;
                    if (b.Vy > maxVy)
                    {
                        b.Vy = maxVy;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                    }
                };
            }
        }

        // 副轴：两侧斜射蓄势加速穿页书签矢（Arrow）+ 换位
        if (local is 56 or 68)
        {
            int beat = (local - 56) / 12;
            double sway = Math.Sin(wave * 1.4 + beat) * 0.10;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 3; k++)
                {
                    double angle = Down + side * (-0.36 + k * 0.24) + sway;
                    BulletEntity arrow = Shot(manager, boss.X + side * 46.0, boss.Y + 4.0, angle, 1.55,
                        BulletKind.Arrow, 2.3, NecroCyan, 480);
                    arrow.Accel = 0.048;
                    arrow.MaxSpeed = 3.55;
                }
            }

            if (local == 68)
            {
                var next = ScarfAnchors[(wave + 1) % ScarfAnchors.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    public static void SadanNonSpell(BossEntity boss, BulletManager manager, int timer, double px, double py) =>
        SadanNonSpell1(boss, manager, timer, px, py);

    /// <summary>
    /// 关底一非（兵符前 · 「陶俑方盾推进」，原创主题）：
    /// 主轴在上场放出 3 支由 4 粒等 Vy 珠弹组成的水平短排方盾阵（组间留纵巷、拍间错列）；
    /// 副轴在盾排间隙斜刺加速长矛（Arrow）。
    /// </summary>
    public static void SadanNonSpell1(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        const int cycle = 104;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.2;
        if (timer == 1)
            boss.MoveTo(Sadan1Anchors[0].X, Sadan1Anchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.65);

        // 主轴：3 支水平短排陶俑盾阵（Circle），先高速突进再齐刹稳阵
        if (local is 8 or 28 or 48)
        {
            int step = (local - 8) / 20;
            double vy = 3.30 + step * 0.25;
            double stagger = (step % 2 == 0 ? -24.0 : 24.0) + Math.Sin(wave * 1.15) * 32.0;
            BulletColor col = step % 2 == 0 ? NecroGold : NecroCrimson;

            for (int phalanx = 0; phalanx < 3; phalanx++)
            {
                double centerX = 128.0 + phalanx * 160.0 + stagger;
                double vx = Math.Sin(wave * 0.9 + phalanx) * 0.16;
                double speed = Math.Sqrt(vx * vx + vy * vy);
                double angle = Math.Atan2(vy, vx);

                for (int u = 0; u < 4; u++)
                {
                    double bx = Math.Clamp(centerX + (u - 1.5) * 14.0, 20.0, W - 20.0);
                    BulletEntity shield = Shot(manager, bx, boss.Y + 18.0, angle, speed,
                        BulletKind.Circle, 2.4, col, 520);
                    shield.SlotOverride = "g02_00";
                    shield.Brake = 0.034;
                    shield.BrakeFloor = 1.85 + step * 0.22;
                }
            }
        }

        // 副轴：穿插于盾排之间的斜刺加速长矛（Arrow）+ 换位
        if (local is 18 or 38 or 58)
        {
            int step = (local - 18) / 20;
            double sway = Math.Sin(wave * 1.3 + step * 0.5) * 0.10;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 2; k++)
                {
                    double angle = Down + side * (0.28 + k * 0.34) + sway;
                    BulletEntity spear = Shot(manager, boss.X + side * 28.0, boss.Y + 8.0,
                        angle, 1.55, BulletKind.Arrow, 2.3, NecroCyan, 480);
                    spear.Accel = 0.042;
                    spear.MaxSpeed = 3.65;
                }
            }

            if (local == 58)
            {
                var next = Sadan1Anchors[(wave + 1) % Sadan1Anchors.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    /// <summary>
    /// 关底二非（巨符前 · 「巨像棱角脉动」，原创主题）：
    /// 主轴分 3 拍放出沿正六边形 6 条直边分布的非等速刚性六角脉动鳞环（Scale 保持清晰六角轮廓）；
    /// 副轴由左右墓壁横向挤出带轻重力的紫/绯红重玉（Big / big24）。
    /// </summary>
    public static void SadanNonSpell2(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        const int cycle = 108;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.1;
        if (timer == 1)
            boss.MoveTo(Sadan2Anchors[0].X, Sadan2Anchors[0].Y);
        if (local == 2)
            boss.CueGesture(0.65);

        // 主轴：刚性正六边形震荡波（Scale），按“急刹驻留 / 蓄势外扩”交替呼吸脉动
        if (local is 8 or 22 or 36)
        {
            int step = (local - 8) / 14;
            double rot = wave * 0.137 + step * 0.21;
            bool brakeWave = (wave + step) % 2 == 0;
            BulletColor col = step switch
            {
                0 => NecroGold,
                1 => NecroPurple,
                _ => NecroCrimson,
            };

            const int sides = 6;
            const int perEdge = 4;
            for (int e = 0; e < sides; e++)
            {
                double a0 = rot + e * Tau / sides;
                double a1 = rot + (e + 1) * Tau / sides;
                double x0 = Math.Cos(a0), y0 = Math.Sin(a0);
                double x1 = Math.Cos(a1), y1 = Math.Sin(a1);

                for (int j = 0; j < perEdge; j++)
                {
                    double u = j / (double)perEdge;
                    double pxEdge = x0 + (x1 - x0) * u;
                    double pyEdge = y0 + (y1 - y0) * u;
                    double radial = Math.Sqrt(pxEdge * pxEdge + pyEdge * pyEdge);
                    double angle = Math.Atan2(pyEdge, pxEdge);
                    if (brakeWave)
                    {
                        double speed = radial * 3.85;
                        BulletEntity scale = Shot(manager, boss.X, boss.Y, angle, speed, BulletKind.Scale, 2.4, col, 520);
                        scale.Brake = speed * 0.024;
                        scale.BrakeFloor = radial * 2.15;
                    }
                    else
                    {
                        double speed = radial * 1.15;
                        BulletEntity scale = Shot(manager, boss.X, boss.Y, angle, speed, BulletKind.Scale, 2.4, col, 520);
                        scale.Accel = radial * 0.036;
                        scale.MaxSpeed = radial * 3.05;
                    }
                }
            }
        }

        // 副轴：左右墓壁横向挤出带轻重力重玉（Big / big24）+ 换位
        if (local == 62)
        {
            double wallSway = Math.Sin(wave * 1.4) * 24.0;
            BulletColor orbCol = wave % 2 == 0 ? NecroPurple : NecroCrimson;
            for (int side = -1; side <= 1; side += 2)
            {
                double wx = side < 0 ? 14.0 : W - 14.0;
                for (int k = 0; k < 2; k++)
                {
                    double wy = 120.0 + k * 78.0 + wallSway;
                    double vx = -side * 2.40;
                    double vy = -0.35 + k * 0.25;
                    double speed = Math.Sqrt(vx * vx + vy * vy);
                    double angle = Math.Atan2(vy, vx);
                    BulletEntity blockOrb = Shot(manager, wx, wy, angle, speed, BulletKind.Big, 4.5, orbCol, 560);
                    blockOrb.SlotOverride = "big24";
                    blockOrb.Ay = 1.65;
                    blockOrb.OnUpdate = static (b, _, _, _) =>
                    {
                        if (b.CancelTimer > 0 || !b.Alive)
                            return;
                        if (b.Vy > 2.35)
                            b.Vy = 2.35;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                    };
                }
            }

            var next = Sadan2Anchors[(wave + 1) % Sadan2Anchors.Length];
            boss.MoveTo(next.X, next.Y);
        }
    }

    /// <summary>
    /// 关底三非（王符前 · 「死灵王座礼剑 × 折光星流」，原创主题）：
    /// 主轴在 Sadan 两侧定格 14 刃 V 形王座银白礼剑，由外向内逐帧波浪式亮色抽击俯冲（Knife）；
    /// 副轴左右高角挥出冰青珠流，飞行半程后骤然向内折角 33° 并变红加速切入（Circle）。
    /// </summary>
    public static void SadanNonSpell3(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        const int cycle = 112;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.2;
        if (timer == 1)
            boss.MoveTo(Sadan3Anchors[0].X, Sadan3Anchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.75, special: true);

        // 主轴：对称 V 形 14 刃礼剑列阵，由外向内波浪启程加速俯冲（Knife）
        if (local == 8)
        {
            double sway = Math.Sin(wave * 1.35) * 0.10;
            for (int side = -1; side <= 1; side += 2)
            {
                BulletColor armedCol = side < 0 ? NecroCyan : NecroCrimson;
                for (int i = 0; i < 7; i++)
                {
                    double spreadOut = Down - side * (0.65 + (6 - i) * 0.14);
                    double v0 = 2.8 + (6 - i) * 0.55;
                    const int brakeFrames = 18;
                    int launchAge = 24 + i * 3;
                    double diveAngle = Down + side * (-0.18 + i * 0.11) + sway;

                    BulletEntity blade = BulletEntity.CreateAngle(
                        boss.X, boss.Y - 6.0, spreadOut, v0, BulletKind.Knife, 2.4, SilverFlash, 540);
                    blade.SlotOverride = "g04_00";
                    blade.Brake = v0 / brakeFrames;
                    blade.BrakeFloor = 0.0;
                    blade.OnUpdate = (b, _, _, _) =>
                    {
                        if (b.CancelTimer > 0 || !b.Alive)
                            return;
                        if (b.Age == brakeFrames + 1)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            b.Angle = diveAngle;
                        }
                        if (b.Age == launchAge - 6)
                        {
                            b.SlotOverride = null;
                            b.Color = armedCol;
                        }
                        else if (b.Age == launchAge)
                        {
                            b.SetVelocity(diveAngle, 0.70);
                            b.Accel = 0.052;
                            b.MaxSpeed = 3.60;
                            b.BaseSpeed = 3.60;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                    manager.AddEnemyBullet(blade);
                }
            }
        }

        // 副轴：2 拍先急刹聚势再 33°（0.58 rad）内折加速变色星流（Circle / g02_00）+ 换位
        if (local is 52 or 66)
        {
            int beat = (local - 52) / 14;
            double sway = Math.Sin(wave * 1.2 + beat) * 0.08;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 4; k++)
                {
                    double angle0 = Down + side * (0.28 + k * 0.18) + sway;
                    double refractAngle = angle0 - side * 0.58;
                    BulletEntity star = BulletEntity.CreateAngle(
                        boss.X + side * 42.0, boss.Y - 6.0, angle0, 3.40,
                        BulletKind.Circle, 2.4, NecroCyan, 520);
                    star.SlotOverride = "g02_00";
                    star.Brake = 0.048;
                    star.BrakeFloor = 1.25;
                    star.OnUpdate = (b, _, _, _) =>
                    {
                        if (b.CancelTimer > 0 || !b.Alive)
                            return;
                        if (b.Age == 34)
                        {
                            b.Brake = 0.0;
                            b.BrakeFloor = 0.0;
                            b.SetVelocity(refractAngle, 1.20);
                            b.Accel = 0.055;
                            b.MaxSpeed = 3.45;
                            b.BaseSpeed = 3.45;
                            b.AuraSlowed = false;
                            b.Color = NecroCrimson;
                            b.OnUpdate = null;
                        }
                    };
                    manager.AddEnemyBullet(star);
                }
            }

            if (local == 66)
            {
                var next = Sadan3Anchors[(wave + 1) % Sadan3Anchors.Length];
                boss.MoveTo(next.X, next.Y);
            }
        }
    }

    private const int SquadRoundFrames = 192;

    public readonly record struct HealTether(double X0, double Y0, double X1, double Y1, double Progress,
        BulletColor Color, bool ShowNodes = false);

    internal sealed class Member(double x, double baseY, string sprite, double height, BulletColor color, double phase)
    {
        public readonly double HomeX = x;
        public readonly double HomeY = baseY;
        public double X = x;
        public double Y = baseY;
        public double TargetX = x;
        public double TargetY = baseY;
        public readonly string Label = sprite;
        public readonly string Sprite = "backgrounds/stage4/Undead_" + sprite + ".png";
        public readonly double Height = height;
        public readonly BulletColor Color = color;
        private readonly double _phase = phase;
        public bool Active;

        public void FloatToTarget(int timer, double lerp = 0.10)
        {
            X += (TargetX - X) * lerp;
            Y += (TargetY + Math.Sin(timer * 0.025 + _phase) * 7.0 - Y) * lerp;
        }
    }

    internal sealed class Squad
    {
        public readonly Member[] Members =
        [
            new(112, 128, "Warrior", 96, SilverFlash, 0.0),
            new(W - 96, 92, "Archer", 66, NecroGreen, 1.25),
            new(96, 92, "Mage", 88, NecroCyan, 2.30),
            new(W - 112, 124, "Priest", 82, NecroPurple, 3.55),
        ];

        public int Round = -1;
        public readonly int[] Pair = new int[2];
        public HealTether? Tether;
    }

    private static double EaseSmooth(double t)
    {
        double c = Math.Clamp(t, 0.0, 1.0);
        return c * c * (3.0 - 2.0 * c);
    }

    /// <summary>
    /// 四面道中 Scarf 符卡：队符「Necrotic Squad」（亡灵双阵协同重做版）。
    /// 偶数回合（先锋阵 Vanguard Phalanx · Warrior + Priest）：
    ///   · Warrior 两次横跨中上场，留下三层平行银白弯刀列，转绯红后限时弧切扫掠；
    ///   · Priest 牵引连线蓄势，在连线 5 个节点凝出六点紫晶圣环并分层缓坠。
    /// 奇数回合（奥术交叉火 Arcane Crossfire · Archer + Mage）：
    ///   · Mage 三段巡航展开青色双十芒星环弹阵（g02_00），定型后逆向分层旋散；
    ///   · Archer 三段抛射翡翠重力箭雨并装填 5 矢纵向狙击箭匣错拍齐射；
    ///   · Priest 在中后段牵引 Scarf 绽放紫晶护环。
    /// 每回合两次 Scarf 统帅布下 10 枚 V 字翼形紫晶命令弹（Circle），一次壁面反弹收束。
    /// </summary>
    public static void NecroticSquad(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage4Pattern ??= new State();
        Squad squad = state.Squad ??= new Squad();

        int elapsed = Math.Max(0, timer - 1);
        int round = elapsed / SquadRoundFrames;
        int local = elapsed % SquadRoundFrames;
        double mirror = (round / 2) % 2 == 0 ? 1.0 : -1.0;

        boss.MoveSpeed = 2.0;
        boss.MoveTo(W * 0.5 + Math.Sin(timer * 0.014) * 42.0, 98.0 + Math.Cos(timer * 0.020) * 6.0);

        if (squad.Round != round)
        {
            squad.Round = round;
            squad.Tether = null;
            boss.CueGesture(0.7);
            if (round % 2 == 0)
            {
                squad.Pair[0] = 0; // Warrior + Priest (Vanguard Phalanx)
                squad.Pair[1] = 3;
            }
            else
            {
                squad.Pair[0] = 1; // Archer + Mage (Arcane Crossfire)
                squad.Pair[1] = 2;
            }

            for (int i = 0; i < squad.Members.Length; i++)
            {
                Member m = squad.Members[i];
                m.Active = i == squad.Pair[0] || i == squad.Pair[1];
                if (m.Active)
                    SquadBurst(manager, m.X, m.Y, m.Color, 1.15, 24);
            }
        }

        UpdateSquadPositions(boss, squad, timer, round, local, mirror);
        RunSquadAttacks(boss, manager, squad, timer, round, local, mirror, px, py);
    }

    private static void UpdateSquadPositions(BossEntity boss, Squad squad, int timer, int round, int local, double mirror)
    {
        Member warrior = squad.Members[0];
        Member archer = squad.Members[1];
        Member mage = squad.Members[2];
        Member priest = squad.Members[3];

        bool vanguard = round % 2 == 0;
        double leftFlank = mirror > 0 ? 76.0 : W - 76.0;
        double rightFlank = mirror > 0 ? W - 76.0 : 76.0;

        if (vanguard)
        {
            // Warrior：两次弧线横扫（全程保持安全高度）
            if (local < 16)
            {
                warrior.TargetX = leftFlank;
                warrior.TargetY = 166.0;
                warrior.FloatToTarget(timer, 0.18);
            }
            else if (local <= 58)
            {
                double t = EaseSmooth((local - 16) / 42.0);
                warrior.X = leftFlank + (rightFlank - leftFlank) * t;
                warrior.Y = 166.0 + Math.Sin(t * Math.PI) * 44.0;
            }
            else if (local < 98)
            {
                warrior.TargetX = rightFlank;
                warrior.TargetY = 170.0;
                warrior.FloatToTarget(timer, 0.16);
            }
            else if (local <= 140)
            {
                double t = EaseSmooth((local - 98) / 42.0);
                warrior.X = rightFlank + (leftFlank - rightFlank) * t;
                warrior.Y = 172.0 + Math.Sin(t * Math.PI) * 40.0;
            }
            else
            {
                warrior.TargetX = mirror > 0 ? 112.0 : W - 112.0;
                warrior.TargetY = 132.0;
                warrior.FloatToTarget(timer, 0.12);
            }

            // Priest：先居对翼蓄力连线，再换位牵引第二段横扫
            priest.TargetX = local < 68
                ? (mirror > 0 ? 464.0 : 112.0)
                : (mirror > 0 ? 112.0 : 464.0);
            priest.TargetY = 122.0;
            priest.FloatToTarget(timer, 0.12);

            // Archer & Mage 待命高位对称警戒
            archer.TargetX = mirror > 0 ? W - 96.0 : 96.0;
            archer.TargetY = 92.0;
            archer.FloatToTarget(timer, 0.10);

            mage.TargetX = mirror > 0 ? 96.0 : W - 96.0;
            mage.TargetY = 92.0;
            mage.FloatToTarget(timer, 0.10);
        }
        else
        {
            // Archer：高位双翼三段交叉游走
            if (local < 72)
            {
                archer.TargetX = mirror > 0 ? 104.0 : W - 104.0;
                archer.TargetY = 94.0;
            }
            else if (local < 134)
            {
                archer.TargetX = mirror > 0 ? W - 104.0 : 104.0;
                archer.TargetY = 94.0;
            }
            else
            {
                archer.TargetX = mirror > 0 ? 136.0 : W - 136.0;
                archer.TargetY = 98.0;
            }
            archer.FloatToTarget(timer, 0.12);

            // Mage：三段焦点横扫对应三次双八芒星阵
            if (local < 64)
            {
                mage.TargetX = mirror > 0 ? 416.0 : 160.0;
                mage.TargetY = 162.0;
            }
            else if (local < 124)
            {
                mage.TargetX = W * 0.5;
                mage.TargetY = 178.0;
            }
            else
            {
                mage.TargetX = mirror > 0 ? 160.0 : 416.0;
                mage.TargetY = 162.0;
            }
            mage.FloatToTarget(timer, 0.12);

            // Warrior 待命外翼
            warrior.TargetX = mirror > 0 ? 78.0 : W - 78.0;
            warrior.TargetY = 128.0;
            warrior.FloatToTarget(timer, 0.10);

            // Priest 中后段靠向 Scarf 施加圣契强化
            if (local is >= 76 and <= 138)
            {
                priest.TargetX = Math.Clamp(boss.X + mirror * 84.0, 68.0, W - 68.0);
                priest.TargetY = boss.Y + 28.0;
            }
            else
            {
                priest.TargetX = mirror > 0 ? W - 78.0 : 78.0;
                priest.TargetY = 128.0;
            }
            priest.FloatToTarget(timer, 0.12);
        }
    }

    private static void RunSquadAttacks(BossEntity boss, BulletManager manager, Squad squad,
        int timer, int round, int local, double mirror, double px, double py)
    {
        Member warrior = squad.Members[0];
        Member archer = squad.Members[1];
        Member mage = squad.Members[2];
        Member priest = squad.Members[3];

        squad.Tether = null;

        if (round % 2 == 0)
        {
            // 1) Warrior 主轴：平行双层银白弯刀排（Knife），定格转绯红后限时弧切
            bool firstDash = local is >= 16 and <= 56 && (local - 16) % 5 == 0;
            bool secondDash = local is >= 98 and <= 138 && (local - 98) % 5 == 0;
            if (firstDash || secondDash)
            {
                int beat = firstDash ? (local - 16) / 5 : (local - 98) / 5;
                double dashDir = (firstDash ? 1.0 : -1.0) * mirror;
                double slashAngle = Down + dashDir * (0.28 - beat * 0.015);
                double turn = -dashDir * 0.0048;
                for (int step = 0; step < 3; step++)
                {
                    int s = step;
                    double spawnAngle = Down - dashDir * 0.65 + s * Math.PI * 0.08;
                    double v0 = 0.95 + s * 0.36;
                    double maxSpeed = s switch { 0 => 3.15, 1 => 2.80, _ => 2.45 };
                    int launchAge = 28 + s * 5;
                    BulletEntity blade = Shot(manager, warrior.X, warrior.Y, spawnAngle, v0,
                        BulletKind.Knife, 2.3, SilverFlash, 500);
                    blade.Brake = v0 / 13.0;
                    blade.BrakeFloor = 0.0;
                    blade.OnUpdate = (b, _, _, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Age == 13)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            b.Angle = slashAngle;
                        }
                        else if (b.Age == 22)
                        {
                            b.Color = NecroCrimson;
                        }
                        else if (b.Age == launchAge)
                        {
                            b.SetVelocity(slashAngle, 1.15);
                            b.Accel = 0.052;
                            b.MaxSpeed = maxSpeed;
                            b.TurnRate = turn;
                            b.TurnFrames = 40;
                            b.BaseSpeed = maxSpeed;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                }
            }

            // 2) Priest 副轴：圣契连线 5 节点凝出菱形紫晶弹（Circle）后分层缓坠
            if (local is >= 16 and <= 60)
            {
                double prog = (local - 16) / 44.0;
                squad.Tether = new HealTether(priest.X, priest.Y, warrior.X, warrior.Y, prog, NecroPurple, ShowNodes: true);
                if (local == 60)
                    EmitSanctuaryDiamonds(manager, priest.X, priest.Y, warrior.X, warrior.Y, mirror);
            }
            else if (local is >= 98 and <= 142)
            {
                double prog = (local - 98) / 44.0;
                squad.Tether = new HealTether(priest.X, priest.Y, warrior.X, warrior.Y, prog, NecroPurple, ShowNodes: true);
                if (local == 142)
                    EmitSanctuaryDiamonds(manager, priest.X, priest.Y, warrior.X, warrior.Y, -mirror);
            }
        }
        else
        {
            // 3) Mage 主轴：双层八芒星环弹阵（Circle / g02_00 青色），定型后逆向分层旋散
            if (local is 16 or 76 or 136)
            {
                int beat = local == 16 ? 0 : (local == 76 ? 1 : 2);
                double cx = Math.Clamp(mage.X, 108.0, W - 108.0);
                double cy = mage.Y + 18.0;
                double basePhase = -Math.PI * 0.5 + beat * 0.24 + round * 0.17;
                double spin = (beat % 2 == 0 ? 1.0 : -1.0) * mirror;

                for (int layer = 0; layer < 2; layer++)
                {
                    int lv = layer;
                    double r = lv == 0 ? 26.0 : 46.0;
                    int formFrames = lv == 0 ? 22 : 28;
                    double v0 = 2.0 * r / (formFrames - 1.0);
                    double turnDir = lv == 0 ? spin : -spin;
                    double launchOffset = turnDir * 0.52;
                    double startSpeed = lv == 0 ? 0.95 : 1.05;
                    double accel = lv == 0 ? 0.044 : 0.048;
                    double maxSpeed = lv == 0 ? 2.50 : 3.05;

                    for (int k = 0; k < 10; k++)
                    {
                        double vertexAngle = basePhase + (k + lv * 0.5) * Tau / 10.0;
                        double launchAngle = vertexAngle + launchOffset;
                        double turnRate = turnDir * 0.0052;
                        BulletEntity orb = Shot(manager, cx, cy, vertexAngle, v0,
                            BulletKind.Circle, 2.3, NecroCyan, 520);
                        orb.SlotOverride = "g02_00";
                        orb.Brake = v0 / formFrames;
                        orb.BrakeFloor = 0.0;
                        orb.OnUpdate = (b, _, _, _) =>
                        {
                            if (!b.Alive || b.CancelTimer > 0)
                                return;
                            if (b.Age == formFrames)
                            {
                                b.Vx = 0.0;
                                b.Vy = 0.0;
                                b.Brake = 0.0;
                            }
                            else if (b.Age == 40)
                            {
                                b.SetVelocity(launchAngle, startSpeed);
                                b.Accel = accel;
                                b.MaxSpeed = maxSpeed;
                                b.TurnRate = turnRate;
                                b.TurnFrames = 44;
                                b.BaseSpeed = maxSpeed;
                                b.AuraSlowed = false;
                                b.OnUpdate = null;
                            }
                        };
                    }
                }
            }

            // 4) Archer 副轴 A：抛物线翡翠箭雨（Arrow）
            if (local is 20 or 84 or 148)
            {
                int beat = local == 20 ? 0 : (local == 84 ? 1 : 2);
                const int arrows = 11;
                double shift = (beat % 2 == 0 ? -0.15 : 0.15) * mirror;
                for (int i = 0; i < arrows; i++)
                {
                    double u = (i - 5.0) / 5.0;
                    double vx = u * 2.10 + shift;
                    double vy = -2.35 - (i % 2 == 0 ? 0.25 : 0.0);
                    double speed = Math.Sqrt(vx * vx + vy * vy);
                    double angle = Math.Atan2(vy, vx);

                    BulletEntity rain = Shot(manager, archer.X, archer.Y - 6.0, angle, speed,
                        BulletKind.Arrow, 2.2, NecroGreen, 540);
                    rain.Ay = 4.5;
                    rain.OnUpdate = static (b, _, _, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Vy > 3.20)
                            b.Vy = 3.20;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                    };
                }
            }

            // 4) Archer 副轴 B：5 矢纵向箭匣齐射（Arrow）
            if (local is 52 or 116 or 172)
            {
                double snapX = archer.X;
                double snapY = archer.Y;
                double lockedAngle = Down;
                for (int i = 0; i < 5; i++)
                {
                    int idx = i;
                    double dy = 14.0 + (idx - 2.0) * 7.5;
                    double dist = Math.Max(1.0, Math.Abs(dy));
                    double formAngle = dy >= 0.0 ? Down : -Down;
                    double v0 = 2.0 * dist / 15.0;
                    int launchAge = 28 + idx * 3;

                    BulletEntity arrow = Shot(manager, snapX, snapY, formAngle, v0,
                        BulletKind.Arrow, 2.2, NecroGreen, 520);
                    arrow.Brake = v0 / 16.0;
                    arrow.BrakeFloor = 0.0;
                    arrow.OnUpdate = (b, curPx, curPy, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Age == 16)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            lockedAngle = Aim(snapX, snapY + 14.0, curPx, curPy);
                            b.Angle = lockedAngle;
                        }
                        else if (b.Age == launchAge)
                        {
                            b.SetVelocity(lockedAngle, 1.55);
                            b.Accel = 0.090;
                            b.MaxSpeed = 3.80;
                            b.BaseSpeed = 3.80;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                }
            }

            // 5) Priest 中后段强化 Scarf 统帅（Circle 紫晶护环）
            if (local is >= 88 and <= 132)
            {
                double prog = (local - 88) / 44.0;
                squad.Tether = new HealTether(priest.X, priest.Y, boss.X, boss.Y, prog, NecroPurple, ShowNodes: false);
                if (local == 132)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double spread = -1.0 + 2.0 * i / 7.0;
                        double formAngle = Down + spread * 1.15;
                        double launchAngle = Down + spread * 0.72;
                        double turnRate = (i < 4 ? -1.0 : 1.0) * 0.0042;
                        BulletEntity orb = Shot(manager, boss.X, boss.Y, formAngle, 2.25,
                            BulletKind.Circle, 2.3, NecroPurple, 520);
                        orb.Brake = 2.25 / 15.0;
                        orb.BrakeFloor = 0.0;
                        orb.OnUpdate = (b, _, _, _) =>
                        {
                            if (!b.Alive || b.CancelTimer > 0)
                                return;
                            if (b.Age == 15)
                            {
                                b.Vx = 0.0;
                                b.Vy = 0.0;
                                b.Brake = 0.0;
                                b.Angle = launchAngle;
                            }
                            else if (b.Age == 26)
                            {
                                b.SetVelocity(launchAngle, 1.00);
                                b.Accel = 0.042;
                                b.MaxSpeed = 2.40;
                                b.TurnRate = turnRate;
                                b.TurnFrames = 36;
                                b.BaseSpeed = 2.40;
                                b.AuraSlowed = false;
                                b.OnUpdate = null;
                            }
                        };
                    }
                }
            }
        }

        // 6) Scarf 统帅命令弹：每回合两次 10 枚 V 字翼形紫晶弹（Circle），一次壁面反弹
        if (local is 64 or 156)
        {
            boss.CueGesture(0.60);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 5; k++)
                {
                    double dx = side * (12.0 + k * 7.0);
                    double dy = 7.0 + k * 4.5;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double formAngle = Math.Atan2(dy, dx);
                    double v0 = 2.0 * dist / 25.0;
                    double launchAngle = Down + side * (0.34 + k * 0.14);

                    BulletEntity chevron = Shot(manager, boss.X, boss.Y + 8.0, formAngle, v0,
                        BulletKind.Circle, 2.3, NecroPurple, 540);
                    chevron.Brake = v0 / 26.0;
                    chevron.BrakeFloor = 0.0;
                    chevron.OnUpdate = (b, _, _, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Age == 26)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            b.Angle = launchAngle;
                        }
                        else if (b.Age == 34)
                        {
                            b.SetVelocity(launchAngle, 1.25);
                            b.Accel = 0.052;
                            b.MaxSpeed = 2.85;
                            b.BounceLeft = 1;
                            b.BounceSpeedScale = 0.92;
                            b.BaseSpeed = 2.85;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                }
            }
        }
    }

    private static void EmitSanctuaryDiamonds(BulletManager manager, double x0, double y0, double x1, double y1,
        double dashSign)
    {
        ReadOnlySpan<double> nodes = [0.15, 0.325, 0.50, 0.675, 0.85];
        for (int nodeIdx = 0; nodeIdx < nodes.Length; nodeIdx++)
        {
            double u = nodes[nodeIdx];
            double nx = x0 + (x1 - x0) * u;
            double ny = y0 + (y1 - y0) * u;
            bool fastBand = nodeIdx % 2 == 0;
            double bandShift = (fastBand ? 0.32 : -0.32) * dashSign;
            double ay = fastBand ? 3.2 : 2.6;
            double maxVy = fastBand ? 2.95 : 2.55;

            for (int k = 0; k < 6; k++)
            {
                double a = k * Tau / 6.0 + Math.PI / 6.0;
                double driftVx = Math.Cos(a) * 0.48 + bandShift;
                BulletEntity orb = Shot(manager, nx, ny, a, 1.95, BulletKind.Circle, 2.3, NecroPurple, 540);
                orb.Brake = 1.95 / 15.0;
                orb.BrakeFloor = 0.0;
                orb.OnUpdate = (b, _, _, _) =>
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        return;
                    if (b.Age == 15)
                    {
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Brake = 0.0;
                    }
                    else if (b.Age == 26)
                    {
                        b.Vx = driftVx;
                        b.Vy = 0.62;
                        b.Ay = ay;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                        b.BaseSpeed = maxVy;
                        b.AuraSlowed = false;
                    }
                    else if (b.Age > 26 && b.Vy > maxVy)
                    {
                        b.Vy = maxVy;
                        b.Angle = Math.Atan2(b.Vy, b.Vx);
                    }
                };
            }
        }
    }

    private static void SquadBurst(BulletManager manager, double x, double y, BulletColor color, double speed, int lifetime)
    {
        for (int i = 0; i < 8; i++)
            Shot(manager, x, y, (2 * i + 1) * Math.PI / 8, speed, BulletKind.Circle, 2, color, lifetime).Harmless = true;
    }

    internal enum SoldierPhase { Active, Down, Reviving }
    internal enum SoldierRole { WallLeft, WallTop, WallRight }

    internal sealed class Soldier(BossEntity boss, State ownerState, int row, int column, double x, double y,
        SoldierRole role = SoldierRole.WallTop)
        : ICombatTarget, Player.ISpellTarget
    {
        public const double MaxHpValue = 48.0;
        public const int DownDuration = 210;
        public const int ReviveDuration = 38;

        private readonly BossEntity _boss = boss;
        private readonly State _ownerState = ownerState;
        public readonly int Row = row;
        public readonly int Column = column;
        public readonly SoldierRole Role = role;
        public readonly double HomeX = x;
        public readonly double HomeY = y;
        public double X { get; set; } = x;
        public double Y { get; set; } = y;
        public double Hp = MaxHpValue;
        public double MaxHp => MaxHpValue;
        public SoldierPhase Phase;
        public int Timer;
        public bool Attacking;

        public bool Alive => Phase == SoldierPhase.Active && Hp > 0 && ReferenceEquals(_boss.Stage4Pattern, _ownerState);
        public bool Attackable => Alive;
        public double Size => 16.0;
        public Hitbox Hitbox => Hitbox.Circle(X, Y, 16.0);
        public BulletColor FxColor => Clay;

        public bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
        {
            if (!Alive)
                return false;
            Hp = Math.Max(0, Hp - amount);
            if (Hp > 0)
                return false;

            Phase = SoldierPhase.Down;
            Timer = 0;
            Hp = 0;
            Attacking = false;
            _boss.TakeDamage(200);
            _boss.TerracottaDefeated?.Invoke(X, Y);
            return true;
        }

        bool Player.ISpellTarget.TakeDamage(double amount) => TakeDamage(amount, DamageSource.Main);
    }

    internal enum GolemPhase { Sleeping, Waking, Slamming, Down, Reviving }

    internal sealed class Golem(BossEntity boss, State ownerState, double x, double y, int side)
        : ICombatTarget, Player.ISpellTarget
    {
        public const double MaxHpValue = 180.0;
        public const int DownDuration = 240;
        public const int ReviveDuration = 38;

        private readonly BossEntity _boss = boss;
        private readonly State _ownerState = ownerState;
        public readonly double HomeX = x;
        public readonly double HomeY = y;
        public readonly int Side = side;
        public double X { get; set; } = x;
        public double Y { get; set; } = y;
        public double Hp = MaxHpValue;
        public double MaxHp => MaxHpValue;
        public GolemPhase Phase = GolemPhase.Sleeping;
        public int Timer;
        public int SlamPulseAge = -1;

        public bool Alive => Phase is not (GolemPhase.Down or GolemPhase.Reviving) && Hp > 0
            && ReferenceEquals(_boss.Stage4Pattern, _ownerState);
        public bool Attackable => Alive;
        public double Size => 28.0;
        public Hitbox Hitbox => Hitbox.Circle(X, Y, 28.0);
        public BulletColor FxColor => NecroGold;

        public bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
        {
            if (!Alive)
                return false;
            Hp = Math.Max(0, Hp - amount);
            if (Hp > 0)
                return false;

            Phase = GolemPhase.Down;
            Timer = 0;
            Hp = 0;
            SlamPulseAge = -1;
            _boss.TakeDamage(320);
            _boss.TerracottaDefeated?.Invoke(X, Y);
            return true;
        }

        bool Player.ISpellTarget.TakeDamage(double amount) => TakeDamage(amount, DamageSource.Main);
    }

    internal static IEnumerable<ICombatTarget> ActiveTerracottaTargets(BossEntity boss)
    {
        if (boss.Stage4Pattern is not { } state)
            yield break;
        if (state.Army != null)
            foreach (Soldier s in state.Army)
                if (s.Alive)
                    yield return s;
        if (state.Golems != null)
            foreach (Golem g in state.Golems)
                if (g.Alive)
                    yield return g;
    }

    private static readonly BulletColor Clay = new(232, 158, 92);
    private static readonly BulletColor Melee = new(226, 136, 76);

    /// <summary>
    /// 关底一符（SkyBlock F6 阶段一角斗场重做版）：兵符「Terracotta Army」。
    ///   · 20 尊兵马俑沿 U 形角斗场壁列阵（左壁 7 / 顶廊 6 / 右壁 7），与两尊沉睡石魔像（Sleeping_Golem）均接入常规敌机受击/击破/掉血特效；
    ///   · 偶数轮（Wave A）两侧壁俑出列，投出带限时弯弧与单次壁面反弹的真花瓣玫瑰圆弹（Circle / g02_00）；
    ///   · 奇数轮（Wave B）顶廊俑齐步踏出，形成两段定型阶梯陶玉齐射（Circle）；
    ///   · 角落两尊沉睡石魔像轮流苏醒蓄势砸地，扫出缓速金玉震荡波（Circle），击倒后进入聚魂复活倒计时。
    /// </summary>
    public static void TerracottaArmy(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage4Pattern ??= new State();
        if (state.Army == null)
        {
            var army = new Soldier[20];
            for (int i = 0; i < 7; i++)
                army[i] = new Soldier(boss, state, i, 0, 44.0, 128.0 + i * 44.0, SoldierRole.WallLeft);
            for (int i = 0; i < 6; i++)
                army[7 + i] = new Soldier(boss, state, 0, i, 118.0 + i * 68.0, 82.0, SoldierRole.WallTop);
            for (int i = 0; i < 7; i++)
                army[13 + i] = new Soldier(boss, state, i, 1, W - 44.0, 128.0 + i * 44.0, SoldierRole.WallRight);
            state.Army = army;
            state.Golems =
            [
                new Golem(boss, state, 118.0, 154.0, side: -1),
                new Golem(boss, state, W - 118.0, 154.0, side: 1),
            ];
            return;
        }

        boss.MoveTo(W / 2 + Math.Sin(timer * .006) * 18, 112 + Math.Sin(timer * .011) * 5);

        int elapsed = Math.Max(0, timer - 1);
        int cycleIdx = elapsed / 240;
        int local = elapsed % 240;
        if (local is 10 or 126)
            boss.CueGesture(0.65);

        for (int idx = 0; idx < state.Army.Length; idx++)
        {
            Soldier soldier = state.Army[idx];
            switch (soldier.Phase)
            {
                case SoldierPhase.Active:
                    AdvanceColosseumSoldier(manager, soldier, idx, cycleIdx, local);
                    break;
                case SoldierPhase.Down when ++soldier.Timer >= Soldier.DownDuration:
                    soldier.Phase = SoldierPhase.Reviving;
                    soldier.Timer = 0;
                    break;
                case SoldierPhase.Reviving when ++soldier.Timer >= Soldier.ReviveDuration:
                    soldier.Phase = SoldierPhase.Active;
                    soldier.Timer = 0;
                    soldier.Hp = Soldier.MaxHpValue;
                    soldier.X = soldier.HomeX;
                    soldier.Y = soldier.HomeY;
                    ClayParticles(boss, manager, soldier.X, soldier.Y, 6, 1.1, 24);
                    break;
            }
        }

        if (state.Golems != null)
            UpdateColosseumGolems(boss, manager, state.Golems, cycleIdx, local);
    }

    private static void AdvanceColosseumSoldier(BulletManager manager, Soldier soldier, int index, int cycleIdx, int local)
    {
        soldier.X = soldier.HomeX;
        soldier.Y = soldier.HomeY;
        soldier.Attacking = false;

        if (soldier.Role is SoldierRole.WallLeft or SoldierRole.WallRight)
        {
            // Wave A (0..116)：壁龛兵俑交错出列掷出「Flower of Truth」弯弧壁反玫瑰圆弹（Circle / g02_00）
            int cohort = soldier.Row % 2;
            int activeCohort = cycleIdx % 2;
            if (cohort != activeCohort || local > 110)
                return;

            double inward = soldier.Role == SoldierRole.WallLeft ? 1.0 : -1.0;
            soldier.Attacking = local < 86;
            if (local <= 24)
                soldier.X += inward * 64.0 * EaseSmooth(local / 24.0);
            else if (local <= 68)
                soldier.X += inward * 64.0;
            else if (local <= 100)
                soldier.X += inward * 64.0 * (1.0 - EaseSmooth((local - 68) / 32.0));

            if (local is 36 or 58)
            {
                int beat = local == 36 ? 0 : 1;
                double aimBase = Down - inward * (0.64 - soldier.Row * 0.055 + beat * 0.14);
                BulletColor roseColor = beat == 0 ? NecroCrimson : Clay;
                for (int k = 0; k < 2; k++)
                {
                    double angle = aimBase - inward * (k * 0.24);
                    BulletEntity rose = Shot(manager, soldier.X, soldier.Y, angle, 2.25,
                        BulletKind.Circle, 2.3, roseColor, 540);
                    rose.SlotOverride = "g02_00";
                    rose.TurnRate = -inward * 0.0056;
                    rose.TurnFrames = 42;
                    rose.BounceLeft = 1;
                    rose.BounceSpeedScale = 0.88;
                }
            }
        }
        else
        {
            // Wave B (120..215)：顶廊陶俑齐步踏出，先横列定型再齐射阶梯陶玉（Circle）
            if (local is < 120 or > 215)
                return;

            int sub = local - 120;
            soldier.Attacking = sub < 76;
            if (sub <= 22)
                soldier.Y += 54.0 * EaseSmooth(sub / 22.0);
            else if (sub <= 64)
                soldier.Y += 54.0;
            else
                soldier.Y += 54.0 * (1.0 - EaseSmooth((sub - 64) / 31.0));

            if (sub == 34)
            {
                double skew = (soldier.Column % 2 == 0 ? 1.0 : -1.0) * (cycleIdx % 2 == 0 ? 0.14 : -0.14);
                double[] speeds = [1.85, 2.35];
                for (int layer = 0; layer < speeds.Length; layer++)
                {
                    double targetAngle = Down + skew + (layer - 0.5) * 0.10;
                    double targetSpeed = speeds[layer];
                    double spreadAngle = Down + (layer == 0 ? -0.68 : 0.68);
                    BulletEntity orb = Shot(manager, soldier.X, soldier.Y, spreadAngle, 1.50,
                        BulletKind.Circle, 2.3, layer == 0 ? Melee : Clay, 500);
                    orb.Brake = 1.50 / 16.0;
                    orb.BrakeFloor = 0.0;
                    orb.OnUpdate = (b, _, _, _) =>
                    {
                        if (!b.Alive || b.CancelTimer > 0)
                            return;
                        if (b.Age == 16)
                        {
                            b.Vx = 0.0;
                            b.Vy = 0.0;
                            b.Brake = 0.0;
                            b.Angle = targetAngle;
                        }
                        else if (b.Age == 30)
                        {
                            b.SetVelocity(targetAngle, targetSpeed);
                            b.BaseSpeed = targetSpeed;
                            b.AuraSlowed = false;
                            b.OnUpdate = null;
                        }
                    };
                }
            }
        }
    }

    private static void UpdateColosseumGolems(BossEntity boss, BulletManager manager, Golem[] golems, int cycleIdx, int local)
    {
        int activeIdx = cycleIdx % 2;
        for (int i = 0; i < golems.Length; i++)
        {
            Golem g = golems[i];
            if (g.SlamPulseAge >= 0 && ++g.SlamPulseAge >= 32)
                g.SlamPulseAge = -1;

            if (g.Phase == GolemPhase.Down)
            {
                if (++g.Timer >= Golem.DownDuration)
                {
                    g.Phase = GolemPhase.Reviving;
                    g.Timer = 0;
                }
                continue;
            }
            if (g.Phase == GolemPhase.Reviving)
            {
                if (++g.Timer >= Golem.ReviveDuration)
                {
                    g.Phase = GolemPhase.Sleeping;
                    g.Timer = 0;
                    g.Hp = Golem.MaxHpValue;
                    g.X = g.HomeX;
                    g.Y = g.HomeY;
                    ClayParticles(boss, manager, g.X, g.Y, 8, 1.25, 26);
                }
                continue;
            }

            if (i != activeIdx || local < 146 || local > 234)
            {
                g.Phase = GolemPhase.Sleeping;
                g.X = g.HomeX;
                g.Y = g.HomeY;
                continue;
            }

            int sub = local - 146; // 0..88
            if (sub < 36)
            {
                g.Phase = GolemPhase.Waking;
                g.Y = g.HomeY - 18.0 * EaseSmooth(sub / 36.0);
            }
            else if (sub <= 52)
            {
                g.Phase = GolemPhase.Slamming;
                double t = (sub - 36) / 16.0;
                g.Y = g.HomeY - 18.0 + 46.0 * Math.Pow(t, 1.6);
                if (sub == 52)
                {
                    g.SlamPulseAge = 0;
                    const int orbs = 5;
                    for (int k = 0; k < orbs; k++)
                    {
                        double angle = Down - g.Side * (0.12 + k * 0.24);
                        BulletEntity orb = Shot(manager, g.X, g.Y, angle, 1.90,
                            BulletKind.Circle, 2.4, NecroGold, 500);
                        orb.TurnRate = -g.Side * 0.0044;
                        orb.TurnFrames = 34;
                    }
                }
            }
            else
            {
                g.Phase = GolemPhase.Sleeping;
                double t = EaseSmooth((sub - 52) / 36.0);
                g.Y = g.HomeY + 28.0 * (1.0 - t);
            }
        }
    }

    private static void ClayParticles(BossEntity boss, BulletManager manager, double x, double y,
        int count, double speed, int lifetime)
    {
        for (int i = 0; i < count; i++)
            Shot(manager, x, y, i * Math.Tau / count + boss.Random.Uniform(-.35, .35),
                boss.Random.Uniform(.55, speed), BulletKind.Circle, 1.8, Roll(boss, 2) == 0 ? Clay : Melee,
                lifetime - 8 + Roll(boss, 9)).Harmless = true;
    }

    private const double DarknessSpeed = (2 * H / 3) / BridgeDuration;
    private const double ChannelSpeed = 2 * DarknessSpeed;
    private const double ChannelHeight = ChannelSpeed * BridgeDuration + 60;
    private const double ChannelAmplitude = ChannelHeight / 12;
    private const double CorridorHalfWidth = 52;
    private static readonly BulletColor[] BridgeColors = [new(150, 205, 255), new(180, 150, 255), new(110, 230, 220)];

    public static void BridgeBetweenWorlds(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        if (timer >= BridgeDuration)
        {
            boss.ForceEndLastSpell();
            return;
        }

        State state = boss.Stage4Pattern ??= new State();
        bool firstFrame = state.DarknessFront == null;
        if (timer == 32)
            boss.CueGesture(.9, special: true);
        state.DarknessFront = H - DarknessSpeed * timer;
        boss.MoveTo(W / 2 + Math.Sin(timer * .006) * 18, 96 + Math.Sin(timer * .012) * 7);

        double dx = boss.TargetX - boss.X, dy = boss.TargetY - boss.Y;
        if (timer >= 45 && dx * dx + dy * dy <= 36)
        {
            if (timer % 12 == 0)
                for (int i = 0; i < 4; i++)
                    Shot(manager, boss.X, boss.Y, timer * .0105 + i * Down, 1.65, BulletKind.Circle, 2.5,
                        BridgeColors[(timer / 4 + i) % BridgeColors.Length], 720).TurnRate = .0038;
            if (timer % 18 == 0)
                for (int i = 0; i < 3; i++)
                    Shot(manager, boss.X, boss.Y, -timer * .0075 + i * Math.Tau / 3 + Math.PI / 3,
                        1.45, BulletKind.Circle, 2.3, new(235, 235, 255), 680).TurnRate = -.0034;
        }

        if (firstFrame)
            SpawnBridge(manager);
    }

    private static double BridgeX(int vertex) => W / 2 + (vertex % 2 == 0 ? -ChannelAmplitude : ChannelAmplitude);

    private static void SpawnBridge(BulletManager manager)
    {
        double baseY = H + ChannelHeight;
        const double dy = ChannelHeight / 6;
        double dx = ChannelAmplitude * 2;
        int steps = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) / 9);
        for (int side = -1; side <= 1; side += 2)
            for (int segment = 0; segment < 6; segment++)
                for (int i = 0; i <= steps; i++)
                {
                    double t = (double)i / steps;
                    double x = BridgeX(segment) * (1 - t) + BridgeX(segment + 1) * t + side * CorridorHalfWidth;
                    BridgeNode(manager, x, baseY - dy * (segment + t), 2.8, new(190, 160, 255));
                }

        for (double y = H; y <= baseY + 1; y += 14)
        {
            double local = Math.Clamp((baseY - y) / dy, 0, 6);
            int segment = Math.Min(5, (int)local);
            double t = local - segment;
            double center = BridgeX(segment) * (1 - t) + BridgeX(segment + 1) * t;
            for (double x = 14; x < center - CorridorHalfWidth - 6; x += 14)
                BridgeNode(manager, x, y, 5, new(105, 70, 160));
            for (double x = center + CorridorHalfWidth + 6; x < W - 14; x += 14)
                BridgeNode(manager, x, y, 5, new(105, 70, 160));
        }
    }

    private static void BridgeNode(BulletManager manager, double x, double y, double radius, BulletColor color)
    {
        BulletEntity bullet = Shot(manager, x, y, -Down, ChannelSpeed, BulletKind.Circle, radius, color, BridgeDuration + 60);
        bullet.IgnoreOffscreen = true;
    }
}
