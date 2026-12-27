using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    /// <summary>
    /// 智符「Shen's Hive Mind」—— 思维堡垒 · 五阶炼金亮灭联动（30 秒 EX 终前高难生存符）。
    /// 紧扣 Hypixel Skyblock Rift「Cerebral Citadel」原作：
    ///   1) 30 秒完整演绎 Shen 的五重炼金术大业人格：
    ///      Chaos（混沌黑化）→ Albedo（炼金白化）→ Citrinitas（太阳黄化）→ Rubedo（绯红赤化）→ Magnum Opus（贤者之石 / 天体时符）。
    ///   2) 核心机制还原原作「红石灯开关联动翻转（Lights-Out Toggle）」：
    ///      场上始终并存「亮态（实弹）」与「灭态（无害虚影预告弹）」两套截然不同的几何弹阵；
    ///      每逢炼金节拍（1.5s → 1.33s → 1.2s → 1.07s → 0.93s），全场亮/灭双阵同步翻转——
    ///      亮弹熄灭化虚，灭阵亮起实化！玩家需同时阅读当前实弹与下一拍即将亮起的虚影走位。
    /// </summary>
    internal sealed class HiveMindState
    {
        internal const int Duration = 45 * 60;  // 2700 帧（弹速 2/3，时长对应拉长 1.5 倍至 45 秒）
        internal const int StageSpan = 540;     // 每阶炼金人格 9 秒（5 × 540 = 2700 帧）
        internal const int CutoffFrame = 2604;  // 尾声 1.6s 收束，流畅衔接裂符 Last Spell
        internal const int ToggleWarnFrames = 32;

        // 五阶炼金全原生高饱和图集配色
        internal static readonly BulletColor ChaosViolet = new(204, 58, 244);
        internal static readonly BulletColor ChaosBlue = new(74, 132, 255);
        internal static readonly BulletColor AlbedoCyan = new(46, 224, 240);
        internal static readonly BulletColor AlbedoSilver = new(226, 232, 244);
        internal static readonly BulletColor CitrinitasGold = new(248, 206, 42);
        internal static readonly BulletColor CitrinitasAmber = new(248, 126, 36);
        internal static readonly BulletColor RubedoCrimson = new(242, 46, 58);
        internal static readonly BulletColor RubedoRose = new(244, 56, 146);

        private static readonly string[] PersonaNames =
            ["Chaos", "Albedo", "Citrinitas", "Rubedo", "Magnum Opus"];

        private static readonly BulletColor[] PersonaPrimary =
            [ChaosViolet, AlbedoCyan, CitrinitasGold, RubedoCrimson, CitrinitasGold];

        private static readonly BulletColor[] PersonaSecondary =
            [ChaosBlue, AlbedoSilver, CitrinitasAmber, RubedoRose, AlbedoCyan];

        private static readonly int[] TogglePeriods = [135, 120, 108, 96, 84];

        internal readonly record struct GhostBulletVisual(
            Vector2 Pos, double Angle, BulletKind Kind, float Radius, BulletColor Color);

        internal readonly record struct ToggleWave(
            Vector2 Center, int Age, int MaxAge, float MaxRadius, BulletColor Color);

        private sealed class PhaseBullet
        {
            public BulletEntity Bullet = null!;
            public int Phase; // 0 或 1；Phase == ActivePhase 时为亮态实弹，否则为灭态虚影
            public double LitSpeed;
            public double DimSpeed;
            public BulletColor VisualColor;
        }

        public int Frame { get; private set; }
        public int Round => Math.Min(4, Math.Max(0, (Frame - 1) / StageSpan));
        public string Shen => PersonaNames[Round];
        public BulletColor ThemeColor => PersonaPrimary[Round];
        public BulletColor SubColor => PersonaSecondary[Round];

        public int ActivePhase { get; private set; } // 0 或 1，每次 Toggle 翻转
        public int ToggleCount { get; private set; }
        public int NextToggleFrame { get; private set; } = TogglePeriods[0];
        public int CurrentPeriod { get; private set; } = TogglePeriods[0];
        public float ToggleProgress =>
            Math.Clamp(1f - (NextToggleFrame - Frame) / (float)Math.Max(1, CurrentPeriod), 0f, 1f);
        public bool ToggleWarning => NextToggleFrame - Frame is > 0 and <= ToggleWarnFrames;
        public float ToggleWarnProgress =>
            ToggleWarning ? 1f - (NextToggleFrame - Frame) / (float)ToggleWarnFrames : 0f;
        public Vector2 CorePos { get; private set; } = new((float)Center, 136f);

        public readonly List<GhostBulletVisual> DimGhosts = new();
        public readonly List<ToggleWave> Waves = new();

        private readonly List<PhaseBullet> _bullets = new();
        private int _lastRound = -1;
        private int _beatA;
        private int _beatB;

        internal void Advance(BossEntity boss, BulletManager manager, int t)
        {
            Frame = t;
            int round = Round;

            // Barry 悬浮于思维堡垒中枢上方（随五阶炼金稳重律动）
            double bx = Center + Math.Sin(t * 0.016) * (round == 4 ? 18.0 : 28.0);
            double by = 136.0 + Math.Cos(t * 0.022) * 8.0;
            boss.MoveTo(bx, by);
            CorePos = new((float)boss.X, (float)boss.Y);

            // 每次切入新一重 Shen 炼金人格时放出宏大变性光环
            if (round != _lastRound)
            {
                _lastRound = round;
                Waves.Add(new ToggleWave(CorePos, 0, 32, 320f, ThemeColor));
            }

            // ---- 1. 红石灯亮/灭联动翻转（Lights-Out Toggle）----
            if (t >= NextToggleFrame)
            {
                FlipLights();
                ToggleCount++;
                CurrentPeriod = TogglePeriods[round];
                NextToggleFrame = t + CurrentPeriod;
            }

            // ---- 2. 五重炼金人格专属双相位弹阵（每阶同时编织 Phase 0 与 Phase 1 两套正交几何构图）----
            if (t <= CutoffFrame)
            {
                switch (round)
                {
                    case 0: EmitChaos(manager, t); break;
                    case 1: EmitAlbedo(manager, t); break;
                    case 2: EmitCitrinitas(manager, t); break;
                    case 3: EmitRubedo(manager, t); break;
                    default: EmitMagnumOpus(manager, t); break;
                }
            }

            RefreshGhostVisuals();
            UpdateWaves();
        }

        private BulletEntity SpawnPhase(BulletManager manager, int phase, double x, double y,
            double angle, double litSpeed, BulletKind kind, double radius, BulletColor color,
            string? slot = null, double turnRate = 0, int turnFrames = 0, int life = 1020)
        {
            bool lit = phase == ActivePhase;
            double dimSpeed = litSpeed * 0.68;
            double speed = lit ? litSpeed : dimSpeed;

            BulletEntity b = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, life);
            if (slot != null)
                b.SlotOverride = slot;
            if (turnFrames > 0 && Math.Abs(turnRate) > 1e-6)
            {
                b.TurnRate = turnRate;
                b.TurnFrames = turnFrames;
            }

            // 灭态弹设为 Harmless + DrawnBySpell（无伤害、由 HiveMindView 绘成半透几何虚影，绝不与实弹混淆）
            b.Harmless = !lit;
            b.DrawnBySpell = !lit;

            int prevCount = manager.EnemyBullets.Count;
            manager.AddEnemyBullet(b);
            if (manager.EnemyBullets.Count == prevCount)
            {
                b.Alive = false;
                return b;
            }

            _bullets.Add(new PhaseBullet
            {
                Bullet = b,
                Phase = phase,
                LitSpeed = litSpeed,
                DimSpeed = dimSpeed,
                VisualColor = color,
            });
            return b;
        }

        /// <summary>同步翻转全场亮/灭状态：原亮态实弹熄灭化虚，原灭态虚影点亮实化并提速切入！</summary>
        private void FlipLights()
        {
            ActivePhase ^= 1;
            Waves.Add(new ToggleWave(CorePos, 0, 26, 360f, ActivePhase == 0 ? ThemeColor : SubColor));

            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                PhaseBullet pb = _bullets[i];
                BulletEntity b = pb.Bullet;
                // Bomb 消弹安全：已被消弹的不再参与翻转或复活
                if (!b.Alive || b.CancelTimer > 0)
                {
                    _bullets.RemoveAt(i);
                    continue;
                }

                bool nowLit = pb.Phase == ActivePhase;
                b.Harmless = !nowLit;
                b.DrawnBySpell = !nowLit;
                b.SetVelocity(b.Angle, nowLit ? pb.LitSpeed : pb.DimSpeed);
            }
        }

        // =====================================================================
        // 第一阶（0–9s）：Shen Chaos —— 混沌黑化（前段略微削弱：7 臂双螺旋 + 2/3 弹速）
        // =====================================================================
        private void EmitChaos(BulletManager manager, int t)
        {
            if (t % 19 == 0)
            {
                int beat = _beatA++;
                double rotA = beat * 0.21;
                double rotB = -beat * 0.21 + Math.PI / 7.0;
                for (int i = 0; i < 7; i++)
                {
                    // Phase 0：紫鳞顺时针弯曲涡旋
                    SpawnPhase(manager, 0, CorePos.X, CorePos.Y, rotA + i * Tau / 7.0,
                        1.97, BulletKind.Scale, 2.4, ChaosViolet,
                        turnRate: 0.0031, turnFrames: 96);

                    // Phase 1：深蓝米弹逆时针弯曲涡旋
                    SpawnPhase(manager, 1, CorePos.X, CorePos.Y, rotB + i * Tau / 7.0,
                        1.90, BulletKind.Rice, 2.4, ChaosBlue,
                        turnRate: -0.0031, turnFrames: 96);
                }
            }
            if (t % 66 == 28)
            {
                // 双侧对称外翼斜切（减至 2 组），防止版边挂机且给前段留足走位余地
                int p = (_beatB++) % 2;
                BulletColor col = p == 0 ? ChaosViolet : ChaosBlue;
                for (int k = 0; k < 2; k++)
                {
                    double y = 210 + k * 170;
                    SpawnPhase(manager, p, 10, y, 0.42, 1.83, BulletKind.Arrow, 2.3, col);
                    SpawnPhase(manager, p, Width - 10, y, Math.PI - 0.42, 1.83, BulletKind.Arrow, 2.3, col);
                }
            }
        }

        // =====================================================================
        // 第二阶（9–18s）：Shen Albedo —— 炼金白化（前中段略微削弱：3 组斜网 + 84px 银刃宽廊）
        // =====================================================================
        private void EmitAlbedo(BulletManager manager, int t)
        {
            // Phase 0：寒青 45° 折光镜像斜网
            if (t % 24 == 0)
            {
                int beat = _beatA++;
                double shift = (beat % 3 - 1) * 0.09;
                for (int k = 0; k < 3; k++)
                {
                    double y = 100 + k * 140;
                    SpawnPhase(manager, 0, 8, y, 0.72 + shift, 2.17, BulletKind.Arrow, 2.3, AlbedoCyan);
                    SpawnPhase(manager, 0, Width - 8, y, Math.PI - (0.72 + shift), 2.17, BulletKind.Arrow, 2.3, AlbedoCyan);
                }
            }
            // Phase 1：纯银正交晶格（宽廊等距垂落银刃 + 6 向发光环玉）
            if (t % 27 == 12)
            {
                int beat = _beatB++;
                double xOff = (beat % 2) * 42.0;
                for (double x = 36 + xOff; x < Width - 20; x += 84)
                    SpawnPhase(manager, 1, x, 10, Down, 2.10, BulletKind.Knife, 2.3, AlbedoSilver, slot: "g06_00");

                double rot = beat * 0.18;
                for (int i = 0; i < 6; i++)
                    SpawnPhase(manager, 1, CorePos.X, CorePos.Y, rot + i * Tau / 6.0,
                        1.77, BulletKind.Circle, 2.5, AlbedoCyan, slot: "g02_00");
            }
        }

        // =====================================================================
        // 第三阶（18–27s）：Shen Citrinitas —— 太阳黄化（中段略微削弱：8 辐日轮 ⇄ 柔和双日冕）
        // =====================================================================
        private void EmitCitrinitas(BulletManager manager, int t)
        {
            // Phase 0：烈金日轮八辐（带速度波纹的旋转太阳芒）
            if (t % 22 == 0)
            {
                int beat = _beatA++;
                double rot = beat * 0.17;
                for (int i = 0; i < 8; i++)
                {
                    double a = rot + i * Tau / 8.0;
                    double spd = 1.97 + (i % 2) * 0.43;
                    SpawnPhase(manager, 0, CorePos.X, CorePos.Y, a, spd, BulletKind.Scale, 2.4, CitrinitasGold);
                }
            }
            // Phase 1：双太阳日冕卫星沿大圆周公转，连续切线抛射琥珀光弧
            if (t % 14 == 0)
            {
                double orbit = t * 0.025;
                const double r = 112.0;
                for (int s = 0; s < 2; s++)
                {
                    double ang = orbit + s * Math.PI;
                    double sx = CorePos.X + Math.Cos(ang) * r;
                    double sy = CorePos.Y + Math.Sin(ang) * r;
                    double tang = ang + Down;
                    SpawnPhase(manager, 1, sx, sy, tang, 2.20, BulletKind.Rice, 2.4, CitrinitasAmber,
                        turnRate: -0.0023, turnFrames: 75);
                    if (_beatB % 3 == 0)
                        SpawnPhase(manager, 1, sx, sy, tang + 0.32, 1.77, BulletKind.Circle, 2.5,
                            CitrinitasGold, slot: "g02_00");
                }
                _beatB++;
            }
        }

        // =====================================================================
        // 第四阶（27–36s）：Shen Rubedo —— 绯红赤化（严格 2/3 弹速 + 1.5× 节奏）
        // =====================================================================
        private void EmitRubedo(BulletManager manager, int t)
        {
            // Phase 0：绯红血晶交叉菱栅（高密双角度交叉血刃）
            if (t % 20 == 0)
            {
                int beat = _beatA++;
                double[] angles = beat % 2 == 0 ? [0.46, 0.88] : [0.30, 0.68];
                for (int i = 0; i < angles.Length; i++)
                {
                    double a = angles[i];
                    SpawnPhase(manager, 0, 26, 90 + i * 110, Down - a, 2.43, BulletKind.Knife, 2.3, RubedoCrimson);
                    SpawnPhase(manager, 0, Width - 26, 90 + i * 110, Down + a, 2.43, BulletKind.Knife, 2.3, RubedoCrimson);
                    SpawnPhase(manager, 0, 26, 260 + i * 110, Down - a, 2.23, BulletKind.Arrow, 2.3, RubedoCrimson);
                    SpawnPhase(manager, 0, Width - 26, 260 + i * 110, Down + a, 2.23, BulletKind.Arrow, 2.3, RubedoCrimson);
                }
            }
            // Phase 1：玫红六瓣炼金玫瑰环（cos(6θ) 速度调制花瓣 + 交替微旋）
            if (t % 30 == 15)
            {
                int beat = _beatB++;
                const int count = 24;
                double rot = beat * 0.24 * (beat % 2 == 0 ? 1 : -1);
                double curve = (beat % 2 == 0 ? 1 : -1) * 0.0025;
                for (int i = 0; i < count; i++)
                {
                    double frac = i * Tau / count;
                    double spd = 2.03 + 0.48 * Math.Cos(frac * 6.0);
                    SpawnPhase(manager, 1, CorePos.X, CorePos.Y, rot + frac, spd,
                        BulletKind.Scale, 2.4, RubedoRose, turnRate: curve, turnFrames: 63);
                }
            }
        }

        // =====================================================================
        // 第五阶（36–45s）：Shen Magnum Opus —— 贤者之石 / 天体时符终章（2/3 弹速满强度压轴）
        // =====================================================================
        private void EmitMagnumOpus(BulletManager manager, int t)
        {
            // Phase 0：天体时符星盘（12 臂天青星盘旋流 + 每 84 帧直边八芒星金环）
            if (t % 15 == 0)
            {
                int beat = _beatA++;
                double rot = beat * 0.16;
                for (int i = 0; i < 12; i++)
                {
                    double a = rot + i * Tau / 12.0;
                    SpawnPhase(manager, 0, CorePos.X, CorePos.Y, a, 2.30,
                        BulletKind.Rice, 2.3, AlbedoCyan, turnRate: 0.0028, turnFrames: 72);
                }
            }
            if (t % 84 == 36)
            {
                const int sides = 4; // 双正方形交叠直边八芒星
                const int perEdge = 6;
                const int total = sides * perEdge;
                const double sector = Tau / sides;
                const double half = sector * 0.5;
                double rot = Down + _beatB * 0.25;
                for (int i = 0; i < total; i++)
                {
                    double frac = i * Tau / total;
                    double local = (frac % sector) - half;
                    double spd = 1.50 / Math.Cos(local);
                    SpawnPhase(manager, 0, CorePos.X, CorePos.Y, rot + frac, spd,
                        BulletKind.Circle, 2.5, CitrinitasGold, slot: "g02_00");
                    SpawnPhase(manager, 0, CorePos.X, CorePos.Y, rot + half + frac, spd,
                        BulletKind.Scale, 2.3, AlbedoCyan);
                }
            }

            // Phase 1：贤者之石绯金圣殿（反向 10 臂绯红弧刃 + 双侧烈金交叉飞刀）
            if (t % 18 == 9)
            {
                int beat = _beatB++;
                double rot = -beat * 0.19;
                for (int i = 0; i < 10; i++)
                {
                    SpawnPhase(manager, 1, CorePos.X, CorePos.Y, rot + i * Tau / 10.0,
                        2.23, BulletKind.Scale, 2.4, RubedoCrimson, turnRate: -0.0030, turnFrames: 72);
                }
                if (beat % 2 == 0)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double y = 110 + k * 140;
                        SpawnPhase(manager, 1, 10, y, 0.54, 2.43, BulletKind.Knife, 2.3, CitrinitasGold);
                        SpawnPhase(manager, 1, Width - 10, y, Math.PI - 0.54, 2.43, BulletKind.Knife, 2.3, CitrinitasGold);
                    }
                }
            }
        }

        private void RefreshGhostVisuals()
        {
            DimGhosts.Clear();
            for (int i = _bullets.Count - 1; i >= 0; i--)
            {
                PhaseBullet pb = _bullets[i];
                BulletEntity b = pb.Bullet;
                if (!b.Alive || b.CancelTimer > 0)
                {
                    _bullets.RemoveAt(i);
                    continue;
                }
                if (b.DrawnBySpell && b.Harmless)
                {
                    DimGhosts.Add(new GhostBulletVisual(
                        new((float)b.X, (float)b.Y), b.Angle, b.Kind, (float)b.VisualRadius, pb.VisualColor));
                }
            }
        }

        private void UpdateWaves()
        {
            for (int i = Waves.Count - 1; i >= 0; i--)
            {
                ToggleWave w = Waves[i];
                if (w.Age + 1 >= w.MaxAge)
                    Waves.RemoveAt(i);
                else
                    Waves[i] = w with { Age = w.Age + 1 };
            }
        }
    }

    internal static void ShensHiveMind(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not HiveMindState state)
            boss.ExtraPattern = state = new HiveMindState();
        state.Advance(boss, manager, t);
    }
}
