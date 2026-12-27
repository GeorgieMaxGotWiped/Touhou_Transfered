using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class Stage6Spells
{
    // 五元素古龙礼赞双色（炽红×鎏金 / 寒青×冥紫 / 鎏金×炽红 / 翡翠×寒青 / 冥紫×鎏金）—— 全图集原生高饱和原色
    internal static readonly BulletColor[] DragonColors =
    [
        new(240, 48, 56),   // 0: Power 炽红
        new(46, 224, 240),  // 1: Ice 寒青
        new(248, 176, 36),  // 2: Flame 鎏金
        new(52, 224, 96),   // 3: Apex 翡翠
        new(204, 58, 244),  // 4: Soul 冥紫
    ];

    private static readonly BulletColor[] DragonSubColors =
    [
        new(248, 212, 48),  // 炽红 → 鎏金
        new(204, 58, 244),  // 寒青 → 冥紫
        new(240, 48, 56),   // 鎏金 → 炽红
        new(46, 224, 240),  // 翡翠 → 寒青
        new(248, 212, 48),  // 冥紫 → 鎏金
    ];

    internal readonly record struct DragonSpearGuide(Vector2 Origin, Vector2 End, float Progress, BulletColor Color);
    internal readonly record struct DragonShockRing(Vector2 Pos, int Age, float MaxRadius, BulletColor Color);

    // 活跃中的「纯鳞弹长条」发射器（龙翼弯曲鳞带 & 高速龙枪纯鳞长条均由此精准逐帧吐出）
    internal sealed class BulletTrainEmitter
    {
        public Vector2 Origin;
        public double Angle;
        public double Speed;
        public double SpeedStep;
        public double TurnRate;
        public int TurnFrames;
        public BulletColor Color;
        public int Interval;
        public int Remaining;
        public int Total;
        public int Cooldown;
    }

    internal sealed class DragonState
    {
        public int Dive { get; internal set; }
        public int Warning { get; internal set; }
        public int Statue { get; internal set; }

        public int CycleIndex;
        public int CycleStart = 1;
        public bool Phase2;
        public bool WavePhase2;
        public Vector2 Position = new(Center, 72);
        public double Heading;
        public float AuraSpin;
        public readonly List<DragonSpearGuide> SpearGuides = new();
        public readonly List<DragonShockRing> ShockRings = new();
        internal readonly List<(Vector2 Origin, double Angle, int WarnFrames, int Age, BulletColor Primary, BulletColor Secondary)> PendingSpears = new();
        internal readonly List<BulletTrainEmitter> ActiveTrains = new();
    }

    public static void WitheredDragon(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        if (boss.Stage6Pattern is not DragonState state)
        {
            boss.Stage6Pattern = state = new DragonState();
            state.CycleStart = t;
            state.Statue = 0;
        }

        // Kaeman 严格镇守中轴王座正上方（仅作极稳重的垂直呼吸微浮，保证全场弹幕 100% 镜像几何对称）
        boss.MoveTo(Center, 106.0 + Math.Sin(t * 0.022) * 5.0);
        state.AuraSpin += 0.014f;

        // 血量过半或第 3 轮切入二段（六芒星 → 八芒星、更多几何翼串与长枪阵）
        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 0.6);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.4);
        double progress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (progress >= 0.5)
            state.Phase2 = true;

        int cycleLength = state.WavePhase2 ? 144 : 162;
        int warnStart = state.WavePhase2 ? 50 : 56;
        int warnDuration = 38;
        int diveStart = warnStart + warnDuration;
        int diveDuration = 34;
        int local = t - state.CycleStart;

        if (local >= cycleLength)
        {
            state.CycleIndex++;
            state.CycleStart = t;
            if (state.CycleIndex >= 2)
                state.Phase2 = true;
            state.WavePhase2 = state.Phase2;
            state.Statue = state.CycleIndex % DragonColors.Length;
            local = 0;
        }

        BulletColor primary = DragonColors[state.Statue];
        BulletColor secondary = DragonSubColors[state.Statue];
        Vector2 throne = Position(boss);

        // ---- 第一幕：苍穹龙翼 · 镜像几何弯曲鳞串（两轮正反交织，铺出神圣菱格大教堂拱翼）----
        if (local == 4)
            QueueDragonWingTrains(state, throne, primary, secondary, outwardArch: true);
        else if (local == (state.WavePhase2 ? 32 : 38))
            QueueDragonWingTrains(state, throne, secondary, primary, outwardArch: false);

        // ---- 第二幕：圣殿龙牙 · 几何预警线与「长串弹幕枪阵」（彻底替代激光，纯粹弹幕几何美感）----
        if (local < warnStart)
        {
            state.Warning = 0;
            state.Dive = 0;
            // 古龙真灵在王座上方做端庄的水平双翼盘旋
            Vector2 nextPos = new(
                Center + (float)Math.Sin(t * 0.036) * 86f,
                70f + (float)Math.Sin(t * 0.072) * 8f);
            Vector2 vel = nextPos - state.Position;
            if (vel.LengthSquared() > 0.04f)
                state.Heading = Bearing(vel);
            state.Position = nextPos;
        }
        else if (local < diveStart)
        {
            state.Warning = local - warnStart + 1;
            state.Dive = 0;
            float u = state.Warning / (float)warnDuration;
            Vector2 hoverTarget = new(Center, 66f - 10f * u);
            Vector2 vel = hoverTarget - state.Position;
            state.Position = Vector2.Lerp(state.Position, hoverTarget, 0.16f);
            state.Heading = vel.LengthSquared() > 0.5f ? Bearing(vel) : 0.0;

            if (state.Warning == 1)
            {
                boss.CueGesture(.8);
                QueueDragonSpearFormation(state, throne, primary, secondary);
            }
        }
        else if (local < diveStart + diveDuration)
        {
            // ---- 第三幕：古龙真灵俯冲 · 中轴双层几何星阵绽放（完美直边六/八芒星多边形！）----
            state.Warning = 0;
            int df = local - diveStart + 1;
            state.Dive = df;
            float u = df / (float)diveDuration;

            // 沿对称 S 弧俯冲至正中顶点 (Center, 246) 后振翅拉回
            float sweepDir = state.CycleIndex % 2 == 0 ? 1f : -1f;
            float x = Center + sweepDir * (float)Math.Sin(u * Math.Tau) * 118f;
            float y = 68f + (float)Math.Sin(u * Math.PI) * 178f;
            Vector2 nextPos = new(x, y);
            Vector2 vel = nextPos - state.Position;
            if (vel.LengthSquared() > 0.01f)
                state.Heading = Bearing(vel);
            state.Position = nextPos;

            // 在俯冲最低正中点（u = 0.5 → x 恰好回到 Center！）绽放一座绝对对称的嵌套星芒多边形
            if (df == diveDuration / 2)
                FireSacredPolygonMandala(bullets, state, new Vector2(Center, 246f), primary, secondary);
        }
        else
        {
            state.Warning = 0;
            state.Dive = 0;
            Vector2 rest = new(Center, 70f);
            state.Position = Vector2.Lerp(state.Position, rest, 0.16f);
            state.Heading = 0.0;
        }

        // ---- 推进所有预警线、长串弹幕发射器与视觉波纹 ----
        UpdatePendingSpears(state);
        UpdateBulletTrains(bullets, state);
        UpdateDragonVisuals(state);
    }

    /// <summary>
    /// 苍穹龙翼 · 镜像几何弯曲弹串：左右各 4（二段 5）条完美对称的连珠鳞弹流，
    /// 同一弹串逐节减速，前后两拍正反弯曲织成菱格。
    /// </summary>
    private static void QueueDragonWingTrains(DragonState state, Vector2 throne,
                                              BulletColor primary, BulletColor secondary, bool outwardArch)
    {
        // 二段交替开合内翼。回卷时鳞带切过中线，下一轮留出中央、收紧两翼。
        bool fold = state.WavePhase2 && state.CycleIndex % 2 == 0;
        double[] offsets = state.WavePhase2
            ? [fold ? 0.32 : 0.21, 0.42, 0.66, 0.90, 1.14]
            : [0.22, 0.50, 0.78, 1.06];

        int count = state.WavePhase2 ? 11 : 7;
        double speed = state.WavePhase2 ? 2.95 : 2.75;
        // 正/反定帧曲率，让相邻两拍形成精准交叉的优雅大教堂双曲线格网
        double leftTurn = outwardArch ? 0.0062 : -0.0056;

        for (int i = 0; i < offsets.Length; i++)
        {
            double angleOffset = offsets[i];
            BulletColor col = i % 2 == 0 ? primary : secondary;

            // 左翼纯鳞弹带（对称左展）
            state.ActiveTrains.Add(new BulletTrainEmitter
            {
                Origin = throne + new Vector2(-18f, 6f),
                Angle = Math.PI / 2.0 + angleOffset,
                Speed = speed,
                SpeedStep = -0.035,
                TurnRate = leftTurn,
                TurnFrames = 56,
                Color = col,
                Interval = 3,
                Total = count,
                Remaining = count,
                Cooldown = 0,
            });

            // 右翼纯鳞弹带（与左翼 100% 镜像）
            state.ActiveTrains.Add(new BulletTrainEmitter
            {
                Origin = throne + new Vector2(18f, 6f),
                Angle = Math.PI / 2.0 - angleOffset,
                Speed = speed,
                SpeedStep = -0.035,
                TurnRate = -leftTurn,
                TurnFrames = 56,
                Color = col,
                Interval = 3,
                Total = count,
                Remaining = count,
                Cooldown = 0,
            });
        }
    }

    /// <summary>
    /// 圣殿龙牙 · 三大纯几何长枪弹串阵型（彻底替代激光，由 12/14 枚紧密相连的锋利弹幕组成长枪飞穿全屏）。
    /// </summary>
    private static void QueueDragonSpearFormation(DragonState state, Vector2 throne,
                                                  BulletColor primary, BulletColor secondary)
    {
        const int warnFrames = 38;
        int pattern = state.CycleIndex % 3;

        if (pattern == 0)
        {
            // 阵型 A：帝王圣殿星芒扇（6 道，二段 8 道等角对称长枪弹串，自王座辐射开来）
            double[] offsets = state.WavePhase2
                ? [0.055, 0.35, 0.58, 0.82]
                : [0.17, 0.46, 0.76];
            for (int i = 0; i < offsets.Length; i++)
            {
                BulletColor c1 = i % 2 == 0 ? primary : secondary;
                BulletColor c2 = i % 2 == 0 ? secondary : primary;
                state.PendingSpears.Add((throne, Math.PI / 2.0 - offsets[i], warnFrames, 0, c1, c2));
                state.PendingSpears.Add((throne, Math.PI / 2.0 + offsets[i], warnFrames, 0, c1, c2));
            }
        }
        else if (pattern == 1)
        {
            // 阵型 B：双龙星菱交叉阵（左右上隅对称齐射 3×2 / 二段 4×2 道长枪弹串，在场中交织出精密晶格）
            double[] inward = state.WavePhase2
                ? [0.16, 0.46, 0.64, 0.88]
                : [0.22, 0.52, 0.82];
            Vector2 leftOrigin = new(44f, 84f);
            Vector2 rightOrigin = new(Width - 44f, 84f);
            for (int i = 0; i < inward.Length; i++)
            {
                BulletColor c1 = i % 2 == 0 ? primary : secondary;
                BulletColor c2 = i % 2 == 0 ? secondary : primary;
                state.PendingSpears.Add((leftOrigin, Math.PI / 2.0 - inward[i], warnFrames, 0, c1, c2));
                state.PendingSpears.Add((rightOrigin, Math.PI / 2.0 + inward[i], warnFrames, 0, c1, c2));
            }
        }
        else
        {
            // 阵型 C：柱廊与外侧双斜框。二段增加一对交叉的内柱。
            float[] xs = state.WavePhase2
                ? [64f, 152f, 240f, 336f, 424f, 512f]
                : [96f, 224f, 352f, 480f];
            for (int i = 0; i < xs.Length; i++)
            {
                BulletColor c1 = i % 2 == 0 ? primary : secondary;
                BulletColor c2 = i % 2 == 0 ? secondary : primary;
                // 内侧两支长枪在下场交叉，预警与发射共用同一根轴。
                double tilt = state.WavePhase2 && Math.Abs(xs[i] - Center) < 60
                    ? Math.Sign(xs[i] - Center) * 0.085 : 0;
                state.PendingSpears.Add((new Vector2(xs[i], 14f), Math.PI / 2.0 + tilt, warnFrames, 0, c1, c2));
            }
            // 外侧对称双斜翼锁边
            state.PendingSpears.Add((throne, Math.PI / 2.0 - 0.68, warnFrames, 0, secondary, primary));
            state.PendingSpears.Add((throne, Math.PI / 2.0 + 0.68, warnFrames, 0, secondary, primary));
        }

        state.ShockRings.Add(new DragonShockRing(throne, 0, 128f, primary));
    }

    /// <summary>
    /// 古龙俯冲顶点 · 绝对直边双重合星芒（一段：双正三角交叠六芒星 Hexagram；二段：双正方形交叠八芒星 Octagram！）。
    /// </summary>
    private static void FireSacredPolygonMandala(BulletManager bullets, DragonState state,
                                                 Vector2 center, BulletColor primary, BulletColor secondary)
    {
        // 一段：3 边双正三角错 60° 组成锐利六芒星；二段：4 边双正方形错 45° 组成庄严八芒星
        int sides = state.WavePhase2 ? 4 : 3;
        int perEdge = state.WavePhase2 ? 7 : 9;
        int total = sides * perEdge;
        double sector = Math.Tau / sides;
        double halfSector = sector * 0.5;
        double baseSpeed = state.WavePhase2 ? 1.82 : 1.44;
        double rot = Math.PI / 2.0 + state.CycleIndex * (sector * 0.25);

        // 第一重直边正多边形（原色发光环玉 g02_00）
        for (int i = 0; i < total; i++)
        {
            double frac = i * Math.Tau / total;
            double localAngle = (frac % sector) - halfSector;
            double speed = baseSpeed / Math.Cos(localAngle);
            BulletEntity b = Fire(bullets, center, rot + frac, speed, BulletKind.Circle, 2.7, primary, 480);
            b.SlotOverride = "g02_00";
        }

        // 第二重交错半角（旋转 π/sides）同尺寸正多边形（锐利龙鳞 Scale），精确咬合成六芒星 / 八芒星！
        for (int i = 0; i < total; i++)
        {
            double frac = i * Math.Tau / total;
            double localAngle = (frac % sector) - halfSector;
            double speed = baseSpeed / Math.Cos(localAngle);
            Fire(bullets, center, rot + halfSector + frac, speed, BulletKind.Scale, 2.4, secondary, 500);
        }

        state.ShockRings.Add(new DragonShockRing(center, 0, 144f, primary));
    }

    private static void UpdatePendingSpears(DragonState state)
    {
        state.SpearGuides.Clear();
        for (int i = state.PendingSpears.Count - 1; i >= 0; i--)
        {
            var entry = state.PendingSpears[i];
            int nextAge = entry.Age + 1;
            if (nextAge >= entry.WarnFrames)
            {
                // 预警完毕：沿精确预警轴逐帧连吐「高速纯鳞弹长条」（2 倍弹速 10/11 px/f，持续 48/56 帧形成贯屏鳞光长枪！）
                int count = state.WavePhase2 ? 56 : 48;
                double spearSpeed = state.WavePhase2 ? 11.0 : 10.0;
                state.ActiveTrains.Add(new BulletTrainEmitter
                {
                    Origin = entry.Origin,
                    Angle = entry.Angle,
                    Speed = spearSpeed,
                    SpeedStep = 0.0,
                    TurnRate = 0.0,
                    TurnFrames = 0,
                    Color = entry.Primary,
                    Interval = 1,
                    Total = count,
                    Remaining = count,
                    Cooldown = 0,
                });
                state.PendingSpears.RemoveAt(i);
            }
            else
            {
                state.PendingSpears[i] = (entry.Origin, entry.Angle, entry.WarnFrames, nextAge, entry.Primary, entry.Secondary);
                Vector2 dir = Direction(entry.Angle);
                // 预警线严格从真实发射点向前延伸至出界点，与弹串轨迹 100% 贴合
                Vector2 end = entry.Origin + dir * 920f;
                state.SpearGuides.Add(new DragonSpearGuide(
                    entry.Origin, end, nextAge / (float)entry.WarnFrames, entry.Primary));
            }
        }
    }

    private static void UpdateBulletTrains(BulletManager bullets, DragonState state)
    {
        for (int i = state.ActiveTrains.Count - 1; i >= 0; i--)
        {
            var train = state.ActiveTrains[i];
            if (train.Cooldown > 0)
            {
                train.Cooldown--;
                continue;
            }

            int emitted = train.Total - train.Remaining;
            double speed = Math.Max(1.2, train.Speed + emitted * train.SpeedStep);
            BulletEntity b = Fire(bullets, train.Origin, train.Angle, speed, BulletKind.Scale, 2.4, train.Color, 460);

            if (train.TurnFrames > 0 && Math.Abs(train.TurnRate) > 1e-6)
            {
                b.TurnRate = train.TurnRate;
                b.TurnFrames = train.TurnFrames;
            }

            train.Remaining--;
            if (train.Remaining <= 0)
                state.ActiveTrains.RemoveAt(i);
            else
                train.Cooldown = train.Interval - 1;
        }
    }

    private static void UpdateDragonVisuals(DragonState state)
    {
        for (int i = state.ShockRings.Count - 1; i >= 0; i--)
        {
            DragonShockRing r = state.ShockRings[i];
            if (r.Age + 1 >= 24)
                state.ShockRings.RemoveAt(i);
            else
                state.ShockRings[i] = r with { Age = r.Age + 1 };
        }
    }

    private static (Vector2 Start, Vector2 End) BattlefieldLine(Vector2 origin, Vector2 direction, float maxLength)
    {
        const float pad = 90;
        float low = float.PositiveInfinity;
        float high = float.NegativeInfinity;
        void AddExtent(float position, float velocity, float boundary)
        {
            if (Math.Abs(velocity) < 1e-6f)
                return;
            float a = (-pad - position) / velocity;
            float b = (boundary + pad - position) / velocity;
            low = Math.Min(low, Math.Min(a, b));
            high = Math.Max(high, Math.Max(a, b));
        }
        AddExtent(origin.X, direction.X, Width);
        AddExtent(origin.Y, direction.Y, Height);
        if (high - low > maxLength)
            (low, high) = (-maxLength / 2, maxLength / 2);
        return (origin + direction * low, origin + direction * high);
    }
}
