using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage5Spells
{
    private static readonly BulletColor IrisCrimson = new(238, 48, 58);
    private static readonly BulletColor IrisEmerald = new(48, 224, 96);
    private static readonly BulletColor IrisAmber = new(248, 176, 42);
    private static readonly BulletColor IrisCyan = new(46, 224, 240);
    private static readonly BulletColor IrisBone = new(242, 240, 236);
    private static readonly BulletColor IrisViolet = new(196, 62, 242);

    private const double IrisRadius = 112.0;
    private const double IrisExitRadius = 116.0;
    private const double PupilRadius = 38.0;
    private const double EyeRx = 124.0;
    private const double EyeRy = 104.0;
    private const double CanopyY = 86.0;

    private static readonly (double X, double Y)[] IrisAnchors =
    {
        (Center, 432.0),
        (182.0, 392.0),
        (394.0, 416.0),
        (206.0, 452.0),
        (370.0, 382.0),
    };

    public readonly record struct IrisGlint(double X, double Y, double Progress, BulletColor Color);

    /// <summary>
    /// 仅保留极简环境辅助信息（血穹裂隙、注视连线、折射微光），巨瞳本体完全由真实弹幕拼成，不用矢量线绘制眼睛。
    /// </summary>
    public sealed class AbyssalIrisVisual
    {
        public double CanopyY;
        public double BossX;
        public double BossY;
        public double EyeX;
        public double EyeY;
        public double Radius;
        public double Openness;
        public readonly List<IrisGlint> Glints = new();
    }

    internal enum LensStage
    {
        PreLens,
        InLens,
        PostLens,
    }

    internal sealed class LensBullet
    {
        public required BulletEntity Bullet;
        public LensStage Stage;
        public double BaseSpeed;
    }

    internal sealed class EyelidSlot
    {
        public required BulletEntity Bullet;
        public int Lid; // -1 = 上眼睑, +1 = 下眼睑
        public double U; // 0..1 沿眼睑弧线参数
    }

    internal sealed class AbyssalIrisState
    {
        public readonly AbyssalIrisVisual Visual = new();
        public readonly List<LensBullet> Tracked = new();
        public readonly List<(double X, double Y, int Age, BulletColor Color)> Glints = new();

        // ---- 全部由弹幕拼成的巨瞳结构件 ----
        public BulletEntity? PupilOrb;
        public readonly List<BulletEntity> IrisRing = new();
        public readonly List<BulletEntity> CornerOrbs = new();
        public readonly List<EyelidSlot> EyelidBullets = new();
        public readonly List<BulletEntity> ClosedSlit = new();

        public int WaveIndex;
        public int WaveStart = 1;
        public int RainBeat;
        public bool Phase2;
        public bool WavePhase2;
        public double AnchorX = Center;
        public double AnchorY = 432.0;
        public double EyeX = Center;
        public double EyeY = 432.0;
        public double GlideStartX = Center;
        public double GlideStartY = 432.0;
        public double Openness = 0.15;
        public double Tilt;
        public double BlinkWarning;

        public void ClearConstructBullets()
        {
            if (PupilOrb != null)
            {
                PupilOrb.Alive = false;
                PupilOrb = null;
            }
            foreach (BulletEntity b in IrisRing)
                b.Alive = false;
            IrisRing.Clear();
            foreach (BulletEntity b in CornerOrbs)
                b.Alive = false;
            CornerOrbs.Clear();
            foreach (EyelidSlot slot in EyelidBullets)
                slot.Bullet.Alive = false;
            EyelidBullets.Clear();
            foreach (BulletEntity b in ClosedSlit)
                b.Alive = false;
            ClosedSlit.Clear();
        }
    }

    public static AbyssalIrisVisual? AbyssalIrisFx(BossEntity boss) =>
        boss.Stage5Pattern is AbyssalIrisState s ? s.Visual : null;

    /// <summary>
    /// 5面道中（Boss Rush 开场）The Watcher 符卡：瞳界「Abyssal Iris」。
    /// 巨型深渊之瞳完全由真实弹幕拼成（中央 big_orb 黑瞳、12 枚环玉旋转虹膜、20/24 枚血红→骨白苦无上下眼睑与 9 枚米弹闭合滑行缝）：
    /// 1) 血穹雕琢波幕 + 两翼斜穿瞳域的弯曲棱镜鳞带与墙反星弹；
    /// 2) 虹膜子弹时间折射 + 黑瞳避风港绕流 + 54 帧收瞳蓄积（苦无眼睑转骨白并向内旋刃预警）；
    /// 3) Blink Snap 瞬间上下眼睑苦无本体直接脱离并向赤道咬合，眼内蓄留弹转化为霜青泪弹迸发。
    /// 全原色图集变体、无染色、无自机狙扇形或均匀圆环，且严格遵守 Bomb 消弹安全。
    /// </summary>
    public static void WatcherAbyssalIris(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        if (boss.Stage5Pattern is not AbyssalIrisState state)
            boss.Stage5Pattern = state = new AbyssalIrisState();

        if (timer == 1)
        {
            state.ClearConstructBullets();
            state.WaveIndex = 0;
            state.WaveStart = 1;
            state.RainBeat = 0;
            state.Phase2 = false;
            state.WavePhase2 = false;
            (state.AnchorX, state.AnchorY) = IrisAnchors[0];
            state.EyeX = state.AnchorX;
            state.EyeY = state.AnchorY;
            state.GlideStartX = state.AnchorX;
            state.GlideStartY = state.AnchorY;
            state.Openness = 0.15;
            state.Tilt = 0.0;
            state.BlinkWarning = 0.0;
            state.Tracked.Clear();
            state.Glints.Clear();
            SpawnOpenEyeConstruct(bullets, state);
        }

        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double spellProgress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (spellProgress >= 0.5 || state.WaveIndex >= 2)
            state.Phase2 = true;

        const int cycle = 240;
        const int blinkFrame = 202;
        const int warnStart = blinkFrame - 54;

        int local = timer - state.WaveStart;
        if (local >= cycle)
        {
            state.WaveIndex++;
            state.WaveStart = timer;
            state.WavePhase2 = state.Phase2;
            (state.AnchorX, state.AnchorY) = IrisAnchors[state.WaveIndex % IrisAnchors.Length];
            state.EyeX = state.AnchorX;
            state.EyeY = state.AnchorY;
            local = 0;
            ClearClosedSlit(state);
            SpawnOpenEyeConstruct(bullets, state);
        }

        // Boss 在上方稳步游弋，统御巨瞳与血穹，不发射无关本体副轴散弹
        boss.TargetX = Center + Math.Sin(timer * 0.014) * 52.0;
        boss.TargetY = 114.0 + Math.Cos(timer * 0.020) * 6.0;

        // 二段起巨瞳随轮次交替倾斜 ±0.32 rad
        double targetTilt = state.WavePhase2 ? (state.WaveIndex % 2 == 0 ? 1.0 : -1.0) * 0.32 : 0.0;
        state.Tilt += (targetTilt - state.Tilt) * 0.12;

        // ---- 1. 巨瞳开合与漂移状态机 ----
        (double nextX, double nextY) = IrisAnchors[(state.WaveIndex + 1) % IrisAnchors.Length];

        if (local < warnStart)
        {
            state.Openness = local <= 18 ? 0.15 + 0.85 * (local / 18.0) : 1.0;
            state.BlinkWarning = 0.0;

            double goalX = Math.Clamp(px, state.AnchorX - 46.0, state.AnchorX + 46.0);
            double goalY = Math.Clamp(py, state.AnchorY - 46.0, state.AnchorY + 46.0);
            goalX = Math.Clamp(goalX, 142.0, W - 142.0);
            goalY = Math.Clamp(goalY, 330.0, 490.0);

            double dx = goalX - state.EyeX;
            double dy = goalY - state.EyeY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist > 0.001)
            {
                double step = Math.Min(0.90, dist);
                state.EyeX += dx / dist * step;
                state.EyeY += dy / dist * step;
            }
            UpdateOpenEyeConstruct(state, timer, px, py);
        }
        else if (local < blinkFrame)
        {
            if (local == warnStart)
                boss.CueGesture(.85);
            // 先停下追踪再旋刃，玩家能在咬合前看清两排眼睑的夹角。
            double warnT = (local - warnStart) / (double)(blinkFrame - warnStart);
            state.Openness = 1.0 - 0.86 * warnT;
            state.BlinkWarning = warnT;
            UpdateOpenEyeConstruct(state, timer, px, py);
        }
        else if (local == blinkFrame)
        {
            state.Openness = 0.0;
            state.BlinkWarning = 1.0;
            state.GlideStartX = state.EyeX;
            state.GlideStartY = state.EyeY;
            ExecuteBlinkSnap(bullets, state);
            SpawnClosedSlit(bullets, state);
            UpdateClosedSlit(state);
        }
        else
        {
            state.Openness = 0.08;
            state.BlinkWarning = 0.0;
            double glideT = (local - blinkFrame) / (double)(cycle - blinkFrame);
            double smooth = glideT * glideT * (3.0 - 2.0 * glideT);
            state.EyeX = state.GlideStartX + (nextX - state.GlideStartX) * smooth;
            state.EyeY = state.GlideStartY + (nextY - state.GlideStartY) * smooth;
            UpdateClosedSlit(state);
        }

        // ---- 2. 上方血穹雕琢波幕（相位补偿：密集波幕在巨瞳大张时精确抵达瞳域；预警闭眼窗口切疏）----
        bool denseWindow = (local + 96) % cycle < warnStart;
        if (denseWindow)
        {
            if (local % 12 == 0)
                FireCanopyBloodRain(bullets, state, dense: true);
        }
        else if (local % 24 == 0)
        {
            FireCanopyBloodRain(bullets, state, dense: false);
        }

        // ---- 3. 两翼斜穿巨瞳的棱镜弯曲鳞带与墙反星弹（全部纳入光学折射追踪）----
        if (local is 14 or 44 or 74 or 104 || (local == 134 && state.WavePhase2))
            FirePrismWingStreams(bullets, state, beatIndex: (local - 14) / 30);

        // ---- 4. 实时虹膜折射场、收瞳蓄积与瞳孔绕流 ----
        UpdateIrisRefraction(state, local, warnStart, blinkFrame);
        RebuildAbyssalIrisVisuals(boss, state);
    }

    // ==================================================================
    // 弹幕拼合巨瞳构造：中央 big_orb 黑瞳 + 12 枚环玉虹膜 + 20/24 枚苦无眼睑
    // ==================================================================

    private static BulletEntity SpawnConstructBullet(BulletManager bullets, double x, double y,
                                                     BulletKind kind, double radius, BulletColor color,
                                                     string? slotOverride = null)
    {
        BulletEntity b = BulletEntity.CreateAngle(x, y, Down, 0.0, kind, radius, color, lifetime: 9999);
        b.Harmless = true;
        b.IgnoreOffscreen = true;
        if (slotOverride != null)
            b.SlotOverride = slotOverride;
        bullets.AddEnemyBullet(b);
        return b;
    }

    private static void SpawnOpenEyeConstruct(BulletManager bullets, AbyssalIrisState state)
    {
        // 清掉可能残留的旧张眼结构件
        if (state.PupilOrb != null)
            state.PupilOrb.Alive = false;
        foreach (BulletEntity b in state.IrisRing)
            b.Alive = false;
        state.IrisRing.Clear();
        foreach (BulletEntity b in state.CornerOrbs)
            b.Alive = false;
        state.CornerOrbs.Clear();
        foreach (EyelidSlot slot in state.EyelidBullets)
            slot.Bullet.Alive = false;
        state.EyelidBullets.Clear();

        // 1) 中央 96px 黑心翠晕大玉（big_orb2）构成瞳孔与内虹膜核心
        state.PupilOrb = SpawnConstructBullet(bullets, state.EyeX, state.EyeY,
            BulletKind.BigOrb, 16.0, IrisEmerald);

        // 2) 12 枚旋转翠绿环玉构成虹膜环
        const int irisCount = 12;
        for (int i = 0; i < irisCount; i++)
        {
            state.IrisRing.Add(SpawnConstructBullet(bullets, state.EyeX, state.EyeY,
                BulletKind.Circle, 2.8, IrisEmerald, slotOverride: "g02_00"));
        }

        // 3) 左右尖眼角各 1 枚血红环玉锚点
        for (int i = 0; i < 2; i++)
        {
            state.CornerOrbs.Add(SpawnConstructBullet(bullets, state.EyeX, state.EyeY,
                BulletKind.Circle, 2.8, IrisCrimson, slotOverride: "g02_00"));
        }

        // 4) 偶数对眼睑在瞳轴两侧对称排开，收瞳时转骨白并向内旋刃。
        int pairs = state.WavePhase2 ? 12 : 10;
        for (int i = 0; i < pairs; i++)
        {
            double u = (i + 0.5) / pairs;
            for (int lid = -1; lid <= 1; lid += 2)
            {
                BulletEntity kunai = SpawnConstructBullet(bullets, state.EyeX, state.EyeY,
                    BulletKind.Knife, 2.4, IrisCrimson);
                state.EyelidBullets.Add(new EyelidSlot
                {
                    Bullet = kunai,
                    Lid = lid,
                    U = u,
                });
            }
        }
    }

    private static void UpdateOpenEyeConstruct(AbyssalIrisState state, int timer, double px, double py)
    {
        double cosT = Math.Cos(state.Tilt);
        double sinT = Math.Sin(state.Tilt);
        double open = state.Openness;
        double warn = state.BlinkWarning;

        (double X, double Y) ToWorld(double lx, double ly) =>
            (state.EyeX + lx * cosT - ly * sinT, state.EyeY + lx * sinT + ly * cosT);

        // 1) 中央黑瞳大玉：随自机方向轻微注视偏移；收瞳预警时切为血红黑瞳 big_orb0
        if (state.PupilOrb is { Alive: true } pupil)
        {
            double look = Math.Atan2(py - state.EyeY, px - state.EyeX) - state.Tilt;
            double shift = 9.0 * Math.Max(0.2, open);
            (pupil.X, pupil.Y) = ToWorld(Math.Cos(look) * shift, Math.Sin(look) * shift * open);
            pupil.Color = warn > 0.15 ? IrisCrimson : IrisEmerald;
            pupil.Age = 0;
        }

        // 2) 12 枚旋转虹膜环玉：随 Openness 压扁收拢，预警时翠绿 → 琥珀 → 血红
        double spin = timer * 0.030;
        BulletColor irisCol = warn < 0.01 ? IrisEmerald : (warn < 0.50 ? IrisAmber : IrisCrimson);
        double irisRx = 72.0;
        double irisRy = Math.Max(8.0, 72.0 * open);
        int irisCount = state.IrisRing.Count;
        for (int i = 0; i < irisCount; i++)
        {
            BulletEntity orb = state.IrisRing[i];
            if (!orb.Alive)
                continue;
            double a = spin + i * Math.Tau / irisCount;
            (orb.X, orb.Y) = ToWorld(Math.Cos(a) * irisRx, Math.Sin(a) * irisRy);
            orb.Color = irisCol;
            orb.Age = 0;
        }

        // 3) 左右眼角锚点环玉
        if (state.CornerOrbs.Count == 2)
        {
            BulletEntity leftCorner = state.CornerOrbs[0];
            BulletEntity rightCorner = state.CornerOrbs[1];
            if (leftCorner.Alive)
            {
                (leftCorner.X, leftCorner.Y) = ToWorld(-EyeRx, 0.0);
                leftCorner.Color = warn > 0.4 ? IrisBone : IrisCrimson;
                leftCorner.Age = 0;
            }
            if (rightCorner.Alive)
            {
                (rightCorner.X, rightCorner.Y) = ToWorld(EyeRx, 0.0);
                rightCorner.Color = warn > 0.4 ? IrisBone : IrisCrimson;
                rightCorner.Age = 0;
            }
        }

        // 4) 上下苦无眼睑：张眼时贴合杏仁切线排成血红眼眶；预警期微收至 ry=68、转为骨白并旋刃指向赤道！
        double lidRy = warn > 0.0
            ? EyeRy - 36.0 * warn   // 从 104 收至 68，保留咬合飞行行程，绝不贴脸刷弹
            : EyeRy * open;
        double pivotT = warn * warn * (3.0 - 2.0 * warn); // smoothstep 旋刃

        foreach (EyelidSlot slot in state.EyelidBullets)
        {
            BulletEntity b = slot.Bullet;
            if (!b.Alive)
                continue;

            double u = slot.U;
            double lx = -EyeRx + 2.0 * EyeRx * u;
            double ly = slot.Lid * Math.Sin(u * Math.PI) * lidRy;
            (b.X, b.Y) = ToWorld(lx, ly);

            // 眼睑切线角（局部）与向内咬合角（局部）之间平滑插值
            double dLx = 2.0 * EyeRx;
            double dLy = slot.Lid * Math.PI * Math.Cos(u * Math.PI) * lidRy;
            double tangentLocal = Math.Atan2(dLy, dLx);
            double inwardLocal = slot.Lid < 0 ? Down : -Down;
            double delta = (inwardLocal - tangentLocal + Math.PI) % Math.Tau;
            if (delta < 0)
                delta += Math.Tau;
            delta -= Math.PI;

            b.Angle = tangentLocal + delta * pivotT + state.Tilt;
            b.Color = warn > 0.12 ? IrisBone : IrisCrimson;
            b.Age = 0;
        }
    }

    private static void SpawnClosedSlit(BulletManager bullets, AbyssalIrisState state)
    {
        ClearClosedSlit(state);
        const int slitCount = 9;
        for (int i = 0; i < slitCount; i++)
        {
            BulletEntity rice = SpawnConstructBullet(bullets, state.EyeX, state.EyeY,
                BulletKind.Rice, 2.3, i == 0 || i == slitCount - 1 ? IrisBone : IrisCrimson);
            state.ClosedSlit.Add(rice);
        }
    }

    private static void UpdateClosedSlit(AbyssalIrisState state)
    {
        double cosT = Math.Cos(state.Tilt);
        double sinT = Math.Sin(state.Tilt);
        int count = state.ClosedSlit.Count;
        for (int i = 0; i < count; i++)
        {
            BulletEntity b = state.ClosedSlit[i];
            if (!b.Alive)
                continue;
            double u = count <= 1 ? 0.5 : i / (double)(count - 1);
            double lx = -96.0 + 192.0 * u;
            b.X = state.EyeX + lx * cosT;
            b.Y = state.EyeY + lx * sinT;
            b.Angle = state.Tilt;
            b.Age = 0;
        }
    }

    private static void ClearClosedSlit(AbyssalIrisState state)
    {
        foreach (BulletEntity b in state.ClosedSlit)
            b.Alive = false;
        state.ClosedSlit.Clear();
    }

    // ==================================================================
    // 主要弹幕：血穹雕琢波幕、斜向棱镜鳞带与墙反星弹、眨眼咬合与折射场
    // ==================================================================

    private static void FireCanopyBloodRain(BulletManager bullets, AbyssalIrisState state, bool dense)
    {
        int beat = state.RainBeat++;
        if (!dense)
        {
            const double sparseSpeed = 2.95;
            double sparseSlant = (state.WaveIndex % 2 == 0 ? 1.0 : -1.0) * 0.12;
            double offset = beat % 2 == 0 ? 0.0 : 44.0;
            for (double x = 36.0 + offset; x <= W - 36.0; x += 96.0)
            {
                BulletEntity arrow = Fire(bullets, x, CanopyY, Down + sparseSlant, sparseSpeed,
                    BulletKind.Arrow, 2.4, IrisCrimson, life: 420);
                state.Tracked.Add(new LensBullet
                {
                    Bullet = arrow,
                    Stage = LensStage.PreLens,
                    BaseSpeed = sparseSpeed,
                });
            }
            return;
        }

        int count = state.WavePhase2 ? 14 : 12;
        double slant = state.WavePhase2
            ? (beat % 2 == 0 ? 1.0 : -1.0) * 0.22
            : (state.WaveIndex % 2 == 0 ? 1.0 : -1.0) * 0.13;
        double gapU = Math.Sin(beat * 0.45) * 0.62;

        for (int i = 0; i < count; i++)
        {
            double u = count <= 1 ? 0.0 : i / (double)(count - 1) * 2.0 - 1.0;
            if (Math.Abs(u - gapU) < 0.19)
                continue;

            double x = 26.0 + (i / (double)(count - 1)) * (W - 52.0);
            double angleRipple = Math.Sin(u * Math.PI * 1.5 + beat * 0.60) * 0.08;
            double speed = 3.15 + 0.35 * Math.Cos(u * Math.PI * 2.0 + beat * 0.40);

            BulletEntity arrow = Fire(bullets, x, CanopyY, Down + slant + angleRipple, speed,
                BulletKind.Arrow, 2.4, IrisCrimson, life: 420);
            state.Tracked.Add(new LensBullet
            {
                Bullet = arrow,
                Stage = LensStage.PreLens,
                BaseSpeed = speed,
            });
        }
    }

    private static void FirePrismWingStreams(BulletManager bullets, AbyssalIrisState state, int beatIndex)
    {
        bool leftFirst = (beatIndex + state.WaveIndex) % 2 == 0;
        int ribbonCount = state.WavePhase2 ? 6 : 5;
        bool fireBoth = state.WavePhase2 || beatIndex % 2 == 1;

        void EmitWing(int side)
        {
            double ox = side < 0 ? 52.0 : W - 52.0;
            const double oy = 92.0;
            for (int i = 0; i < ribbonCount; i++)
            {
                double t = ribbonCount <= 1 ? 0.0 : i / (double)(ribbonCount - 1);
                double baseAngle = Down - side * (0.46 - t * 0.28);
                double speed = 2.42 + t * 0.62;
                BulletColor col = i % 2 == 0 ? IrisBone : IrisCrimson;

                BulletEntity scale = Fire(bullets, ox, oy, baseAngle, speed,
                    BulletKind.Scale, 2.5, col, life: 460);
                scale.TurnRate = side * 0.0044;
                scale.TurnFrames = 50;
                state.Tracked.Add(new LensBullet
                {
                    Bullet = scale,
                    Stage = LensStage.PreLens,
                    BaseSpeed = speed,
                });
            }

            if (beatIndex is 1 or 3)
            {
                const double starSpeed = 3.05;
                BulletEntity star = Fire(bullets, ox, oy, Down - side * 0.92, starSpeed,
                    BulletKind.Circle, 3.0, IrisViolet, life: 520);
                star.SlotOverride = "star0";
                star.BounceLeft = 1;
                star.BounceBottom = false;
                star.BounceMargin = 10.0;
                star.BounceSpeedScale = 0.88;
                star.OnUpdate = (b, _, _, _) =>
                {
                    if (b.BounceLeft == 0)
                    {
                        b.Color = IrisCrimson;
                        b.OnUpdate = null;
                        if (state.Glints.Count < 24)
                            state.Glints.Add((b.X, b.Y, 0, IrisCrimson));
                    }
                };
                state.Tracked.Add(new LensBullet
                {
                    Bullet = star,
                    Stage = LensStage.PreLens,
                    BaseSpeed = starSpeed * 0.88,
                });
            }
        }

        if (fireBoth)
        {
            EmitWing(-1);
            EmitWing(1);
        }
        else
        {
            EmitWing(leftFirst ? -1 : 1);
        }
    }

    private static void ExecuteBlinkSnap(BulletManager bullets, AbyssalIrisState state)
    {
        double cosT = Math.Cos(state.Tilt);
        double sinT = Math.Sin(state.Tilt);

        // 1) 上下眼睑的骨白苦无直接脱离眼眶，转为实弹向赤道线咬合加速！
        foreach (EyelidSlot slot in state.EyelidBullets)
        {
            BulletEntity kunai = slot.Bullet;
            if (!kunai.Alive || kunai.CancelTimer > 0)
                continue;
            double inwardAngle = Math.Atan2(-slot.Lid * cosT, slot.Lid * sinT);
            kunai.Harmless = false;
            kunai.IgnoreOffscreen = false;
            kunai.Age = 0;
            kunai.Lifetime = 360;
            kunai.Color = IrisBone;
            kunai.SetVelocity(inwardAngle, 0.70);
            kunai.Accel = 0.027;
            kunai.MaxSpeed = 2.20;
        }
        state.EyelidBullets.Clear();

        // 2) 收起中央黑瞳大玉、虹膜环玉与眼角锚点
        if (state.PupilOrb != null)
        {
            state.PupilOrb.Alive = false;
            state.PupilOrb = null;
        }
        foreach (BulletEntity orb in state.IrisRing)
            orb.Alive = false;
        state.IrisRing.Clear();
        foreach (BulletEntity corner in state.CornerOrbs)
            corner.Alive = false;
        state.CornerOrbs.Clear();

        // 3) 被蓄留在虹膜折射域中的子弹转化为霜青泪弹径向迸发
        int expelled = 0;
        for (int i = state.Tracked.Count - 1; i >= 0; i--)
        {
            LensBullet item = state.Tracked[i];
            BulletEntity b = item.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                state.Tracked.RemoveAt(i);
                continue;
            }

            if (item.Stage == LensStage.InLens)
            {
                double dx = b.X - state.EyeX;
                double dy = b.Y - state.EyeY;
                double radialAngle = (dx * dx + dy * dy) > 1e-4
                    ? Math.Atan2(dy, dx)
                    : Down;
                item.Stage = LensStage.PostLens;
                b.Color = IrisCyan;
                b.TurnRate = 0.0;
                b.TurnFrames = 0;
                DelayIrisTear(b, radialAngle + 0.24, 0.028, 2.38);
                expelled++;
                state.Tracked.RemoveAt(i);
            }
        }

        if (expelled < 6)
        {
            const int tears = 10;
            for (int i = 0; i < tears; i++)
            {
                double a = state.Tilt + i * Math.Tau / tears + 0.16;
                BulletEntity tear = Fire(bullets, state.EyeX + Math.Cos(a) * 42.0, state.EyeY + Math.Sin(a) * 42.0,
                    a, 0.85, BulletKind.Rice, 2.4, IrisCyan, life: 340);
                DelayIrisTear(tear, a, 0.026, 2.25);
            }
        }

        if (state.Glints.Count < 24)
            state.Glints.Add((state.EyeX, state.EyeY, 0, IrisCyan));
    }

    // 眼睑先咬合，霜青泪弹在原位缓移后再追上。直接驱动原弹，消弹后不会补发。
    private static void DelayIrisTear(BulletEntity tear, double angle, double accel, double cap)
    {
        int release = tear.Age + 16;
        tear.SetVelocity(angle, 0.16);
        tear.Accel = 0;
        tear.OnUpdate = (b, _, _, _) =>
        {
            if (!b.Alive || b.CancelTimer > 0 || b.Age < release) return;
            b.SetVelocity(angle, 0.85);
            b.Accel = accel;
            b.MaxSpeed = cap;
            b.OnUpdate = null;
        };
    }

    private static void UpdateIrisRefraction(AbyssalIrisState state, int local, int warnStart, int blinkFrame)
    {
        bool acceptNewEntry = local < warnStart;
        bool holdLens = local < blinkFrame;
        const double enterSq = IrisRadius * IrisRadius;
        const double exitSq = IrisExitRadius * IrisExitRadius;

        for (int i = state.Tracked.Count - 1; i >= 0; i--)
        {
            LensBullet item = state.Tracked[i];
            BulletEntity b = item.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                state.Tracked.RemoveAt(i);
                continue;
            }

            if (item.Stage == LensStage.PostLens)
            {
                state.Tracked.RemoveAt(i);
                continue;
            }

            double dx = b.X - state.EyeX;
            double dy = b.Y - state.EyeY;
            double distSq = dx * dx + dy * dy;

            if (!holdLens)
            {
                if (item.Stage == LensStage.InLens)
                {
                    item.Stage = LensStage.PostLens;
                    b.Color = IrisAmber;
                    b.SetVelocity(Math.Atan2(b.Vy, b.Vx), 1.18);
                    b.Accel = 0.036;
                    b.MaxSpeed = Math.Max(2.55, item.BaseSpeed * 0.90);
                    state.Tracked.RemoveAt(i);
                }
                continue;
            }

            if (item.Stage == LensStage.PreLens)
            {
                if (distSq >= enterSq)
                    continue;

                if (!acceptNewEntry)
                {
                    item.Stage = LensStage.PostLens;
                    double outAngle = Math.Atan2(dy, dx);
                    double rimBlend = Math.Atan2(b.Vy + Math.Sin(outAngle) * 1.1, b.Vx + Math.Cos(outAngle) * 1.1);
                    b.Color = IrisAmber;
                    b.TurnRate = 0.0;
                    b.TurnFrames = 0;
                    b.SetVelocity(rimBlend, 1.35);
                    b.Accel = 0.032;
                    b.MaxSpeed = Math.Max(2.45, item.BaseSpeed * 0.85);
                    state.Tracked.RemoveAt(i);
                    continue;
                }

                item.Stage = LensStage.InLens;
                b.TurnRate = 0.0;
                b.TurnFrames = 0;
                b.Accel = 0.0;
                b.Color = IrisEmerald;
                if (state.Glints.Count < 18)
                    state.Glints.Add((b.X, b.Y, 0, IrisEmerald));
            }

            if (distSq >= exitSq)
            {
                item.Stage = LensStage.PostLens;
                b.Color = IrisAmber;
                b.SetVelocity(Math.Atan2(b.Vy, b.Vx), 1.18);
                b.Accel = 0.036;
                b.MaxSpeed = Math.Max(2.55, item.BaseSpeed * 0.90);
                state.Tracked.RemoveAt(i);
                continue;
            }

            double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
            double ux = spd > 1e-4 ? b.Vx / spd : 0.0;
            double uy = spd > 1e-4 ? b.Vy / spd : 1.0;

            double dist = Math.Sqrt(distSq);
            double lensSpeed = acceptNewEntry
                ? 1.04
                : Math.Max(0.32, 1.04 * (1.0 - state.BlinkWarning * 0.68));

            if (dist < 1e-3)
            {
                b.SetVelocity(Down, lensSpeed);
                continue;
            }

            double rx = dx / dist;
            double ry = dy / dist;
            double tx1 = -ry, ty1 = rx;
            double tx2 = ry, ty2 = -rx;
            double dot1 = tx1 * ux + ty1 * uy;
            double dot2 = tx2 * ux + ty2 * uy;
            double tx, ty;
            if (Math.Abs(dot1 - dot2) < 1e-4)
            {
                bool cw = (b.Id & 1) == 0;
                tx = cw ? tx1 : tx2;
                ty = cw ? ty1 : ty2;
            }
            else if (dot1 >= dot2)
            {
                tx = tx1;
                ty = ty1;
            }
            else
            {
                tx = tx2;
                ty = ty2;
            }

            if (dist < 78.0)
            {
                double strength = Math.Clamp((78.0 - dist) / 40.0, 0.0, 1.0);
                double repel = dist < 44.0 ? 0.46 : 0.14;
                double swirl = acceptNewEntry ? 0.32 : 0.48;
                double nx = ux + (tx * swirl + rx * repel) * strength;
                double ny = uy + (ty * swirl + ry * repel) * strength;
                b.SetVelocity(Math.Atan2(ny, nx), lensSpeed);
            }
            else
            {
                double focusNudge = acceptNewEntry ? -0.10 : -0.22;
                double nx = ux + rx * focusNudge + tx * (state.Tilt * 0.25);
                double ny = uy + ry * focusNudge + ty * (state.Tilt * 0.25);
                b.SetVelocity(Math.Atan2(ny, nx), lensSpeed);
            }
        }
    }

    private static void RebuildAbyssalIrisVisuals(BossEntity boss, AbyssalIrisState state)
    {
        AbyssalIrisVisual fx = state.Visual;
        fx.CanopyY = CanopyY;
        fx.BossX = boss.X;
        fx.BossY = boss.Y;
        fx.EyeX = state.EyeX;
        fx.EyeY = state.EyeY;
        fx.Radius = IrisRadius;
        fx.Openness = state.Openness;
        fx.Glints.Clear();

        for (int i = state.Glints.Count - 1; i >= 0; i--)
        {
            var g = state.Glints[i];
            int nextAge = g.Age + 1;
            if (nextAge > 16)
            {
                state.Glints.RemoveAt(i);
                continue;
            }
            state.Glints[i] = (g.X, g.Y, nextAge, g.Color);
            fx.Glints.Add(new IrisGlint(g.X, g.Y, nextAge / 16.0, g.Color));
        }
    }
}
