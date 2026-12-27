using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage5Spells
{
    private const double W = BossEntity.AreaWidth;
    private const double H = BossEntity.AreaHeight;
    private const double Center = W / 2;
    private const double Down = Math.PI / 2;
    private static readonly BulletColor GuardianColor = new(130, 235, 205);

    private static double Aim(double x, double y, double px, double py) => Math.Atan2(py - y, px - x);
    private static double Distance(double x, double y, double px, double py) =>
        Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));

    private static BulletEntity Fire(BulletManager bullets, double x, double y, double angle, double speed,
        BulletKind kind, double radius, BulletColor color, int life = 600)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, life);
        bullets.AddEnemyBullet(bullet);
        return bullet;
    }

    private static void Fan(BulletManager bullets, double x, double y, double angle, int count, double step,
        double speed, BulletKind kind, double radius, BulletColor color)
    {
        for (int i = 0; i < count; i++)
            Fire(bullets, x, y, angle + (i - (count - 1) * .5) * step, speed, kind, radius, color);
    }

    private static void Ring(BulletManager bullets, double x, double y, double angle, int count,
        double speed, BulletKind kind, double radius, BulletColor color, int life = 600)
    {
        for (int i = 0; i < count; i++)
            Fire(bullets, x, y, angle + i * Math.Tau / count, speed, kind, radius, color, life);
    }

    private static void Laser(BulletManager bullets, double x, double y, double angle,
        double speed, BulletColor color, int life) =>
        bullets.AddEnemyBullet(BulletEntity.CreateTravelingLaser(x, y, angle, speed, 3, color, life));

    private static void OrbitRing(BulletManager bullets, double x, double y, double angle, int count,
        BulletKind kind, double radius, BulletColor color, int life, double orbitRadius,
        double orbitSpeed, double grow, double releaseAt, double releaseSpeed)
    {
        for (int i = 0; i < count; i++)
        {
            double bearing = angle + i * Math.Tau / count;
            var bullet = Fire(bullets, x, y, bearing, 0, kind, radius, color, life);
            bullet.Orbiting = true;
            bullet.OrbitCenterX = x;
            bullet.OrbitCenterY = y;
            bullet.OrbitRadius = orbitRadius;
            bullet.OrbitAngle = bearing;
            bullet.OrbitSpeed = orbitSpeed;
            bullet.OrbitGrow = grow;
            bullet.OrbitBreak = releaseAt;
            bullet.OrbitBreakSpeed = releaseSpeed;
        }
    }

    internal static void Place(BossEntity boss, double x, double y)
    {
        boss.X = x;
        boss.Y = y;
        boss.MoveTo(x, y);
    }

    public static void ProfessorNonSpell(BossEntity boss, BulletManager bullets, int timer, double px, double py)
    {
        if (timer % 104 == 40)
            boss.CueGesture(.62);
        if (timer % 90 == 0)
            boss.MoveTo(Center + Math.Sin(timer * .013) * 170, 112 + Math.Sin(timer * .021) * 12);
        if (timer % 26 == 0)
            Fan(bullets, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 3, .22, 2.7, BulletKind.Circle, 3, boss.Color);
        if (timer % 52 == 0)
        {
            for (int i = 0; i < 12; i++)
                Fire(bullets, boss.X, boss.Y, timer * .035 + i * Math.Tau / 12, 1.7,
                    BulletKind.Rice, 2.5, new(120, 220, 160)).SlotOverride = "g01_00";
        }
    }

    public static void ThornNonSpell(BossEntity boss, BulletManager bullets, int timer, double px, double py)
    {
        if (timer % 44 == 0)
            boss.MoveTo(Center - Math.Sin(timer * .017) * 150, 106 + Math.Cos(timer * .023) * 14);
        if (timer % 17 == 0)
            Fan(bullets, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 5, .14, 2.9, BulletKind.Knife, 2.5, new(190, 110, 255));
        if (timer % 31 == 0)
            Fan(bullets, boss.X, boss.Y, Down, 2, 1.3, 2.4, BulletKind.Arrow, 3, new(160, 80, 240));
    }

    public static void LividNonSpell(BossEntity boss, BulletManager bullets, int timer, double px, double py)
    {
        if (timer % 124 == 50)
            boss.CueGesture(.62);
        if (timer % 62 == 0)
        {
            Place(boss, boss.Random.Uniform(110, W - 110), boss.Random.Uniform(95, 185));
            Ring(bullets, boss.X, boss.Y, timer * .02, 18, 2, BulletKind.Knife, 2.5, new(80, 210, 240));
        }
        if (timer % 20 == 0)
            Fan(bullets, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 2, .2, 3, BulletKind.Circle, 3, new(70, 200, 230));
    }

    private static void ScaleBurst(BossEntity boss, BulletManager bullets, double x, double y,
        double angle, int count, double step, double minSpeed, double maxSpeed, BulletColor color)
    {
        for (int i = 0; i < count; i++)
        {
            double speed = minSpeed == maxSpeed ? minSpeed : boss.Random.Uniform(minSpeed, maxSpeed);
            var bullet = Fire(bullets, x, y, angle + (i - (count - 1) * .5) * step,
                speed, BulletKind.Rice, 2.5, color);
            bullet.SlotOverride = "g01_00";
        }
    }

    internal sealed class ProfessorState(double x)
    {
        public double GiantX = x;
        public double GiantY;
        public readonly SpellTarget[] Guardians =
        [
            new(520, 12, new(80, 225, 185)),
            new(520, 12, new(80, 225, 185)),
            new(520, 12, new(80, 225, 185)),
        ];
        public readonly double[] Warnings = new double[5];
        public int WarningAge = -1;
    }

    internal sealed class SpellTarget(double hp, double radius, BulletColor color, BossEntity? livid = null) :
        ICombatTarget, Player.ISpellTarget
    {
        private double _hp = hp;
        public double MaxHp { get; } = hp;
        public double Hp => Math.Max(0, _hp);
        public bool Alive => _hp > 0;
        public double X { get; set; }
        public double Y { get; set; }
        public double Size => radius;
        public bool Attackable => Alive;
        public Hitbox Hitbox => Hitbox.Circle(X, Y, radius);
        public BulletColor FxColor => color;
        public bool TakeDamage(double damage, DamageSource source)
        {
            if (!Alive)
                return false;
            _hp -= damage * (livid?.SpellResistance ?? 1);
            if (!Alive && livid != null)
            {
                livid.Hp = Math.Min(livid.MaxHp, livid.Hp + livid.MaxHp * .1);
                return false;
            }
            return !Alive;
        }

        bool Player.ISpellTarget.TakeDamage(double damage) => TakeDamage(damage, DamageSource.Main);
    }

    public static void ProfessorExperiment(BossEntity boss, BulletManager bullets, int timer, double dt,
        double px, double py)
    {
        var state = (ProfessorState)(boss.Stage5Pattern ??= new ProfessorState(boss.X));
        if (timer % 100 == 0)
            boss.MoveTo(boss.Random.Uniform(180, W - 180), 128);
        state.GiantX = Math.Clamp(state.GiantX + (boss.X - state.GiantX) * Math.Min(1, dt * 7), 70, W - 70);
        state.GiantY = Math.Clamp(boss.Y - 76 + Math.Sin(timer * .055) * 9, 38, 220);
        if (timer >= 28 && timer % 17 == 0)
        {
            int count = 14 + timer / 210 % 3;
            ScaleBurst(boss, bullets, state.GiantX, state.GiantY, Down, count, 2.04 / (count - 1),
                1.45, 2.5, GuardianColor);
        }
        if (timer % 43 == 0)
            Ring(bullets, state.GiantX, state.GiantY, -timer * .037, 11, 1.55, BulletKind.Circle, 2.5, GuardianColor);

        for (int i = 0; i < state.Guardians.Length; i++)
        {
            SpellTarget guardian = state.Guardians[i];
            if (!guardian.Alive)
                continue;
            guardian.X = Math.Clamp(150 + i * 210 + Math.Sin((timer + i * 2.1 * 11) * .021) * 88, 42, W - 42);
            guardian.Y = Math.Clamp(205 + i * 14 + Math.Sin((timer + i * 2.1 * 17) * .033) * 24, 128, H - 70);
            if (timer >= 45 && (timer + i * 23) % 71 == 0)
                Fan(bullets, guardian.X, guardian.Y, Aim(guardian.X, guardian.Y, px, py), 2, .24, 2.35,
                    BulletKind.Circle, 2.5, guardian.FxColor);
        }

        if (timer < 34)
            return;
        int cycle = (timer - 34) % 170;
        state.WarningAge = cycle < 74 ? cycle : -1;
        if (cycle == 50)
            boss.CueGesture(.85);
        if (cycle == 0)
        {
            for (int i = 0; i < state.Warnings.Length; i++)
                state.Warnings[i] = Math.Clamp(90 + i * 125 + boss.Random.Uniform(-38, 38), 38, W - 38);
        }
        else if (cycle == 74)
        {
            foreach (double x in state.Warnings)
            {
                Laser(bullets, x, 8, Down, 12, GuardianColor, 120);
                Fan(bullets, x, H - 8, Down, 2, .84, 2, BulletKind.Rice, 2.5, GuardianColor);
            }
        }
    }

    private static readonly BulletColor SolarYellow = new(255, 232, 48);
    private static readonly BulletColor SolarRed = new(255, 42, 48);

    internal sealed class NuclearState
    {
        public int Timer;
        public double BaseRadius = 118.0;
        public double Pulse;
        public double Charge;
        public double Radius;
        public double SunRadius;
        public int NextWaveFrame = 30;
        public int WaveIndex;
        public readonly List<(int Start, int Duration, double StartR, double EndR, BulletColor Color)> Shockwaves = [];

        public void UpdateSun(int timer, int tier, double charge, bool erupted)
        {
            Timer = timer;
            Charge = charge;
            double targetBase = tier switch
            {
                0 => 118.0,
                1 => 148.0,
                _ => 178.0,
            };
            double delta = Math.Clamp(targetBase - BaseRadius, -0.45, 0.45);
            BaseRadius += delta;

            if (erupted)
            {
                Pulse = 12.0;
                Shockwaves.Add((timer, 34, Radius, Radius + 210.0, SolarYellow));
                Shockwaves.Add((timer, 44, Radius * 0.92, Radius + 280.0, SolarRed));
            }
            else if (charge > 0.0)
            {
                Pulse += Math.Clamp(-9.0 * charge - Pulse, -0.75, 0.75);
            }
            else
            {
                Pulse = Pulse > 0 ? Math.Max(0.0, Pulse - 0.38) : Math.Min(0.0, Pulse + 0.38);
            }

            Shockwaves.RemoveAll(w => timer >= w.Start + w.Duration);

            // CreateSun() 的白热内核停在 0.85 处，令 SunRadius = Radius / 0.85 使视觉白核边缘严格对齐判定半径
            double intro = Math.Min(1.0, timer / 45.0);
            Radius = Math.Max(40.0, (BaseRadius + Pulse) * intro);
            SunRadius = Radius / 0.85;
        }
    }

    /// <summary>
    /// Necron 一符 焚符「Nuclear Frenzy」：三阶太阳逐渐膨胀，慢速核球与高速日珥交错下压。
    /// 每轮 3/4/5 颗核球带光环散开，4/5/6 道弧形日珥从一侧依次扫出，下一轮反向。
    /// 三阶两翼的金色弧尖碰壁后折返一次。
    /// </summary>
    public static void NuclearFrenzy(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (NuclearState)(boss.Stage5Pattern ??= new NuclearState());
        boss.MoveTo(Center, 134.0 + Math.Sin(timer * 0.018) * 2.5);

        double hpProgress = Math.Clamp((1.0 - boss.Hp / Math.Max(1.0, boss.MaxHp)) / 0.5, 0.0, 1.0);
        double timeProgress = Math.Clamp((timer - 30) / 2100.0, 0.0, 1.0);
        double progress = Math.Max(hpProgress, timeProgress);
        int tier = progress < 0.36 ? 0 : (progress < 0.68 ? 1 : 2);

        const int chargeWindow = 24;
        int framesUntil = state.NextWaveFrame - timer;
        double charge = framesUntil is > 0 and <= chargeWindow
            ? 1.0 - (framesUntil - 1) / (double)chargeWindow
            : 0.0;

        if (framesUntil == 16)
            boss.CueGesture(.68);

        if (framesUntil is > 2 and <= chargeWindow && framesUntil % 4 == 0)
            EmitSolarImplosion(boss, bullets, state, tier, timer);

        bool erupted = timer == state.NextWaveFrame;
        state.UpdateSun(timer, tier, charge, erupted);

        if (!erupted)
            return;

        EmitSolarJudgmentWave(boss, bullets, state, tier, state.WaveIndex);
        state.WaveIndex++;
        state.NextWaveFrame += tier switch
        {
            0 => 102,
            1 => 94,
            _ => 86,
        };
    }

    private static void EmitSolarImplosion(BossEntity boss, BulletManager bullets,
        NuclearState state, int tier, int timer)
    {
        double cx = boss.X;
        double cy = boss.Y;
        double startR = state.Radius + 165.0 + (timer % 3) * 26.0;
        double coreStopR = Math.Max(36.0, state.Radius * 0.82);

        for (int i = 0; i < 6; i++)
        {
            double theta = timer * 0.19 + i * Math.Tau / 6.0;
            double sx = cx + Math.Cos(theta) * startR;
            double sy = cy + Math.Sin(theta) * startR;
            double inwardAngle = theta + Math.PI;
            BulletColor emberColor = (i + tier) % 2 == 0 ? SolarYellow : SolarRed;

            BulletEntity ember = Fire(bullets, sx, sy, inwardAngle, 0.0, BulletKind.Circle, 2.2, emberColor, life: 24);
            ember.Harmless = true;
            ember.IgnoreOffscreen = true;
            ember.AdditiveGlow = true;
            double baseTheta = theta;
            ember.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                {
                    b.OnUpdate = null;
                    return;
                }
                double p = b.Age / 22.0;
                if (p >= 1.0)
                {
                    b.Alive = false;
                    b.OnUpdate = null;
                    return;
                }
                double r = startR + (coreStopR - startR) * (p * p);
                double ang = baseTheta + p * 0.48;
                double nx = cx + Math.Cos(ang) * r;
                double ny = cy + Math.Sin(ang) * r;
                b.Vx = nx - b.X;
                b.Vy = ny - b.Y;
                double dx = nx - cx;
                double dy = ny - cy;
                if (dx * dx + dy * dy <= coreStopR * coreStopR)
                {
                    b.Alive = false;
                    b.OnUpdate = null;
                }
            };
        }
    }

    private static void EmitSolarJudgmentWave(BossEntity boss, BulletManager bullets,
        NuclearState state, int tier, int waveIndex)
    {
        const int formFrames = 20;
        const int orbLaunchAt = 48;

        double cx = boss.X;
        double cy = boss.Y;
        int orbCount = tier switch
        {
            0 => 3,
            1 => 4,
            _ => 5,
        };
        int escortCount = 6 + tier;
        int swirl = waveIndex % 2 == 0 ? 1 : -1;
        double phaseShift = swirl * 0.075;
        double spawnR = Math.Max(48.0, state.Radius + 4.0);
        double orbArcR = state.Radius + 54.0;

        // A. 巨型大玉核球王冠阵 + 环绕炽辉圆弹光环
        for (int i = 0; i < orbCount; i++)
        {
            double u = orbCount <= 1 ? 0.5 : i / (double)(orbCount - 1);
            double orbAngle = Down + (-0.82 + 1.64 * u) + phaseShift;
            double ox = cx + Math.Cos(orbAngle) * orbArcR;
            double oy = cy + Math.Sin(orbAngle) * orbArcR;
            double sx = cx + Math.Cos(orbAngle) * spawnR;
            double sy = cy + Math.Sin(orbAngle) * spawnR;
            BulletColor orbColor = (i + waveIndex) % 2 == 0 ? SolarRed : SolarYellow;

            SpawnJudgmentNode(bullets, sx, sy, ox, oy, formFrames, formFrames, orbLaunchAt,
                BulletKind.Big, 3.6, BulletKind.BigOrb, orbColor, null, 6.0,
                orbAngle, 0.36, 0.022, 1.65 + tier * 0.20, 0.0, 0, 0);

            for (int e = 0; e < escortCount; e++)
            {
                double haloA = orbAngle + e * Math.Tau / escortCount;
                double ex = ox + Math.Cos(haloA) * 36.0;
                double ey = oy + Math.Sin(haloA) * 36.0;
                double rel = Math.Atan2(Math.Sin(haloA - orbAngle), Math.Cos(haloA - orbAngle));
                int wingSign = rel >= 0 ? 1 : -1;
                double wingAngle = orbAngle + wingSign * (0.28 + Math.Abs(rel) * 0.32);

                bool upgradeMed = tier == 2 && (e == 0 || e == escortCount / 2);
                BulletKind escortKind = upgradeMed ? BulletKind.Big : BulletKind.Circle;
                string? escortSlot = upgradeMed ? "big24" : (e % 2 == 0 ? "g02_00" : null);
                double escortRadius = upgradeMed ? 3.4 : 2.6;
                BulletColor escortColor = e % 2 == 0 ? SolarYellow : SolarRed;

                SpawnJudgmentNode(bullets, sx, sy, ex, ey, formFrames, 22 + (e % 3) * 2, orbLaunchAt + 2,
                    BulletKind.Circle, 2.4, escortKind, escortColor, escortSlot, escortRadius,
                    wingAngle, 0.65, 0.048, 2.35 + tier * 0.22, -wingSign * 0.0028, 44, 0);
            }
        }

        // B. 日珥：沿局部圆弧等距排珠，红色弧根先亮，金色弧尖指向本轮横扫方向。
        const int beads = 10;
        const double arcRadius = 100.0;
        int flareCount = 4 + tier;
        for (int j = 0; j < flareCount; j++)
        {
            double offset = -0.82 + 1.64 * j / (flareCount - 1);
            double radial = Down + offset;
            double cos = Math.Cos(radial);
            double sin = Math.Sin(radial);
            double sx = cx + cos * spawnR;
            double sy = cy + sin * spawnR;
            bool flank = tier == 2 && (j == 0 || j == flareCount - 1);

            // 同一条弧共用速度和转向，飞至底部仍保持弧形。相邻弧错开四帧启动。
            int order = swirl > 0 ? j : flareCount - 1 - j;
            int launchAt = 38 + order * 4;
            double heading = Down + offset * 0.44 - swirl * 0.08;
            for (int k = 0; k < beads; k++)
            {
                double a = k * 0.16;
                double r = state.Radius + 30.0 + arcRadius * Math.Sin(a);
                double tangent = swirl * arcRadius * (0.56 - Math.Cos(a));
                double tx = cx + cos * r - sin * tangent;
                double ty = cy + sin * r + cos * tangent;
                bool tip = k >= beads - 3;
                SpawnJudgmentNode(bullets, sx, sy, tx, ty, formFrames, formFrames + k, launchAt,
                    BulletKind.Circle, 2.4, BulletKind.Circle, tip ? SolarYellow : SolarRed, "g02_00", 2.7,
                    heading, 0.85, 0.095, 3.15 + tier * 0.40, swirl * 0.0065, 40, flank && tip ? 1 : 0);
            }
        }
    }

    private static void SpawnJudgmentNode(BulletManager bullets, double sx, double sy, double tx, double ty,
        int formFrames, int igniteAt, int launchAt, BulletKind initialKind, double initialRadius,
        BulletKind armedKind, BulletColor armedColor, string? armedSlot, double armedRadius,
        double releaseAngle, double startSpeed, double accel, double maxSpeed,
        double turnRate, int turnFrames, int bounceLeft)
    {
        double dx = tx - sx;
        double dy = ty - sy;
        double initAngle = dx * dx + dy * dy > 1e-8 ? Math.Atan2(dy, dx) : releaseAngle;

        BulletEntity bullet = Fire(bullets, sx, sy, initAngle, 0.0, initialKind, initialRadius, SolarYellow, life: 580);
        bullet.IgnoreOffscreen = true;
        bullet.AdditiveGlow = true;
        bullet.OnUpdate = (b, _, _, _) =>
        {
            if (!b.Alive || b.CancelTimer > 0)
            {
                b.OnUpdate = null;
                return;
            }

            if (b.Age < formFrames)
            {
                double p = b.Age / (double)formFrames;
                double e = 1.0 - (1.0 - p) * (1.0 - p) * (1.0 - p);
                double nx = sx + dx * e;
                double ny = sy + dy * e;
                b.Vx = nx - b.X;
                b.Vy = ny - b.Y;
                if (b.Vx * b.Vx + b.Vy * b.Vy > 1e-8)
                    b.Angle = Math.Atan2(b.Vy, b.Vx);
            }
            else if (b.Age == formFrames)
            {
                b.X = tx;
                b.Y = ty;
                b.Vx = 0.0;
                b.Vy = 0.0;
            }

            if (b.Age == igniteAt)
            {
                b.Angle = releaseAngle;
                b.Kind = armedKind;
                b.Radius = armedRadius;
                b.CollisionRadius = BulletEntity.HitboxRadius(armedKind, armedRadius, b.SizeScale);
                b.SlotOverride = armedSlot;
                b.Color = armedColor;
            }
            else if (b.Age == launchAt)
            {
                b.SetVelocity(releaseAngle, startSpeed);
                b.Accel = accel;
                b.MaxSpeed = maxSpeed;
                b.TurnRate = turnRate;
                b.TurnFrames = turnFrames;
                if (bounceLeft > 0)
                {
                    b.BounceLeft = bounceLeft;
                    b.BounceBottom = false;
                    b.BounceMargin = 10.0;
                    b.BounceSpeedScale = 0.88;
                }
            }
            else if (b.Age == launchAt + 40)
            {
                b.IgnoreOffscreen = false;
                b.OnUpdate = null;
            }
        };
    }

    // 十字扫射以日轮为中心，末端与场边之间保留供玩家绕行的弧形通路。
    internal sealed class FrenzyState
    {
        public const int PulsePeriod = 28, PulseCount = 24;
        // 三次核爆环为一轮。余烬短促喷发，给横穿激光的玩家留下换位时间。
        private const int EmberPeriod = PulsePeriod * 3;
        private const int EmberBatchCount = 9, EmberBatchInterval = 2;
        public const int WarningFrames = 45, SweepFrames = 240;
        private const int RampFrames = 18;
        public const double BeamWidth = 10;
        public const double BeamExtent = 468;
        private const int BeamPeriod = WarningFrames + SweepFrames;

        public int Frame;
        public double Radius = 70;
        public readonly List<BulletEntity> Beams = new(4);
        public int PulseStep => Frame % PulsePeriod;
        public int EmberStep => Frame % EmberPeriod;
        public bool EmitEmbers => EmberStep < EmberBatchCount * EmberBatchInterval && EmberStep % EmberBatchInterval == 0;
        public int BeamStep => Frame % BeamPeriod;
        public double BeamReach => LaserMotion.Reach(BeamStep - WarningFrames, SweepFrames, RampFrames);
        public double PulseAngle(int waveOffset = 0) =>
            ((Frame / PulsePeriod + waveOffset) * 17 % 360) * Math.PI / 180;
        public double BeamAngle
        {
            get
            {
                // 伸出和收回时保持方向，完整展开后在 45° 和 -15° 之间往复。
                double t = LaserMotion.Ease((BeamStep - WarningFrames + 1.0 - RampFrames)
                    / (SweepFrames - 2 * RampFrames));
                return (45 - 60 * (Frame / BeamPeriod % 2 == 0 ? t : 1 - t)) * Math.PI / 180;
            }
        }

        public void OnHit() => Radius = Math.Max(50, Radius - .75);

        public void ExtinguishBeams()
        {
            foreach (var beam in Beams)
                beam.Alive = false;
            Beams.Clear();
        }
    }

    public static void NecronFrenzy(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        if (boss.Stage5Pattern is not FrenzyState state)
        {
            boss.Stage5Pattern = state = new FrenzyState();
            Place(boss, Center, 120);
            boss.CueGesture(.9, special: true);
        }

        state.Frame = timer - 1;
        state.Radius = Math.Min(165, state.Radius + .40);
        if (state.PulseStep == 0)
            EmitFrenzyPulse(boss, bullets, state);
        if (state.EmitEmbers)
            EmitFrenzyEmbers(boss, bullets, state);

        UpdateFrenzyCross(boss, bullets, state);
    }

    private static void EmitFrenzyPulse(BossEntity boss, BulletManager bullets, FrenzyState state)
    {
        for (int i = 0; i < FrenzyState.PulseCount; i++)
        {
            double angle = state.PulseAngle() + i * Math.Tau / FrenzyState.PulseCount;
            bool gold = i % 2 == 0;
            var orb = Fire(bullets, boss.X + state.Radius * Math.Cos(angle), boss.Y + state.Radius * Math.Sin(angle),
                angle, 3, BulletKind.Big, 5, gold ? SolarYellow : SolarRed);
            orb.SlotOverride = gold ? "big30" : "big25";
            orb.SpriteSize = 32;
            orb.AdditiveGlow = true;
            orb.Brake = .015;
            orb.BrakeFloor = 1.6;
        }
    }

    private static void EmitFrenzyEmbers(BossEntity boss, BulletManager bullets, FrenzyState state)
    {
        // 沿下半圈分区抖动，避免随机点全挤在一侧。
        var random = boss.Random;
        double drift = .24 * Math.Sin(state.Frame * .057);
        for (int sector = -2; sector <= 2; sector++)
        {
            double angle = Down + sector * .72 + drift + random.Uniform(-.31, .31);
            double x = boss.X + state.Radius * Math.Cos(angle);
            double y = boss.Y + state.Radius * Math.Sin(angle);
            // 同一喷口两侧各甩出一颗，先走短弧，再以不同速度穿过减速的大弹。
            for (int side = -1; side <= 1; side += 2)
            {
                double spread = side * random.Uniform(.5, 1.18);
                var ember = Fire(bullets, x, y, angle + spread, random.Uniform(2.5, 3.7),
                    BulletKind.Dot, 2, new(136, 24, 22));
                ember.CollisionRadius = 2;
                ember.TurnFrames = (int)random.Uniform(20, 37);
                ember.TurnRate = -spread * random.Uniform(.32, .78) / ember.TurnFrames;
                ember.Accel = .055;
                ember.MaxSpeed = random.Uniform(4, 5.2);
            }
        }
    }

    private static void UpdateFrenzyCross(BossEntity boss, BulletManager bullets, FrenzyState state)
    {
        if (state.BeamStep == 0)
            state.ExtinguishBeams();
        if (state.BeamStep < FrenzyState.WarningFrames)
            return;

        // 只在预告结束时创建实体。Bomb 消掉的光束在本轮内不再生成。
        if (state.BeamStep == FrenzyState.WarningFrames)
        {
            for (int i = 0; i < 4; i++)
            {
                var beam = Fire(bullets, boss.X, boss.Y, 0, 0, BulletKind.Beam,
                    FrenzyState.BeamWidth / 2, LightningColor, FrenzyState.SweepFrames);
                beam.SlotOverride = "g00_08";
                state.Beams.Add(beam);
            }
        }
        for (int i = 0; i < state.Beams.Count; i++)
        {
            var beam = state.Beams[i];
            if (!beam.Alive || beam.CancelTimer > 0)
                continue;
            beam.Angle = state.BeamAngle + i * Math.PI / 2;
            double length = BulletEntity.RayRectExitDistance(
                beam.X, beam.Y, Math.Cos(beam.Angle), Math.Sin(beam.Angle));
            LaserMotion.SetBeam(beam, Math.Min(length, FrenzyState.BeamExtent), state.BeamReach);
        }
    }
}
