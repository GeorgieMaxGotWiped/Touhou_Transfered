using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 一面关底 Boss「Arachne」的三张真符卡，基于源版 src/entities/boss.py。
///   丝符「Soul String」      —— 织网 → 成网激活判定 → 收网，循环
///   蛛符「Tarantula's Tornado」—— 双股反向刀弹涡流 + 织网飞针（急停后爆散）
///   魂符「Dark Queen's Soul」  —— 逐颗成型再依次飞出的扇形弹 + 魂飞魄散大玉环
///
/// 三张都有跨帧状态（点列 / 丝线句柄 / 扇形弹分组），源版把它们挂在 `boss.__dict__`
/// 上；这里改成**符卡实例自己的字段**（每张符卡持有自己的状态对象），
/// 这样状态随符卡走，重开一局不会串味，也不必给 Boss 加一堆字符串键的字典。
/// </summary>
public static class Stage1BossSpells
{
    // ---- 丝符「Soul String」常量 ----
    private const int SoulCycle = 240;          // 每轮「织网 → 成网 → 收网」总帧数
    private const int SoulArmAt = 160;          // 蛛网绘制完成并激活判定的帧
    private const int SoulClearAt = 215;        // 蛛网开始消散的帧
    private const int SoulSpokes = 16;          // 辐条数量
    private const int SoulWebRadius = 400;      // 辐条最远半径（延伸到屏幕外）
    private const int SoulStrandStep = 20;      // 丝线段间距（略重叠形成连续线）
    private const double SoulStrandRadius = 3.0;

    private static readonly int[] SoulRings = { 80, 140, 200, 260, 320, 380 };

    // ---- 魂符「Dark Queen's Soul」常量 ----
    private const int DqFanPeriod = 180;
    private const int DqFanCount = 11;
    private const double DqFanStep = 0.14;
    private const double DqFanRadius = 44;
    private const int DqFanFormInterval = 3;
    private const int DqFanLaunchInterval = 1;
    private const double DqFanSpeed = 3.0;
    private const int DqFanLifetime = 420;
    private const int DqRingCount = 24;
    private const double DqRingRadius = 48;

    private static readonly BulletColor SoulStrandColor = new(150, 96, 210);
    private static readonly BulletColor Orange = new(255, 160, 48);
    private static readonly BulletColor Purple = new(192, 64, 255);
    private static readonly BulletColor DeepPurple = new(150, 60, 230);
    private static readonly BulletColor Teal = new(0, 200, 180);
    private static readonly BulletColor Pink = new(255, 96, 160);
    private static readonly BulletColor Green = new(48, 255, 128);
    private static readonly BulletColor Yellow = new(255, 255, 48);
    private static readonly BulletColor White = new(255, 255, 255);
    private static readonly BulletColor Cyan = new(64, 224, 240);

    private const double Tau = Math.PI * 2.0;
    private const double Down = Math.PI / 2.0;
    private const double GoldenPhase = 0.6180339887498949;
    private static readonly (double X, double Y)[] NonSpellAnchors =
    {
        (288.0, 102.0), (206.0, 114.0), (370.0, 110.0), (234.0, 118.0), (344.0, 106.0),
    };

    private static readonly double[] SlideAnchors = { 128.0, 448.0, 176.0, 400.0, 224.0, 352.0 };

    // ======================================================================
    // 一面关底 Boss：Arachne 一非 / 二非 / 三非（原创蜘蛛女王主题设计）
    // ======================================================================

    /// <summary>
    /// 一非（位于丝符「Soul String」之前）：「径向结丝」（原创主题）。
    /// 主轴分 3 拍展开 6 条径向多速同角丝线（Rice 串成直丝）；副轴换位时双侧轻弯收网毒珠（Circle）。
    /// </summary>
    public static void NonSpellArachne1(BossEntity boss, BulletManager manager, int timer,
                                        double playerX, double playerY)
    {
        const int cycle = 124;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 1.75;
        if (timer == 1)
            boss.MoveTo(NonSpellAnchors[0].X, NonSpellAnchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.55);

        // 主轴：6 条径向多速直丝链（Rice）
        if (local is 8 or 24 or 40)
        {
            int step = (local - 8) / 16;
            const int spokes = 6;
            double sway = Math.Sin(wave * GoldenPhase * Tau) * 0.16 + (step - 1) * 0.07;
            BulletColor col = step % 2 == 0 ? Purple : Cyan;

            double[] initialSpeeds = { 3.15, 2.80, 2.45 };
            double[] floorSpeeds = { 1.50, 1.85, 2.25 };
            for (int s = 0; s < spokes; s++)
            {
                double spokeAngle = Down + (-0.85 + 1.70 * s / (spokes - 1)) + sway;
                for (int k = 0; k < initialSpeeds.Length; k++)
                {
                    BulletEntity silk = BulletEntity.CreateAngle(
                        boss.X, boss.Y, spokeAngle, initialSpeeds[k], BulletKind.Rice, 2.3, col, lifetime: 540);
                    silk.Brake = 0.028;
                    silk.BrakeFloor = floorSpeeds[k];
                    manager.AddEnemyBullet(silk);
                }
            }
        }

        // 副轴：换位拍双侧向中场轻弯收网毒珠（Circle / g02_00）
        if (local == 72)
        {
            double sway = Math.Sin(wave * 1.3) * 0.08;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 3; k++)
                {
                    BulletEntity bead = BulletEntity.CreateAngle(
                        boss.X + side * 22.0, boss.Y + 8.0,
                        Down + side * (0.22 + k * 0.24) + sway, 1.15,
                        BulletKind.Circle, 2.4, Green, lifetime: 520);
                    bead.SlotOverride = "g02_00";
                    bead.Accel = 0.018;
                    bead.MaxSpeed = 2.35;
                    bead.TurnRate = -side * 0.0045;
                    bead.TurnFrames = 32;
                    manager.AddEnemyBullet(bead);
                }
            }
            var next = NonSpellAnchors[(wave + 1) % NonSpellAnchors.Length];
            boss.MoveTo(next.X, next.Y);
        }
    }

    /// <summary>
    /// 二非（位于蛛符「Tarantula's Tornado」之前）：「双螯咬合」（原创主题）。
    /// 主轴 5 拍自左右下方大螯外展并向内弯曲合拢咬合（Scale）；副轴换位拍垂落慢速翠绿露珠。
    /// </summary>
    public static void NonSpellArachne2(BossEntity boss, BulletManager manager, int timer,
                                        double playerX, double playerY)
    {
        const int cycle = 108;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 1.80;
        if (timer == 1)
            boss.MoveTo(NonSpellAnchors[0].X, NonSpellAnchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.60);

        // 主轴：双螯五连外展内扣弧爪（Scale）
        if (local is 8 or 16 or 24 or 32 or 40)
        {
            int step = (local - 8) / 8;
            double sway = Math.Sin(wave * 1.37) * 0.09;
            for (int side = -1; side <= 1; side += 2)
            {
                double fx = boss.X + side * 34.0;
                double fy = boss.Y + 14.0;
                BulletColor col = side < 0 ? Purple : Cyan;

                for (int k = 0; k < 3; k++)
                {
                    double angle = Down + side * (0.36 + step * 0.06 + (k - 1) * 0.14) + sway;
                    double speed = 1.15 + k * 0.16;
                    BulletEntity fang = BulletEntity.CreateAngle(
                        fx, fy, angle, speed, BulletKind.Scale, 2.4, col, lifetime: 500);
                    fang.Accel = 0.024;
                    fang.MaxSpeed = 2.15 + k * 0.25;
                    fang.TurnRate = -side * (0.011 + step * 0.0012);
                    fang.TurnFrames = 36;
                    manager.AddEnemyBullet(fang);
                }
            }
        }

        // 副轴：换位拍宽幅垂撒 11 粒慢速翠绿露珠（Circle / g02_00），黄金角相移覆盖边角
        if (local == 64)
        {
            double sway = ((wave * GoldenPhase) % 1.0 - 0.5) * 0.22;
            for (int k = 0; k < 11; k++)
            {
                double angle = Down + (k - 5) * 0.16 + sway;
                BulletEntity dew = BulletEntity.CreateAngle(
                    boss.X, boss.Y + 6.0, angle, 2.55, BulletKind.Circle, 2.4, Green, lifetime: 540);
                dew.SlotOverride = "g02_00";
                dew.Brake = 0.022;
                dew.BrakeFloor = 1.38;
                manager.AddEnemyBullet(dew);
            }
            var next = NonSpellAnchors[(wave + 1) % NonSpellAnchors.Length];
            boss.MoveTo(next.X, next.Y);
        }
    }

    /// <summary>
    /// 三非（位于魂符「Dark Queen's Soul」之前）：「滑行尾迹拉丝」（原创主题）。
    /// Arachne 大幅横滑并在身位轨迹上留下滞留银白丝珠，蓄势后顺次亮色抽射出斜丝幕；副轴停步慢速大玉。
    /// </summary>
    public static void NonSpellArachne3(BossEntity boss, BulletManager manager, int timer,
                                        double playerX, double playerY)
    {
        const int cycle = 116;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 3.2;
        if (timer == 1)
            boss.MoveTo(SlideAnchors[0], 108.0);
        if (local == 0)
        {
            boss.CueGesture(0.75, special: true);
            boss.MoveTo(SlideAnchors[(wave + 1) % SlideAnchors.Length], 108.0);
        }

        // 主轴：横滑过程在轨迹上留下银白滞留丝珠，逐拍亮色并斜向加速抽射（Rice）
        if (local >= 4 && local <= 46 && (local - 4) % 6 == 0)
        {
            int step = (local - 4) / 6;
            int holdEnd = 28 + step * 2;
            double waveSway = Math.Sin(wave * 1.35) * 0.14;

            for (int p = 0; p < 2; p++)
            {
                double dir = p == 0 ? -1.0 : 1.0;
                double launchAngle = Down + dir * 0.32 + (step - 3.5) * 0.13 + waveSway;
                BulletColor armedCol = (step + p) % 2 == 0 ? Purple : Cyan;

                BulletEntity silk = BulletEntity.CreateAngle(
                    boss.X + dir * 8.0, boss.Y + 4.0, Down + dir * 0.24, 0.35,
                    BulletKind.Rice, 2.3, White, lifetime: 540);
                silk.SlotOverride = "g04_00";
                silk.Brake = 0.025;
                silk.BrakeFloor = 0.0;
                silk.OnUpdate = (b, _, _, _) =>
                {
                    if (b.CancelTimer > 0 || !b.Alive)
                        return;
                    if (b.Age == holdEnd - 10)
                    {
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Brake = 0.0;
                        b.Angle = launchAngle;
                        b.SlotOverride = null;
                        b.Color = armedCol;
                    }
                    else if (b.Age == holdEnd)
                    {
                        b.SetVelocity(launchAngle, 0.55);
                        b.Accel = 0.032;
                        b.MaxSpeed = 2.45;
                        b.BaseSpeed = 2.45;
                        b.AuraSlowed = false;
                        b.OnUpdate = null;
                    }
                };
                manager.AddEnemyBullet(silk);
            }
        }

        // 副轴：滑行到位停步后释放 3 粒慢速紫大玉（Big / big24）
        if (local == 58)
        {
            double sway = Math.Sin(wave * 1.15) * 0.10;
            for (int k = 0; k < 3; k++)
            {
                BulletEntity orb = BulletEntity.CreateAngle(
                    boss.X, boss.Y + 6.0, Down + (k - 1) * 0.44 + sway, 2.65,
                    BulletKind.Big, 4.4, Purple, lifetime: 540);
                orb.SlotOverride = "big24";
                orb.Brake = 0.026;
                orb.BrakeFloor = 1.35;
                manager.AddEnemyBullet(orb);
            }
        }
    }

    // ======================================================================
    // 丝符「Soul String」
    // ======================================================================

    /// <summary>丝符「Soul String」的状态与弹幕函数（一张符卡一个实例）。</summary>
    public sealed class SoulString
    {
        private readonly List<(double X, double Y, double Angle)> _points = new();
        private readonly List<BulletEntity> _strands = new();

        public void Tick(BossEntity boss, BulletManager manager, int timer,
                         double dt, double playerX, double playerY)
        {
            if (timer == 1)
            {
                _points.Clear();
                _strands.Clear();
            }

            int t = timer % SoulCycle;
            int cycle = timer / SoulCycle;
            if (t == SoulArmAt - 25)
                boss.CueGesture(.85, special: true);

            // --- 织网期：逐点结出蛛网（全程无判定）---
            if (t == 1)
            {
                double destX = boss.Random.Uniform(150.0, BossEntity.AreaWidth - 150.0);
                boss.MoveTo(destX, boss.Y);
                double cx = BossEntity.AreaWidth / 2.0;
                double cy = BulletManager.AreaHeight / 2.0;
                double rot = (cycle % 2) * 0.28 + boss.Random.Uniform(-0.08, 0.08);
                _points.Clear();
                _points.AddRange(BuildWeb(cx, cy, rot));
                _strands.Clear();
            }

            if (t < SoulArmAt)
            {
                for (int i = 0; i < 6 && _points.Count > 0; i++)
                {
                    (double px, double py, double angle) = _points[0];
                    _points.RemoveAt(0);
                    _strands.Add(SpawnStrand(manager, px, py, angle));
                }
            }

            // --- 成网：整张网激活判定（判定与视觉同时放大 1.25）---
            if (t == SoulArmAt)
            {
                foreach (BulletEntity b in _strands)
                {
                    b.Harmless = false;
                    b.Color = Green;
                    b.Radius *= 1.25;
                    b.CollisionRadius = BulletEntity.HitboxRadius(b.Kind, b.Radius) * 1.25;
                }
            }

            // --- 收网：蛛网消散，准备下一轮 ---
            if (t == SoulClearAt)
            {
                foreach (BulletEntity b in _strands)
                    b.StartCancel();
                _strands.Clear();
            }

            // --- 自机狙（少量，不密集）---
            if (t is 80 or 175 or 195)
            {
                manager.AddEnemyBullet(BulletEntity.CreateAimed(
                    boss.X, boss.Y, playerX, playerY, 2.8, BulletKind.Rice, 2.5, Orange));
            }

            // --- 散的干扰弹幕：随机位置的小扇散弹 ---
            if (t % 30 == 15)
            {
                double sx = boss.Random.Uniform(60.0, BossEntity.AreaWidth - 60.0);
                double sy = boss.Random.Uniform(40.0, 360.0);
                double baseAngle = boss.Random.Uniform(0.0, Math.PI * 2.0);
                double pick = boss.Random.Uniform(0.0, 1.0);
                BulletColor color = pick < 1.0 / 3.0 ? Orange : (pick < 2.0 / 3.0 ? Pink : White);

                for (int i = 0; i < 4; i++)
                {
                    double angle = baseAngle + (i - 1.5) * 0.24;
                    BulletKind kind = i % 2 == 0 ? BulletKind.Circle : BulletKind.Knife;
                    double speed = boss.Random.Uniform(1.5, 2.2);
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        sx, sy, angle, speed, kind, 2.5, color));
                }
            }
        }

        /// <summary>
        /// 生成一张铺满屏幕并延伸到屏幕外的蛛网：辐条（径向）+ 环形层（切向），
        /// 与源版 `_build_soul_string_web` 同序（先辐条后环，点的顺序影响织网观感）。
        /// </summary>
        private static List<(double X, double Y, double Angle)> BuildWeb(double cx, double cy, double rot)
        {
            var points = new List<(double, double, double)>(1024);

            for (int i = 0; i < SoulSpokes; i++)
            {
                double angle = i * Math.PI * 2.0 / SoulSpokes + rot;
                for (int r = 40; r <= SoulWebRadius; r += SoulStrandStep)
                    points.Add((cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r, angle));
            }

            foreach (int ringR in SoulRings)
            {
                int count = Math.Max(12, (int)(2 * Math.PI * ringR / SoulStrandStep));
                for (int i = 0; i < count; i++)
                {
                    double angle = i * Math.PI * 2.0 / count + rot * 0.5;
                    points.Add((cx + Math.Cos(angle) * ringR, cy + Math.Sin(angle) * ringR,
                                angle + Math.PI / 2.0));
                }
            }

            return points;
        }

        /// <summary>结出一根蛛丝线段：从略内侧滑出并停稳在目标位置；绘制期间无判定。</summary>
        private static BulletEntity SpawnStrand(BulletManager manager, double px, double py, double angle)
        {
            const double brake = 0.10;
            const double slide = 3.0;
            double v = Math.Sqrt(2 * brake * slide);
            double sx = px - Math.Cos(angle) * slide;
            double sy = py - Math.Sin(angle) * slide;

            BulletEntity b = BulletEntity.CreateAngle(sx, sy, angle, v, BulletKind.Rice,
                                                      SoulStrandRadius, SoulStrandColor, 600);
            b.Brake = brake;
            b.Angle = angle;
            b.Harmless = true;
            manager.AddEnemyBullet(b);
            return b;
        }
    }

    // ======================================================================
    // 蛛符「Tarantula's Tornado」
    // ======================================================================

    /// <summary>蛛符「Tarantula's Tornado」：蛛足旋风 + 织网飞针。</summary>
    public sealed class TarantulaTornado
    {
        public void Tick(BossEntity boss, BulletManager manager, int timer,
                         double dt, double playerX, double playerY)
        {
            // 女王每隔几秒在当前 x 附近小幅左右移动，旋风跟着本体扫场
            if (timer % 240 == 0)
            {
                boss.TargetX = Math.Max(60.0, Math.Min(BossEntity.AreaWidth - 60.0,
                                                       boss.X + boss.Random.Uniform(-90.0, 90.0)));
            }

            // 蛛足旋风：两股方向相反的刀弹涡流绕 Boss 公转外扩，到上限后沿切线甩出
            if (timer % 10 == 0)
            {
                double centerX = boss.X + Math.Sin(timer * 0.012) * 45.0;
                double centerY = boss.Y + Math.Cos(timer * 0.009) * 25.0;

                SpawnArm(manager, boss, centerX, centerY, timer * 0.09, Orange, 0.10);
                SpawnArm(manager, boss, centerX, centerY, Math.PI + timer * 0.07, Purple, -0.075);
            }

            // 织网飞针：箭弹向外飞出后急停，停在「网结点」时朝玩家爆出丝线弹；
            // 每根同时再发一根横向镜像飞针，织成交叉蛛网
            if (timer % 110 == 98)
                boss.CueGesture(.65);
            if (timer % 110 == 0)
            {
                double baseAngle = Math.PI / 2 + Math.Sin(timer * 0.007) * 0.9;
                for (int i = 0; i < 7; i++)
                {
                    double angle = baseAngle + (i - 3) * 0.28;
                    SpawnNeedle(manager, boss, angle, Green);
                    SpawnNeedle(manager, boss, Math.PI - angle, Teal);
                }
            }
        }

        private static void SpawnArm(BulletManager manager, BossEntity boss,
                                     double centerX, double centerY, double armAngle,
                                     BulletColor color, double spin)
        {
            BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, armAngle, 0.0,
                                                      BulletKind.Knife, 2.5, color);
            b.Orbiting = true;
            b.OrbitCenterX = centerX;
            b.OrbitCenterY = centerY;
            b.OrbitRadius = 24;
            b.OrbitAngle = armAngle;
            b.OrbitSpeed = spin;
            b.OrbitGrow = 0.55;
            b.OrbitBreak = 130;
            b.OrbitBreakSpeed = 2.6;
            b.Lifetime = 520;
            manager.AddEnemyBullet(b);
        }

        private static void SpawnNeedle(BulletManager manager, BossEntity boss,
                                        double angle, BulletColor color)
        {
            BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, angle, 3.3,
                                                      BulletKind.Arrow, 3.0, color);
            b.Brake = 0.034;
            b.Split = new SplitSpec
            {
                Timer = 100,
                Aimed = true,
                Count = 5,
                Spread = 0.26,
                Speed = 2.8,
                Kind = BulletKind.Rice,
                Radius = 2.5,
                Color = Yellow,
            };
            manager.AddEnemyBullet(b);
        }
    }

    // ======================================================================
    // 魂符「Dark Queen's Soul」
    // ======================================================================

    /// <summary>魂符「Dark Queen's Soul」：逐颗成型再依次飞出的扇形弹 + 魂飞魄散大玉环。</summary>
    public sealed class DarkQueenSoul
    {
        private sealed class Fan
        {
            public double[] Angles = Array.Empty<double>();
            public int Index;
            public int FormTimer = 1;
            public readonly List<BulletEntity> Bullets = new();
            public int LaunchIndex;
            public int LaunchTimer;
            public int LaunchInterval = DqFanLaunchInterval;
        }

        private readonly List<Fan> _fans = new();

        public void Tick(BossEntity boss, BulletManager manager, int timer,
                         double dt, double playerX, double playerY)
        {
            if (timer == 1)
                _fans.Clear();

            if (timer % DqFanPeriod == 1)
            {
                double baseAngle = Math.Atan2(playerY - boss.Y, playerX - boss.X);
                _fans.Add(MakeFan(baseAngle));
            }

            UpdateFans(boss, manager);

            // 魂飞魄散：沿左右两侧自下而上依次碎裂，下一轮反向。晚一拍的灵魂会穿过上一拍的间隙。
            if (timer % 80 == 68)
                boss.CueGesture(.65);
            if (timer % 80 == 0)
            {
                int sweep = timer / 80 % 2 == 0 ? 1 : -1;
                for (int i = 0; i < DqRingCount; i++)
                {
                    double angle = i * Math.Tau / DqRingCount;
                    BulletEntity b = BulletEntity.CreateAngle(
                        boss.X + Math.Cos(angle) * DqRingRadius,
                        boss.Y + Math.Sin(angle) * DqRingRadius,
                        angle, 2.7, BulletKind.Big, 5.0, DeepPurple);
                    b.Brake = 0.03;
                    b.Split = new SplitSpec
                    {
                        Timer = 90 + (int)Math.Round(9 * (1 + sweep * Math.Sin(angle))),
                        BaseAngle = angle + sweep * 0.28,
                        Count = 5,
                        Spread = 0.23,
                        Speed = 3.55,
                        Kind = BulletKind.Rice,
                        Radius = 2.3,
                        Color = Purple,
                    };
                    manager.AddEnemyBullet(b);
                }
            }

            // 紫色鳞弹飘魂游荡全场（蛇行米弹）
            if (timer % 9 == 0)
            {
                double angle = boss.Random.Uniform(0.0, Math.PI * 2.0);
                double speed = boss.Random.Uniform(1.3, 2.0);
                BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, angle, speed,
                                                          BulletKind.Rice, 2.2, DeepPurple, 320);
                b.SlotOverride = "g01_00";
                b.WobbleAmp = 3.0;
                b.WobbleFreq = 0.18;
                b.WobblePhase = boss.Random.Uniform(0.0, Math.PI * 2.0);
                manager.AddEnemyBullet(b);
            }

            // 环绕大玉：6 颗绕 Boss 公转外扩，到上限后甩出
            if (timer % 120 == 0)
            {
                for (int i = 0; i < 6; i++)
                {
                    double angle = i * Math.PI * 2 / 6 + timer * 0.04;
                    BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, angle, 0.0,
                                                              BulletKind.Big, 5.0, DeepPurple);
                    b.Orbiting = true;
                    b.OrbitCenterX = boss.X;
                    b.OrbitCenterY = boss.Y;
                    b.OrbitRadius = 26;
                    b.OrbitAngle = angle;
                    b.OrbitSpeed = 0.06;
                    b.OrbitGrow = 0.55;
                    b.OrbitBreak = 84;
                    b.OrbitBreakSpeed = 2.7;
                    b.Lifetime = 600;
                    manager.AddEnemyBullet(b);
                }
            }
        }

        /// <summary>登记一面待成型扇形弹：先逐颗出现，全部成型后按 1 帧间隔依次飞出。</summary>
        private static Fan MakeFan(double baseAngle)
        {
            var fan = new Fan
            {
                Angles = new double[DqFanCount],
                FormTimer = 1,
            };

            for (int i = 0; i < DqFanCount; i++)
                fan.Angles[i] = baseAngle + (i - (DqFanCount - 1) / 2.0) * DqFanStep;

            return fan;
        }

        private void UpdateFans(BossEntity boss, BulletManager manager)
        {
            for (int s = _fans.Count - 1; s >= 0; s--)
            {
                Fan fan = _fans[s];

                if (fan.Index < fan.Angles.Length)
                {
                    fan.FormTimer--;
                    if (fan.FormTimer > 0)
                        continue;

                    int idx = fan.Index;
                    double ang = fan.Angles[idx];
                    double x = boss.X + Math.Cos(ang) * DqFanRadius;
                    double y = boss.Y + Math.Sin(ang) * DqFanRadius;
                    BulletColor color = idx % 2 == 0 ? Purple : DeepPurple;

                    BulletEntity ball = BulletEntity.CreateAngle(x, y, ang, 0.0,
                                                                 BulletKind.Rice, 2.4, color, 9000);
                    if (idx % 2 != 0)
                        ball.SlotOverride = "g01_00";

                    ball.Harmless = true;
                    ball.Angle = ang;
                    manager.AddEnemyBullet(ball);

                    fan.Bullets.Add(ball);
                    fan.Index++;
                    fan.FormTimer = DqFanFormInterval;
                    continue;
                }

                if (fan.LaunchIndex < fan.Angles.Length)
                {
                    fan.LaunchTimer--;
                    if (fan.LaunchTimer > 0)
                        continue;

                    int idx = fan.LaunchIndex;
                    BulletEntity ball = fan.Bullets[idx];
                    if (ball.Alive && ball.CancelTimer == 0)
                    {
                        double ang = fan.Angles[idx];
                        ball.Harmless = false;
                        ball.Vx = Math.Cos(ang) * DqFanSpeed;
                        ball.Vy = Math.Sin(ang) * DqFanSpeed;
                        ball.Angle = ang;
                        ball.Lifetime = ball.Age + DqFanLifetime;
                    }

                    fan.LaunchIndex++;
                    fan.LaunchTimer = fan.LaunchInterval;
                    continue;
                }

                _fans.RemoveAt(s);
            }
        }
    }
}
