using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;

namespace TouhouTransfered.Core.Boss;

/// <summary>The Watcher and Bonzo patterns from the Python Stage 3 timeline.</summary>
public static class Stage3Spells
{
    private const double Down = Math.PI / 2;
    private const double Center = BulletManager.AreaWidth / 2;
    private const string SummoningFolder = "backgrounds/stage3/Watcher_summonings/";
    private static readonly BulletColor WatcherCrimson = new(236, 52, 62);
    private static readonly BulletColor WatcherEmerald = new(48, 224, 96);
    private static readonly BulletColor WatcherCyan = new(46, 224, 240);
    private static readonly BulletColor WatcherBone = new(242, 240, 236);
    private static readonly (double X, double Y, string Sprite)[] GallerySlots =
    {
        (88.0, 152.0, SummoningFolder + "Skull.png"),
        (204.0, 92.0, SummoningFolder + "Frost.png"),
        (372.0, 92.0, SummoningFolder + "Flamer.png"),
        (488.0, 152.0, SummoningFolder + "Vader.png"),
    };
    private static readonly BulletColor[] BalloonColors =
    {
        new(235, 90, 130), new(90, 200, 220), new(235, 200, 90),
        new(150, 230, 120), new(180, 140, 235), new(245, 165, 70),
    };
    private static readonly BulletColor[] ShowtimeColors =
    {
        new(255, 90, 120), new(90, 210, 235), new(255, 205, 90), new(150, 235, 125),
        new(190, 135, 245), new(250, 160, 75), new(235, 120, 205), new(125, 225, 190),
    };
    private static readonly (int Frames, double Speed)[] ShowtimeSpin =
    {
        (150, 0.06), (120, 0.16), (150, 0.03), (110, 0.22), (130, 0.09),
    };

    public enum FigureKind { Exhibit }
    public enum FigurePhase { Active, Summoning, Dying, Reviving }

    public sealed class Figure
    {
        public FigureKind Kind;
        public FigurePhase Phase;
        public string? Sprite;
        public double X, Y, Height;
        public BulletColor Color;
        public double Opacity = 1;
        public bool Warning;
        public double Health;
    }

    internal sealed class State
    {
        public readonly List<Figure> Figures = new();
        public ExhibitionState? Exhibition;
        public RevivalState? Revival;
        public DreadlordState? Dreadlord;
        public IllusionState? Illusion;
    }

    public readonly record struct ExhibitionPedestal(double X, double Y, string Sprite, bool Active, double Charge, BulletColor Accent);
    public readonly record struct ExhibitionTether(double X0, double Y0, double X1, double Y1, double Charge);
    public readonly record struct ExhibitionFoldHint(double X, double Y, double Angle, double Progress);
    public readonly record struct ExhibitionIrisTelegraph(double X, double Y, double Progress, double Spin, bool Safe);
    public readonly record struct ExhibitionFlash(double X, double Y, double Progress, BulletColor Color);

    public sealed class ExhibitionVisual
    {
        public readonly List<ExhibitionPedestal> Pedestals = new();
        public readonly List<ExhibitionTether> Tethers = new();
        public readonly List<ExhibitionFoldHint> FoldHints = new();
        public readonly List<ExhibitionIrisTelegraph> Telegraphs = new();
        public readonly List<ExhibitionFlash> Flashes = new();
    }

    internal sealed class ExhibitionLance
    {
        public required BulletEntity Bullet;
        public double FoldAngle;
        public bool Holding;
    }

    internal sealed class ExhibitionEyeOrb
    {
        public required BulletEntity Bullet;
        public double TargetX;
        public double TargetY;
        public int TravelFrames;
        public int Age;
        public bool Armed;
        public int ArmTimer;
        public bool SafeToBloom = true;
        public double PhaseOffset;
    }

    internal sealed class ExhibitionState
    {
        public readonly ExhibitionVisual Visual = new();
        public readonly List<ExhibitionLance> Lances = new();
        public readonly List<ExhibitionEyeOrb> EyeOrbs = new();
        public readonly List<(double X, double Y, int Age, BulletColor Color)> Flashes = new();
        public int WaveIndex;
        public int WaveStart = 1;
        public bool Phase2;
        public bool WavePhase2;
    }

    public static ExhibitionVisual? ExhibitionFx(BossEntity boss) => boss.Stage3Pattern?.Exhibition?.Visual;

    public readonly record struct RevivalGrave(double X, double Y, double Progress, double Spin, bool Safe);
    public readonly record struct RevivalBurst(double X, double Y, double Progress);

    public sealed class RevivalVisual
    {
        public readonly List<RevivalGrave> Graves = new();
        public readonly List<RevivalBurst> Bursts = new();
    }

    internal sealed class RevivalSeed
    {
        public required BulletEntity Bullet;
        public double TargetX;
        public double TargetY;
        public int TravelFrames;
        public int Age;
        public bool Planted;
        public bool SafeToRevive = true;
    }

    internal sealed class RevivalState
    {
        public readonly RevivalVisual Visual = new();
        public readonly List<RevivalSeed> Seeds = new();
        public readonly List<(double X, double Y, int Age)> Bursts = new();
        public int WaveIndex;
        public int WaveStart = 1;
        public int RainBeat;
        public bool Phase2;
        public bool WavePhase2;
    }

    public static RevivalVisual? RevivalFx(BossEntity boss) => boss.Stage3Pattern?.Revival?.Visual;

    public readonly record struct IllusionPhantom(double X, double Y, double Alpha, double Spin, BulletColor Accent);
    public readonly record struct IllusionMirrorAxis(double X, double Energy, double Pulse, BulletColor Accent);
    public readonly record struct IllusionFoldHint(double X, double Y, double Angle, double Progress, BulletColor Color);
    public readonly record struct IllusionFlash(double X, double Y, double Progress, BulletColor Color);

    public sealed class IllusionVisual
    {
        public IllusionMirrorAxis? Axis;
        public readonly List<IllusionPhantom> Phantoms = new();
        public readonly List<IllusionFoldHint> FoldHints = new();
        public readonly List<IllusionFlash> Flashes = new();
    }

    internal sealed class IllusionRibbonBullet
    {
        public required BulletEntity Bullet;
        public int ColorIndex;
        public double FoldAngle;
        public bool Folding;
    }

    internal sealed class IllusionState
    {
        public readonly IllusionVisual Visual = new();
        public readonly List<IllusionRibbonBullet> Ribbons = new();
        public readonly List<(double X, double Y, int Age, BulletColor Color)> Flashes = new();
        public int WaveIndex;
        public int WaveStart = 1;
        public int ColorCursor;
        public bool Phase2;
        public bool WavePhase2;
        public double LeftX = 132.0;
        public double RightX = BulletManager.AreaWidth - 132.0;
        public double WingY = 132.0;
        public int AxisPulseAge = 99;
    }

    public static IllusionVisual? IllusionFx(BossEntity boss) => boss.Stage3Pattern?.Illusion?.Visual;

    public readonly record struct DreadlordSigil(double X, double Y, double Alpha, double Rotation, double Charge);
    public readonly record struct DreadlordTelegraph(double X, double Y, double Progress, double Rotation, bool Heavy);
    public readonly record struct DreadlordRipple(double X, double Y, double Progress, bool Heavy);
    public readonly record struct DreadlordTrail(double X, double Y, double Alpha, bool Heavy);

    public sealed class DreadlordVisual
    {
        public readonly List<DreadlordSigil> Sigils = new();
        public readonly List<DreadlordTelegraph> Telegraphs = new();
        public readonly List<DreadlordRipple> Ripples = new();
        public readonly List<DreadlordTrail> Trails = new();
    }

    internal sealed class DreadlordState
    {
        public readonly DreadlordVisual Visual = new();
        public readonly List<DreadlordSkull> Skulls = new();
        public readonly List<(double X, double Y, int Age, bool Heavy)> Ripples = new();
        public readonly List<(double X, double Y, double Alpha, bool Heavy)> Trails = new();
        public int WaveIndex;
        public int WaveStart = 1;
        public int ShotSerial;
        public bool Phase2;
        public bool WavePhase2;
        public double AnchorX = Center;
        public double AnchorY = 118;
    }

    internal sealed class DreadlordSkull
    {
        public required BulletEntity Bullet;
        public double Heading;
        public double ArmDistance;
        public double Traveled;
        public bool Arming;
        public int ArmTimer;
        public int TrailTick;
        public int Parity;
        public bool Heavy;
    }

    public static DreadlordVisual? DreadlordFx(BossEntity boss) => boss.Stage3Pattern?.Dreadlord?.Visual;

    public static IReadOnlyList<Figure> Figures(BossEntity boss) =>
        boss.Stage3Pattern?.Figures ?? (IReadOnlyList<Figure>)Array.Empty<Figure>();

    private static BulletEntity Shot(BulletManager manager, double x, double y, double angle,
                                     double speed, BulletKind kind, double radius, BulletColor color,
                                     int lifetime = 600, bool harmless = false)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, lifetime);
        bullet.Harmless = harmless;
        manager.AddEnemyBullet(bullet);
        return bullet;
    }

    private const int GazePeriod = 72;
    internal const int GazeLength = 430;
    private static double GazeAngle(int timer) => timer * .035;

    internal static double? GazeWarning(BossEntity boss)
    {
        if (boss.Phase != BossPhase.NonSpell || boss.NonSpellFunc != WatcherGaze)
            return null;
        int remaining = GazePeriod - boss.NonSpellTimer % GazePeriod;
        return remaining <= 18 ? GazeAngle(boss.NonSpellTimer + remaining) : null;
    }

    private static void GazeBeam(BulletManager manager, double x, double y, double angle)
    {
        const int frames = 26;
        BulletEntity beam = Shot(manager, x, y, angle, 0, BulletKind.Beam, 3, new(110, 215, 230), frames - 1);
        beam.Angle = angle;
        beam.SlotOverride = "g00_06";
        LaserMotion.SetBeam(beam, GazeLength, LaserMotion.Reach(0, frames, 8));
        beam.OnUpdate = static (b, _, _, _) => LaserMotion.SetBeam(b, GazeLength, LaserMotion.Reach(b.Age, frames, 8));
    }

    public static void WatcherGaze(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        boss.TargetY = 112 + Math.Sin(timer * 0.012) * 5;
        if (timer % 26 == 0)
        {
            for (int arm = 0; arm < 3; arm++)
            {
                double a = timer * 0.055 + arm * Math.Tau / 3;
                Shot(manager, boss.X, boss.Y, a - 0.09, 2.5, BulletKind.Arrow, 2.6, new(120, 220, 235));
                Shot(manager, boss.X, boss.Y, a + 0.09, 2.05, BulletKind.Rice, 2.2, new(155, 95, 220));
            }
        }
        if (timer % 150 == 0)
        {
            for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < 13; i++)
            {
                double a = timer * 0.02 + ring * Math.PI / 13 + i * Math.Tau / 13;
                BulletEntity bullet = Shot(manager, boss.X, boss.Y, a, 1.7, BulletKind.Circle, 2.4,
                    ring == 0 ? new(96, 216, 208) : new(150, 116, 188));
                bullet.WobbleAmp = 8;
                bullet.WobbleFreq = 0.04;
            }
        }
        if (timer % GazePeriod == 0)
        {
            GazeBeam(manager, boss.X, boss.Y, GazeAngle(timer));
            GazeBeam(manager, boss.X, boss.Y, GazeAngle(timer) + Math.PI);
        }
        if (timer % 60 == 0)
        {
            double x = Math.Clamp(boss.X + boss.Random.Uniform(-75, 75), 70, BulletManager.AreaWidth - 70);
            for (int i = 0; i < 2; i++)
            {
                BulletEntity bullet = Shot(manager, x + i * 22, -14, Down, boss.Random.Uniform(1.9, 2.6),
                    BulletKind.Circle, 2.3, new(150, 205, 110));
                bullet.WobbleAmp = 16;
                bullet.WobbleFreq = 0.03;
            }
        }
    }

    /// <summary>
    /// 3面道中 The Watcher 符卡：展符「Undead Exhibition」。
    /// 取消 Watcher 本体散弹副轴，全部弹幕由四尊亡灵展品轮番演绎：
    /// 偶幕外翼（Skull &amp; Vader）挥出限时弯刀骨镰、羽翼箭翎与墙反光玉；
    /// 奇幕内龛（Frost &amp; Flamer）发射刹停折射寒霜长枪与双尊抛物线冥火；
    /// 并由当幕主展品联手投影中场翠瞳蓄爆五瓣花绽放。
    /// 零自机狙扇形、零无脑均匀圆环、全原色图集弹、全预警且支持 Bomb 安全打断。
    /// </summary>
    public static void UndeadExhibition(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage3Pattern ??= new State();
        ExhibitionState ex = state.Exhibition ??= new ExhibitionState();

        if (timer == 1)
        {
            ex.WaveIndex = 0;
            ex.WaveStart = 1;
            ex.Phase2 = false;
            ex.WavePhase2 = false;
            ex.Lances.Clear();
            ex.EyeOrbs.Clear();
            ex.Flashes.Clear();
        }

        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double spellProgress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (spellProgress >= 0.5 || ex.WaveIndex >= 2)
            ex.Phase2 = true;

        int cycle = ex.WavePhase2 ? 150 : 168;
        int local = timer - ex.WaveStart;
        if (local >= cycle)
        {
            ex.WaveIndex++;
            ex.WaveStart = timer;
            ex.WavePhase2 = ex.Phase2;
            local = 0;
        }

        boss.TargetX = Center + Math.Sin(timer * 0.017) * 26.0;
        boss.TargetY = 122.0 + Math.Cos(timer * 0.023) * 5.0;

        bool outerAct = ex.WaveIndex % 2 == 0;
        const int warmUp = 28;

        // ---- 主轴：四尊亡灵展品按偶/奇幕轮演（Watcher 只负责引导注视连线，不发无关散弹）----
        if (outerAct)
        {
            // 偶幕外翼（Skull & Vader）：5 拍内弯骨镰 + 3 拍外展羽箭 + 墙反翠绿光玉
            if (local is >= warmUp and <= warmUp + 24 && (local - warmUp) % 6 == 0)
            {
                int beat = (local - warmUp) / 6;
                FireGalleryWingScythe(manager, timer, beat, 5, ex.WavePhase2);
            }
            if (local is >= warmUp + 30 and <= warmUp + 42 && (local - warmUp - 30) % 6 == 0)
            {
                int beat = (local - warmUp - 30) / 6;
                FireGalleryOuterPlume(manager, timer, beat, 3, ex.WavePhase2);
            }
            if (local == 66 || (ex.WavePhase2 && local == 84))
                FireGalleryReboundOrbs(manager, ex, timer, secondBeat: local > 70);
        }
        else
        {
            // 奇幕内龛（Frost & Flamer）：两轮延迟折射寒霜长枪 + 展品双尊抛物线冥火
            if (local == warmUp || local == warmUp + 22)
                FireGalleryFrostLances(manager, ex, timer, secondBeat: local > warmUp);
            if (local == warmUp + 36)
                FireGalleryEmberArcs(manager, timer, ex.WavePhase2);
        }

        // 展品联手投影中场翠瞳五瓣花绽放
        int eyeFrame = ex.WavePhase2 ? 84 : 92;
        if (local == eyeFrame)
            LaunchExhibitionEyeOrbs(manager, ex, timer, outerAct);

        UpdateExhibitionLances(ex);
        UpdateExhibitionEyeOrbs(manager, ex, px, py);
        RebuildExhibitionVisuals(boss, ex, timer, local, warmUp, outerAct);
    }

    private static (double X, double Y) GalleryPedestalPos(int index, int timer)
    {
        var slot = GallerySlots[index];
        double bob = Math.Sin(timer * 0.032 + index * 1.35) * 4.0;
        return (slot.X, slot.Y + bob);
    }

    private static void FireGalleryWingScythe(BulletManager manager, int timer, int beat, int total, bool phase2)
    {
        (double lx, double ly) = GalleryPedestalPos(0, timer);
        (double rx, double ry) = GalleryPedestalPos(3, timer);
        double t = total <= 1 ? 0.0 : beat / (double)(total - 1);
        double angleOffset = 0.68 - t * 0.42;
        double speed = (phase2 ? 2.12 : 1.94) + t * 0.78;
        const double turn = 0.0056;
        const int turnFrames = 44;

        BulletEntity leftKnife = Shot(manager, lx, ly, Down - angleOffset, speed,
            BulletKind.Knife, 2.5, WatcherBone, lifetime: 460);
        leftKnife.TurnRate = turn;
        leftKnife.TurnFrames = turnFrames;

        BulletEntity rightKnife = Shot(manager, rx, ry, Down + angleOffset, speed,
            BulletKind.Knife, 2.5, WatcherBone, lifetime: 460);
        rightKnife.TurnRate = -turn;
        rightKnife.TurnFrames = turnFrames;

        if (beat == 0 || beat == total - 1)
        {
            double rimSpeed = speed - 0.14;
            BulletEntity leftRing = Shot(manager, lx, ly, Down - angleOffset - 0.07, rimSpeed,
                BulletKind.Circle, 2.8, WatcherCrimson, lifetime: 480);
            leftRing.SlotOverride = "g02_00";
            leftRing.TurnRate = turn * 0.85;
            leftRing.TurnFrames = turnFrames;

            BulletEntity rightRing = Shot(manager, rx, ry, Down + angleOffset + 0.07, rimSpeed,
                BulletKind.Circle, 2.8, WatcherCrimson, lifetime: 480);
            rightRing.SlotOverride = "g02_00";
            rightRing.TurnRate = -turn * 0.85;
            rightRing.TurnFrames = turnFrames;
        }
    }

    private static void FireGalleryReboundOrbs(BulletManager manager, ExhibitionState ex, int timer, bool secondBeat)
    {
        (double lx, double ly) = GalleryPedestalPos(0, timer);
        (double rx, double ry) = GalleryPedestalPos(3, timer);
        double tilt = secondBeat ? 0.82 : 0.96;
        double speed = ex.WavePhase2 ? 3.20 : 2.98;

        for (int side = -1; side <= 1; side += 2)
        {
            double ox = side < 0 ? lx : rx;
            double oy = side < 0 ? ly : ry;
            // 左翼射向左墙、右翼射向右墙，反弹后斜穿下半场封住底角
            double angle = Down - side * tilt;
            BulletEntity orb = Shot(manager, ox, oy, angle, speed,
                BulletKind.Big, 4.4, WatcherEmerald, lifetime: 520);
            orb.SlotOverride = "big24";
            orb.BounceLeft = 1;
            orb.BounceBottom = false;
            orb.BounceMargin = 10.0;
            orb.BounceSpeedScale = 0.86;
            orb.OnUpdate = (b, _, _, _) =>
            {
                if (b.BounceLeft == 0)
                {
                    b.Color = WatcherCrimson;
                    b.OnUpdate = null;
                    ex.Flashes.Add((b.X, b.Y, 0, WatcherCrimson));
                }
            };
        }
    }

    private static void FireGalleryFrostLances(BulletManager manager, ExhibitionState ex, int timer, bool secondBeat)
    {
        (double lx, double ly) = GalleryPedestalPos(1, timer);
        (double rx, double ry) = GalleryPedestalPos(2, timer);
        int count = ex.WavePhase2 ? 5 : 4;
        double baseSpeed = ex.WavePhase2 ? 2.68 : 2.50;
        double foldBias = secondBeat ? 0.44 : 0.30;

        for (int i = 0; i < count; i++)
        {
            double t = count <= 1 ? 0.0 : i / (double)(count - 1);
            double spread = 0.14 + t * 0.60;
            double speed = baseSpeed + t * 0.44;
            double foldSpread = (t - 0.5) * 0.28;

            BulletEntity left = Shot(manager, lx, ly, Down + spread, speed,
                BulletKind.Arrow, 2.4, WatcherCyan, lifetime: 500);
            left.Brake = 0.044;
            left.BrakeFloor = 0.18;
            ex.Lances.Add(new ExhibitionLance
            {
                Bullet = left,
                FoldAngle = Down - foldBias + foldSpread,
            });

            BulletEntity right = Shot(manager, rx, ry, Down - spread, speed,
                BulletKind.Arrow, 2.4, WatcherCyan, lifetime: 500);
            right.Brake = 0.044;
            right.BrakeFloor = 0.18;
            ex.Lances.Add(new ExhibitionLance
            {
                Bullet = right,
                FoldAngle = Down + foldBias - foldSpread,
            });
        }
    }

    private static void FireGalleryOuterPlume(BulletManager manager, int timer, int beat, int total, bool phase2)
    {
        (double lx, double ly) = GalleryPedestalPos(0, timer);
        (double rx, double ry) = GalleryPedestalPos(3, timer);
        double t = total <= 1 ? 0.0 : beat / (double)(total - 1);
        double outward = 0.22 + t * 0.26;
        double speed = (phase2 ? 2.28 : 2.10) + t * 0.35;
        const double turn = -0.0052;
        const int turnFrames = 46;

        BulletEntity leftArrow = Shot(manager, lx, ly, Down + outward, speed,
            BulletKind.Arrow, 2.4, WatcherBone, lifetime: 460);
        leftArrow.TurnRate = turn;
        leftArrow.TurnFrames = turnFrames;

        BulletEntity rightArrow = Shot(manager, rx, ry, Down - outward, speed,
            BulletKind.Arrow, 2.4, WatcherBone, lifetime: 460);
        rightArrow.TurnRate = -turn;
        rightArrow.TurnFrames = turnFrames;
    }

    private static void FireGalleryEmberArcs(BulletManager manager, int timer, bool phase2)
    {
        (double lx, double ly) = GalleryPedestalPos(1, timer);
        (double rx, double ry) = GalleryPedestalPos(2, timer);
        int pairs = phase2 ? 3 : 2;

        for (int i = 0; i < pairs; i++)
        {
            double t = pairs <= 1 ? 0.0 : i / (double)(pairs - 1);
            double vxMag = 0.72 + t * 1.15;
            double vy = -1.62 - t * 0.38;
            double speed = Math.Sqrt(vxMag * vxMag + vy * vy);

            for (int side = -1; side <= 1; side += 2)
            {
                double ox = side < 0 ? lx : rx;
                double oy = side < 0 ? ly : ry;
                double angle = Math.Atan2(vy, vxMag * side);
                BulletEntity ember = Shot(manager, ox, oy, angle, speed,
                    BulletKind.Rice, 2.4, WatcherCrimson, lifetime: 460);
                ember.Ay = 2.85;
                ember.OnUpdate = static (b, _, _, _) => b.Angle = Math.Atan2(b.Vy, b.Vx);
            }
        }
    }

    private static void LaunchExhibitionEyeOrbs(BulletManager manager, ExhibitionState ex, int timer, bool outerAct)
    {
        (double lx, double ly) = GalleryPedestalPos(outerAct ? 0 : 1, timer);
        (double rx, double ry) = GalleryPedestalPos(outerAct ? 3 : 2, timer);
        double span = outerAct ? 116.0 : 80.0;
        double targetY = outerAct ? 236.0 : 254.0;
        const int travel = 34;

        for (int side = -1; side <= 1; side += 2)
        {
            double ox = side < 0 ? lx : rx;
            double oy = side < 0 ? ly : ry;
            double tx = Center + side * span;
            double dx = tx - ox;
            double dy = targetY - oy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double angle = Math.Atan2(dy, dx);
            BulletEntity orb = Shot(manager, ox, oy, angle, dist / travel,
                BulletKind.Big, 4.5, WatcherEmerald, lifetime: 260);
            orb.SlotOverride = "big24";
            ex.EyeOrbs.Add(new ExhibitionEyeOrb
            {
                Bullet = orb,
                TargetX = tx,
                TargetY = targetY,
                TravelFrames = travel,
                PhaseOffset = side < 0 ? 0.0 : Math.PI / 5.0,
            });
        }
    }

    private static void UpdateExhibitionLances(ExhibitionState ex)
    {
        const int holdStart = 44;
        const int foldFrame = 62;
        double cruiseSpeed = ex.WavePhase2 ? 2.65 : 2.38;

        for (int i = ex.Lances.Count - 1; i >= 0; i--)
        {
            ExhibitionLance lance = ex.Lances[i];
            BulletEntity b = lance.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                ex.Lances.RemoveAt(i);
                continue;
            }

            if (!lance.Holding && b.Age >= holdStart)
            {
                if (b.Y > 430.0)
                {
                    ex.Lances.RemoveAt(i);
                    continue;
                }
                lance.Holding = true;
                b.Brake = 0.0;
            }

            if (!lance.Holding)
                continue;

            if (b.Age < foldFrame)
            {
                b.Vx *= 0.78;
                b.Vy *= 0.78;
            }
            else
            {
                b.Color = WatcherEmerald;
                b.SetVelocity(lance.FoldAngle, 0.95);
                b.Accel = 0.030;
                b.MaxSpeed = cruiseSpeed;
                ex.Flashes.Add((b.X, b.Y, 0, WatcherEmerald));
                ex.Lances.RemoveAt(i);
            }
        }
    }

    private static void UpdateExhibitionEyeOrbs(BulletManager manager, ExhibitionState ex, double px, double py)
    {
        const int armDuration = 24;
        const double safeRadiusSq = 84.0 * 84.0;

        for (int i = ex.EyeOrbs.Count - 1; i >= 0; i--)
        {
            ExhibitionEyeOrb eye = ex.EyeOrbs[i];
            BulletEntity b = eye.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                ex.EyeOrbs.RemoveAt(i);
                continue;
            }

            eye.Age++;
            if (!eye.Armed)
            {
                if (eye.Age >= eye.TravelFrames)
                {
                    eye.Armed = true;
                    eye.ArmTimer = 0;
                    b.X = eye.TargetX;
                    b.Y = eye.TargetY;
                    b.SetVelocity(Down, 0.0);
                }
                continue;
            }

            double dx = b.X - px;
            double dy = b.Y - py;
            eye.SafeToBloom = dx * dx + dy * dy >= safeRadiusSq;
            eye.ArmTimer++;

            if (eye.ArmTimer >= armDuration)
            {
                if (eye.SafeToBloom)
                    BloomWatcherEye(manager, b.X, b.Y, eye.PhaseOffset, ex.WavePhase2);
                ex.Flashes.Add((b.X, b.Y, 0, WatcherCrimson));
                b.Alive = false;
                ex.EyeOrbs.RemoveAt(i);
            }
        }
    }

    private static void BloomWatcherEye(BulletManager manager, double x, double y, double phaseOffset, bool phase2)
    {
        int count = phase2 ? 15 : 10;
        double baseSpeed = phase2 ? 2.18 : 1.96;
        for (int i = 0; i < count; i++)
        {
            double frac = i * Math.Tau / count;
            double angle = phaseOffset + frac;
            double petal = Math.Cos(frac * 5.0);
            double speed = baseSpeed + 0.44 * petal;
            if (petal > 0.2)
            {
                Shot(manager, x, y, angle, speed, BulletKind.Scale, 2.5, WatcherCrimson, lifetime: 460);
            }
            else
            {
                Shot(manager, x, y, angle, speed, BulletKind.Rice, 2.4, WatcherBone, lifetime: 480);
            }
        }
    }

    private static void RebuildExhibitionVisuals(BossEntity boss, ExhibitionState ex, int timer,
                                                 int local, int warmUp, bool outerAct)
    {
        ExhibitionVisual fx = ex.Visual;
        fx.Pedestals.Clear();
        fx.Tethers.Clear();
        fx.FoldHints.Clear();
        fx.Telegraphs.Clear();
        fx.Flashes.Clear();

        double charge = local < warmUp
            ? Math.Clamp(local / (double)warmUp, 0.0, 1.0)
            : local < warmUp + 48
                ? Math.Clamp(1.0 - (local - warmUp) / 48.0, 0.0, 1.0)
                : 0.0;

        for (int i = 0; i < GallerySlots.Length; i++)
        {
            (double px, double py) = GalleryPedestalPos(i, timer);
            bool active = outerAct ? (i is 0 or 3) : (i is 1 or 2);
            BulletColor accent = outerAct ? WatcherCrimson : WatcherCyan;
            fx.Pedestals.Add(new ExhibitionPedestal(px, py, GallerySlots[i].Sprite, active, active ? charge : 0.0, accent));
            if (active && local < warmUp + 12)
            {
                double tetherCharge = local < warmUp ? charge : Math.Clamp(1.0 - (local - warmUp) / 12.0, 0.0, 1.0);
                fx.Tethers.Add(new ExhibitionTether(boss.X, boss.Y, px, py, tetherCharge));
            }
        }

        foreach (ExhibitionLance lance in ex.Lances)
        {
            if (!lance.Holding || !lance.Bullet.Alive || lance.Bullet.CancelTimer > 0)
                continue;
            double prog = Math.Clamp((lance.Bullet.Age - 44) / 18.0, 0.0, 1.0);
            fx.FoldHints.Add(new ExhibitionFoldHint(lance.Bullet.X, lance.Bullet.Y, lance.FoldAngle, prog));
        }

        foreach (ExhibitionEyeOrb eye in ex.EyeOrbs)
        {
            if (!eye.Armed || !eye.Bullet.Alive || eye.Bullet.CancelTimer > 0)
                continue;
            double prog = Math.Clamp(eye.ArmTimer / 24.0, 0.0, 1.0);
            fx.Telegraphs.Add(new ExhibitionIrisTelegraph(eye.Bullet.X, eye.Bullet.Y, prog, timer * 0.09, eye.SafeToBloom));
        }

        for (int i = ex.Flashes.Count - 1; i >= 0; i--)
        {
            var f = ex.Flashes[i];
            int nextAge = f.Age + 1;
            if (nextAge > 16)
            {
                ex.Flashes.RemoveAt(i);
                continue;
            }
            ex.Flashes[i] = (f.X, f.Y, nextAge, f.Color);
            fx.Flashes.Add(new ExhibitionFlash(f.X, f.Y, nextAge / 16.0, f.Color));
        }
    }

    // ==================================================================
    // Bonzo 一阶段非符（一非 / 二非 / 三非）：纯弹幕几何特色，无复杂机关、无凑数自机狙
    // ==================================================================

    private static readonly (double X, double Y)[] NonSpellAnchors1 =
    {
        (Center, 108.0), (192.0, 122.0), (Center, 108.0), (BulletManager.AreaWidth - 192.0, 122.0),
    };

    private static readonly (double X, double Y)[] NonSpellAnchors2 =
    {
        (Center, 114.0), (BulletManager.AreaWidth - 186.0, 126.0), (186.0, 126.0),
    };

    private static readonly (double X, double Y)[] NonSpellAnchors3 =
    {
        (Center, 108.0), (184.0, 124.0), (BulletManager.AreaWidth - 184.0, 124.0),
    };

    /// <summary>
    /// Bonzo 一非（位于「Undead Revival」之前）：幽绿重力垂柳弧 × 冥紫错速对称棱带。
    /// 纯弹幕表现，以重力抛物线垂弧呼应一符的亡灵气息。
    /// </summary>
    public static void BonzoNonSpell1(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        if (timer % 112 == 16)
            boss.CueGesture(.62);
        int slot = (timer / 114) % NonSpellAnchors1.Length;
        (double ax, double ay) = NonSpellAnchors1[slot];
        boss.TargetX = ax + Math.Sin(timer * 0.026) * 10.0;
        boss.TargetY = ay + Math.Cos(timer * 0.032) * 5.0;

        // 1) 主旋律：左右对称甩出的幽绿重力垂弧米弹（先微仰展开，再在重力下优雅垂落）
        if (timer % 20 == 8)
        {
            int beat = timer / 20;
            double liftShift = Math.Sin(beat * 0.65) * 0.12;
            for (int i = 0; i < 4; i++)
            {
                double t = i / 3.0;
                double vxMag = 0.85 + t * 1.45;
                double vy = -1.35 - t * 0.45 + liftShift;
                double speed = Math.Sqrt(vxMag * vxMag + vy * vy);
                for (int side = -1; side <= 1; side += 2)
                {
                    double angle = Math.Atan2(vy, vxMag * side);
                    BulletEntity willow = Shot(manager, boss.X + side * 14.0, boss.Y, angle, speed,
                                               BulletKind.Rice, 2.4, i % 2 == 0 ? RevivalJade : RevivalGhost, lifetime: 440);
                    willow.Ay = 2.65;
                    willow.OnUpdate = static (b, _, _, _) => b.Angle = Math.Atan2(b.Vy, b.Vx);
                }
            }
        }

        // 2) 伴奏：冥紫错速对称短弧（非自机狙，三层速度梯度拉出通透斜通道）
        if (timer % 56 == 28)
        {
            int wave = timer / 56;
            double phase = (wave % 2 == 0 ? 0.0 : 0.16);
            double[] speeds = { 1.95, 2.35, 2.75 };
            for (int layer = 0; layer < speeds.Length; layer++)
            {
                for (int i = -2; i <= 2; i++)
                {
                    double angle = Down + i * 0.34 + phase + (layer - 1) * 0.05;
                    Shot(manager, boss.X, boss.Y + 8.0, angle, speeds[layer],
                         BulletKind.Arrow, 2.4, RevivalNeedle, lifetime: 420);
                }
            }
        }
    }

    /// <summary>
    /// Bonzo 二非（位于「Skull Dreadlord」之前）：紫青双旋限时弧轮 × 缓刹蓝紫重玉。
    /// 用纯正反限时曲率交织出暗影花瓣菱格，预示二符的紫青主调。
    /// </summary>
    public static void BonzoNonSpell2(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        if (timer % 128 == 20)
            boss.CueGesture(.62);
        int slot = (timer / 120) % NonSpellAnchors2.Length;
        (double ax, double ay) = NonSpellAnchors2[slot];
        boss.TargetX = ax + Math.Sin(timer * 0.024) * 12.0;
        boss.TargetY = ay + Math.Cos(timer * 0.030) * 5.0;

        // 1) 主旋律：顺逆交替的 6 臂紫青限时弯刃（42 帧后自动拉直，形成对称星瓣格网）
        if (timer % 13 == 6)
        {
            int beat = timer / 13;
            bool cw = beat % 2 == 0;
            int arms = 6;
            double baseAngle = beat * 0.19 * (cw ? 1.0 : -1.0);
            BulletColor col = cw ? DreadlordBlade : DreadlordFlame;
            double turn = cw ? 0.0082 : -0.0082;

            for (int i = 0; i < arms; i++)
            {
                double angle = baseAngle + i * Math.Tau / arms;
                BulletEntity scale = Shot(manager, boss.X, boss.Y, angle, 2.45,
                                          BulletKind.Scale, 2.5, col, lifetime: 440);
                scale.TurnRate = turn;
                scale.TurnFrames = 42;
            }
        }

        // 2) 伴奏：每拍 4 枚缓刹蓝紫暗影光玉，稳步下压空间节奏
        if (timer % 64 == 32)
        {
            int wave = timer / 64;
            double shift = wave % 2 == 0 ? 0.0 : 0.14;
            double[] offsets = { -0.86, -0.28, 0.28, 0.86 };
            foreach (double off in offsets)
            {
                BulletEntity orb = Shot(manager, boss.X, boss.Y + 6.0, Down + off + shift, 2.90,
                                        BulletKind.Big, 4.6, DreadlordShadow, lifetime: 460);
                orb.SlotOverride = "big24"; // 原色蓝紫光玉
                orb.Brake = 0.022;
                orb.BrakeFloor = 1.70;
            }
        }
    }

    /// <summary>
    /// Bonzo 三非（位于「Grand Illusion」之前）：七彩旋转五芒星速度调制花环 × 边路墙反星。
    /// 按波次纯色分带，通过 cos(5θ) 速度调制让一圈弹自然舒展成旋转七彩五芒星。
    /// </summary>
    public static void BonzoNonSpell3(BossEntity boss, BulletManager manager, int timer, double px, double py)
    {
        if (timer % 112 == 24)
            boss.CueGesture(.62);
        int slot = (timer / 108) % NonSpellAnchors3.Length;
        (double ax, double ay) = NonSpellAnchors3[slot];
        boss.TargetX = ax + Math.Sin(timer * 0.025) * 14.0;
        boss.TargetY = ay + Math.Cos(timer * 0.034) * 5.0;

        // 1) 主旋律：七彩五芒星速度调制环（星尖为快苦无，星谷为慢环玉，每圈纯单色递增）
        if (timer % 28 == 10)
        {
            int beat = timer / 28;
            BulletColor col = IllusionRainbow[beat % IllusionRainbow.Length];
            int count = 20; // 5 个星尖 × 每段 4 枚，清晰勾勒出五芒星轮廓
            double rot = beat * 0.24;

            for (int i = 0; i < count; i++)
            {
                double frac = i * Math.Tau / count;
                double angle = rot + frac;
                // 五芒星速度调制：星尖 2.75，星谷 1.65
                double starWave = Math.Cos(frac * 5.0);
                double speed = 2.20 + 0.55 * starWave;
                bool isTip = starWave > 0.35;

                if (isTip)
                {
                    Shot(manager, boss.X, boss.Y, angle, speed, BulletKind.Knife, 2.4, col, lifetime: 460);
                }
                else
                {
                    BulletEntity ring = Shot(manager, boss.X, boss.Y, angle, speed,
                                             BulletKind.Circle, 2.8, col, lifetime: 500);
                    ring.SlotOverride = "g02_00"; // 原色七彩环玉
                }
            }
        }

        // 2) 伴奏：每两拍从左右外抛一对七彩墙反大星弹，防底角挂机、零自机狙
        if (timer % 56 == 36)
        {
            int beat = timer / 56;
            int ci = (beat * 2) % IllusionRainbow.Length;
            BulletColor col = IllusionRainbow[ci];
            BulletColor bouncedCol = IllusionRainbow[(ci + 3) % IllusionRainbow.Length];
            double tilt = 0.88 + (beat % 3) * 0.10;

            for (int side = -1; side <= 1; side += 2)
            {
                BulletEntity star = Shot(manager, boss.X, boss.Y, Down + side * tilt, 3.05,
                                         BulletKind.Circle, 3.0, col, lifetime: 520);
                star.SlotOverride = "star0";
                star.BounceLeft = 1;
                star.BounceBottom = false;
                star.BounceMargin = 10.0;
                star.BounceSpeedScale = 0.86;
                star.OnUpdate = (b, _, _, _) =>
                {
                    if (b.BounceLeft == 0)
                    {
                        b.Color = bouncedCol;
                        b.OnUpdate = null;
                    }
                };
            }
        }
    }

    // 七彩原色色表（红 / 橙 / 黄 / 绿 / 青 / 蓝 / 紫，每波纯单色递增，形成清晰彩虹带）
    private static readonly BulletColor[] IllusionRainbow =
    {
        new(240, 48, 56),   // 红
        new(248, 148, 32),  // 橙
        new(248, 232, 46),  // 黄
        new(52, 224, 92),   // 绿
        new(46, 228, 240),  // 青
        new(56, 108, 248),  // 蓝
        new(208, 56, 244),  // 紫
    };

    public static void GrandIllusion(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage3Pattern ??= new State();
        IllusionState il = state.Illusion ??= new IllusionState();

        if (timer == 1)
        {
            il.WaveIndex = 0;
            il.WaveStart = 1;
            il.ColorCursor = 0;
            il.Phase2 = false;
            il.WavePhase2 = false;
            il.AxisPulseAge = 99;
        }

        // 本符血量过半或第 3 幕起进入二段升调
        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double spellProgress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (spellProgress >= 0.5)
            il.Phase2 = true;

        // 严格两拍清晰结构：铺七彩花窗丝带（0..freezeStart）→ 齐刹预览 18 帧 → 响指镜面对折交错
        int cycle = il.WavePhase2 ? 124 : 144;
        int freezeStart = il.WavePhase2 ? 78 : 90;
        int foldFrame = freezeStart + 18;
        int local = timer - il.WaveStart;
        if (local >= cycle)
        {
            il.WaveIndex++;
            il.WaveStart = timer;
            if (il.WaveIndex >= 2)
                il.Phase2 = true;
            il.WavePhase2 = il.Phase2;
            local = 0;
        }

        if (il.AxisPulseAge < 24)
            il.AxisPulseAge++;

        // Bonzo 稳居舞台中上方微漂，两侧对称虚影平稳呼吸展翼（不乱窜不遮弹）
        boss.TargetX = Center + Math.Sin(timer * 0.018) * 24.0;
        boss.TargetY = 110.0 + Math.Cos(timer * 0.024) * 5.0;
        double wingSpan = 152.0 + Math.Sin(timer * 0.026) * 20.0;
        il.LeftX = Center - wingSpan;
        il.RightX = Center + wingSpan;
        il.WingY = 132.0 + Math.Sin(timer * 0.032) * 10.0;

        // ---- 1. 主轴：七彩花窗对称丝带（每波纯单色，按红橙黄绿青蓝紫依次铺开）----
        int ribbonStep = il.WavePhase2 ? 13 : 16;
        if (local < freezeStart && local % ribbonStep == 6)
        {
            int beat = local / ribbonStep;
            FireRainbowMirrorRibbon(manager, il, beat);
        }

        // ---- 2. 副轴：中央七彩大星拱（全场仅大星 + 鳞弹两种弹形，极度清爽）----
        if (local == 12 || local == (il.WavePhase2 ? 56 : 64))
            FireRainbowStarArch(boss, manager, il, secondBeat: local > 20);

        // ---- 3. 招牌特色：七彩花窗镜面对折（齐刹 18 帧读缝 → 左右对折交错）----
        if (local == freezeStart)
        {
            boss.CueGesture(.62);
            BeginRibbonMirrorFreeze(il);
        }
        else if (local > freezeStart && local < foldFrame)
        {
            HoldFoldingRibbons(il);
        }
        else if (local == foldFrame)
        {
            ExecuteRibbonMirrorFold(il);
        }

        RebuildIllusionVisuals(il, timer, local, freezeStart, foldFrame);
    }

    private static void FireRainbowMirrorRibbon(BulletManager manager, IllusionState il, int beat)
    {
        // 每拍严格取一种纯色，肉眼立刻看到一条条分明的彩虹丝带
        int colorIdx = il.ColorCursor++ % IllusionRainbow.Length;
        BulletColor col = IllusionRainbow[colorIdx];

        int count = il.WavePhase2 ? 6 : 5;
        double speedBase = il.WavePhase2 ? 2.15 : 1.95;
        double speedStep = 0.19;
        double sweepShift = (beat % 2 == 0 ? 0.0 : 0.10) + Math.Sin(il.WaveIndex * 1.1) * 0.06;

        // 偶幕向内拱折，奇幕向外拱折，左右始终严格镜像对称
        bool inward = il.WaveIndex % 2 == 0;
        double foldBias = inward ? 0.44 : -0.36;

        for (int i = 0; i < count; i++)
        {
            double t = count <= 1 ? 0.0 : i / (double)(count - 1);
            // 角度平滑展开，速度递增，自然拉出流畅的彩色弧线
            double angleOffset = -0.58 + t * 0.84 + sweepShift;
            double speed = speedBase + t * speedStep * (count - 1);

            // 左虚影丝带
            double leftAngle = Down + angleOffset;
            BulletEntity leftScale = Shot(manager, il.LeftX, il.WingY, leftAngle, speed,
                                          BulletKind.Scale, 2.5, col, lifetime: 520);
            leftScale.TurnRate = 0.0028;
            leftScale.TurnFrames = 42;
            il.Ribbons.Add(new IllusionRibbonBullet
            {
                Bullet = leftScale,
                ColorIndex = colorIdx,
                FoldAngle = Down - foldBias + (t - 0.5) * 0.36,
            });

            // 右虚影严格镜像丝带
            double rightAngle = Down - angleOffset;
            BulletEntity rightScale = Shot(manager, il.RightX, il.WingY, rightAngle, speed,
                                           BulletKind.Scale, 2.5, col, lifetime: 520);
            rightScale.TurnRate = -0.0028;
            rightScale.TurnFrames = 42;
            il.Ribbons.Add(new IllusionRibbonBullet
            {
                Bullet = rightScale,
                ColorIndex = colorIdx,
                FoldAngle = Down + foldBias - (t - 0.5) * 0.36,
            });
        }
    }

    private static void FireRainbowStarArch(BossEntity boss, BulletManager manager, IllusionState il, bool secondBeat)
    {
        // 七彩大星弹沿对称拱形缓缓推进；最外侧一对带 1 次墙面反弹，压住边路不靠自机狙
        int count = il.WavePhase2 ? 7 : 5;
        double half = (count - 1) * 0.5;
        double step = il.WavePhase2 ? 0.34 : 0.42;
        double speed = il.WavePhase2 ? 2.15 : 1.92;
        int startColor = (il.ColorCursor + (secondBeat ? 3 : 0)) % IllusionRainbow.Length;

        for (int i = 0; i < count; i++)
        {
            double offset = (i - half) * step;
            int ci = (startColor + i) % IllusionRainbow.Length;
            BulletColor col = IllusionRainbow[ci];
            BulletEntity star = Shot(manager, boss.X, boss.Y + 8.0, Down + offset, speed,
                                     BulletKind.Circle, 3.0, col, lifetime: 560);
            star.SlotOverride = "star0"; // 原色七彩大星弹

            // 最外侧一对星弹带墙面反弹，撞墙后跳至彩虹互补色折返
            if (i == 0 || i == count - 1)
            {
                star.BounceLeft = 1;
                star.BounceBottom = false;
                star.BounceMargin = 10.0;
                star.BounceSpeedScale = 0.90;
                int nextCi = (ci + 3) % IllusionRainbow.Length;
                star.OnUpdate = (b, _, _, _) =>
                {
                    if (b.BounceLeft == 0)
                    {
                        BulletColor nextCol = IllusionRainbow[nextCi];
                        b.Color = nextCol;
                        b.OnUpdate = null;
                        il.Flashes.Add((b.X, b.Y, 0, nextCol));
                    }
                };
            }
        }
    }

    private static void BeginRibbonMirrorFreeze(IllusionState il)
    {
        // 只冻结仍在中上场（Y ∈ [95, 440]）的彩虹鳞弹，绝不在玩家脚下突然变向
        for (int i = il.Ribbons.Count - 1; i >= 0; i--)
        {
            IllusionRibbonBullet item = il.Ribbons[i];
            BulletEntity b = item.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                il.Ribbons.RemoveAt(i);
                continue;
            }
            if (b.Y >= 95.0 && b.Y <= 440.0)
            {
                item.Folding = true;
                b.TurnRate = 0.0;
                b.TurnFrames = 0;
            }
            else
            {
                // 已经飞到下半场的丝带不再干预，让它平滑离场
                il.Ribbons.RemoveAt(i);
            }
        }
    }

    private static void HoldFoldingRibbons(IllusionState il)
    {
        for (int i = il.Ribbons.Count - 1; i >= 0; i--)
        {
            IllusionRibbonBullet item = il.Ribbons[i];
            BulletEntity b = item.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                il.Ribbons.RemoveAt(i);
                continue;
            }
            if (!item.Folding)
                continue;

            b.Vx *= 0.78;
            b.Vy *= 0.78;
        }
    }

    private static void ExecuteRibbonMirrorFold(IllusionState il)
    {
        il.AxisPulseAge = 0;
        double cruiseSpeed = il.WavePhase2 ? 2.65 : 2.38;

        for (int i = il.Ribbons.Count - 1; i >= 0; i--)
        {
            IllusionRibbonBullet item = il.Ribbons[i];
            BulletEntity b = item.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
            {
                il.Ribbons.RemoveAt(i);
                continue;
            }
            if (!item.Folding)
                continue;

            // 响指瞬间：彩虹丝带整齐按预设对称角对折滑行，颜色平滑推进一格，清爽成网
            BulletColor nextCol = IllusionRainbow[(item.ColorIndex + 1) % IllusionRainbow.Length];
            b.Color = nextCol;
            b.SetVelocity(item.FoldAngle, 1.05);
            b.Accel = 0.026;
            b.MaxSpeed = cruiseSpeed;
            il.Flashes.Add((b.X, b.Y, 0, nextCol));
            il.Ribbons.RemoveAt(i);
        }
    }

    private static void RebuildIllusionVisuals(IllusionState il, int timer, int local, int freezeStart, int foldFrame)
    {
        IllusionVisual fx = il.Visual;
        fx.Phantoms.Clear();
        fx.FoldHints.Clear();
        fx.Flashes.Clear();

        BulletColor accent = IllusionRainbow[(il.ColorCursor) % IllusionRainbow.Length];
        double energy = local >= freezeStart && local < foldFrame
            ? Math.Clamp((local - freezeStart) / (double)Math.Max(1, foldFrame - freezeStart), 0.0, 1.0)
            : 0.0;
        double pulse = il.AxisPulseAge < 18 ? 1.0 - il.AxisPulseAge / 18.0 : 0.0;
        fx.Axis = new IllusionMirrorAxis(Center, energy, pulse, accent);

        // 左右两尊对称七彩魔术虚影
        fx.Phantoms.Add(new IllusionPhantom(il.LeftX, il.WingY, 0.72, timer * 0.035,
            IllusionRainbow[il.ColorCursor % IllusionRainbow.Length]));
        fx.Phantoms.Add(new IllusionPhantom(il.RightX, il.WingY, 0.72, -timer * 0.035,
            IllusionRainbow[(il.ColorCursor + 3) % IllusionRainbow.Length]));

        // 齐刹 18 帧期间的纤细折向指引（极简、不乱眼）
        if (energy > 0.0)
        {
            foreach (IllusionRibbonBullet item in il.Ribbons)
            {
                if (!item.Folding || !item.Bullet.Alive || item.Bullet.CancelTimer > 0)
                    continue;
                fx.FoldHints.Add(new IllusionFoldHint(
                    item.Bullet.X, item.Bullet.Y, item.FoldAngle, energy,
                    IllusionRainbow[(item.ColorIndex + 1) % IllusionRainbow.Length]));
            }
        }

        // 瞬闪小环（12 帧）
        for (int i = il.Flashes.Count - 1; i >= 0; i--)
        {
            var f = il.Flashes[i];
            int nextAge = f.Age + 1;
            if (nextAge > 12)
            {
                il.Flashes.RemoveAt(i);
                continue;
            }
            il.Flashes[i] = (f.X, f.Y, nextAge, f.Color);
            fx.Flashes.Add(new IllusionFlash(f.X, f.Y, nextAge / 12.0, f.Color));
        }
    }

    public static void BalloonBarrage(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        boss.TargetX = Center;
        boss.TargetY = 112;
        if (timer % 128 == 116)
            boss.CueGesture(.65);
        if (timer % 128 != 0)
            return;

        double waveAngle = (timer / 128) * Math.Tau / 24;
        for (int i = 0; i < 12; i++)
        {
            double angle = waveAngle + i * Math.Tau / 12;
            BulletColor color = BalloonColors[i % BalloonColors.Length];
            BulletEntity balloon = Shot(manager, boss.X, boss.Y, angle, 1.35, BulletKind.Big, 5, color, 360);
            balloon.Brake = 0.022;
            balloon.Split = new SplitSpec
            {
                Timer = 109, Stream = true, StreamDuration = Math.Sin(angle) < 0 ? 6 : 42,
                EmitBaseAngle = waveAngle, EmitColor = color, CoreColor = new(255, 250, 220),
            };
        }
    }

    public static void Showtime(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        boss.TargetX = Center;
        boss.TargetY = 112 + Math.Sin(timer * 0.012) * 6;
        if (timer % 120 == 108)
            boss.CueGesture(.62);
        if (timer % 120 == 0)
        {
            for (int i = 0; i < 3; i++)
                manager.AddEnemyBullet(BulletEntity.CreateAimed(boss.X, boss.Y, px, py,
                    2.45, BulletKind.Big, 5, new(255, 245, 170), 480));
        }
        if (timer % 2 != 0)
            return;

        int local = timer % 660;
        double angle = (timer / 660) * 68.6;
        foreach ((int frames, double speed) in ShowtimeSpin)
        {
            angle += Math.Min(local, frames) * speed;
            local -= frames;
            if (local <= 0)
                break;
        }
        for (int i = 0; i < ShowtimeColors.Length; i++)
            Shot(manager, boss.X, boss.Y, angle + i * Math.Tau / ShowtimeColors.Length,
                1.75, BulletKind.Circle, 2.5, ShowtimeColors[i]);
    }

    private static readonly BulletColor RevivalJade = new(52, 224, 96);     // 幽翠绿（魂核与外弧鬼火）
    private static readonly BulletColor RevivalGhost = new(48, 224, 215);   // 冥幽青（内弧鬼火）
    private static readonly BulletColor RevivalNeedle = new(200, 62, 245);  // 冥紫（高对比度斜落长针，在灰砖与浅石地面清晰醒目）

    // 一段 4 盏对称墓碑阵位（略抬高至 420~464，留足底部反应与穿缝空间）
    private static readonly (double X, double Y)[][] RevivalGravesP1 =
    {
        new[] { (92.0, 460.0), (222.0, 420.0), (BulletManager.AreaWidth - 222.0, 420.0), (BulletManager.AreaWidth - 92.0, 460.0) },
        new[] { (130.0, 424.0), (242.0, 466.0), (BulletManager.AreaWidth - 242.0, 466.0), (BulletManager.AreaWidth - 130.0, 424.0) },
    };

    // 二段 5 盏对称墓碑阵位（相对一段平稳升调，不再弹数翻倍）
    private static readonly (double X, double Y)[][] RevivalGravesP2 =
    {
        new[] { (84.0, 464.0), (186.0, 424.0), (Center, 456.0), (BulletManager.AreaWidth - 186.0, 424.0), (BulletManager.AreaWidth - 84.0, 464.0) },
        new[] { (104.0, 426.0), (198.0, 464.0), (Center, 420.0), (BulletManager.AreaWidth - 198.0, 464.0), (BulletManager.AreaWidth - 104.0, 426.0) },
    };

    public static void UndeadRevival(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage3Pattern ??= new State();
        RevivalState rv = state.Revival ??= new RevivalState();

        if (timer == 1)
        {
            rv.WaveIndex = 0;
            rv.WaveStart = 1;
            rv.RainBeat = 0;
            rv.Phase2 = false;
            rv.WavePhase2 = false;
        }

        // 本符血量过半或第 3 轮起切入二段升调
        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double spellProgress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (spellProgress >= 0.5)
            rv.Phase2 = true;

        int cycle = rv.WavePhase2 ? 172 : 192;
        int seedFrame = 10;
        int reviveFrame = rv.WavePhase2 ? 90 : 96;
        int local = timer - rv.WaveStart;
        if (local >= cycle)
        {
            rv.WaveIndex++;
            rv.WaveStart = timer;
            if (rv.WaveIndex >= 2)
                rv.Phase2 = true;
            rv.WavePhase2 = rv.Phase2;
            local = 0;
        }

        // Bonzo 稳居上方从容微移，像指挥墓群苏醒的死灵术士
        boss.TargetX = Center + Math.Sin(timer * 0.016) * 40.0;
        boss.TargetY = 108.0 + Math.Cos(timer * 0.022) * 5.0;

        // ---- 1. 主轴：播撒翠绿魂核环玉 → 落墓蓄力 28 帧 → 同步破土抛物线鬼火 ----
        if (local == seedFrame)
            PlantRevivalGraves(boss, manager, rv, reviveFrame - seedFrame - 28);

        if (local == reviveFrame - 20)
            boss.CueGesture(.72);

        UpdateRevivalSeeds(manager, rv, local, reviveFrame, px, py);

        // ---- 2. 副轴：冥紫针斜雨（纯对称几何波，零自机狙，与上升抛物线鬼火双向对流）----
        int rainStep = rv.WavePhase2 ? 26 : 32;
        if (timer % rainStep == 12)
            FireCatacombBoneRain(boss, manager, rv);

        RebuildRevivalVisuals(rv, timer, local, reviveFrame);
    }

    private static void PlantRevivalGraves(BossEntity boss, BulletManager manager, RevivalState rv, int travelFrames)
    {
        var layout = rv.WavePhase2
            ? RevivalGravesP2[rv.WaveIndex % RevivalGravesP2.Length]
            : RevivalGravesP1[rv.WaveIndex % RevivalGravesP1.Length];

        int travel = Math.Max(36, travelFrames);
        foreach ((double tx, double ty) in layout)
        {
            double dx = tx - boss.X;
            double dy = ty - boss.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double angle = Math.Atan2(dy, dx);
            double speed = dist / travel;

            BulletEntity orb = Shot(manager, boss.X, boss.Y, angle, speed,
                                    BulletKind.Circle, 3.0, RevivalJade, lifetime: 240);
            orb.SlotOverride = "g02_00"; // 原色翠绿环玉作为下落的亡灵魂核

            rv.Seeds.Add(new RevivalSeed
            {
                Bullet = orb,
                TargetX = tx,
                TargetY = ty,
                TravelFrames = travel,
            });
        }
    }

    private static void UpdateRevivalSeeds(BulletManager manager, RevivalState rv,
                                           int local, int reviveFrame, double px, double py)
    {
        const double safeRadiusSq = 96.0 * 96.0;

        for (int i = rv.Seeds.Count - 1; i >= 0; i--)
        {
            RevivalSeed seed = rv.Seeds[i];
            BulletEntity b = seed.Bullet;

            // 若魂核被 Bomb 消除，安全取消，绝不空气复生
            if (!b.Alive || b.CancelTimer > 0)
            {
                rv.Seeds.RemoveAt(i);
                continue;
            }

            seed.Age++;
            if (!seed.Planted)
            {
                if (seed.Age >= seed.TravelFrames)
                {
                    seed.Planted = true;
                    b.X = seed.TargetX;
                    b.Y = seed.TargetY;
                    b.SetVelocity(Down, 0.0);
                }
            }

            if (seed.Planted)
            {
                double dx = b.X - px;
                double dy = b.Y - py;
                seed.SafeToRevive = dx * dx + dy * dy >= safeRadiusSq;

                if (local >= reviveFrame)
                {
                    if (seed.SafeToRevive)
                        SpawnParabolicSouls(manager, b.X, b.Y, rv.WavePhase2, rv.WaveIndex);

                    rv.Bursts.Add((b.X, b.Y, 0));
                    b.Alive = false;
                    rv.Seeds.RemoveAt(i);
                }
            }
        }
    }

    private static void SpawnParabolicSouls(BulletManager manager, double gx, double gy, bool phase2, int waveIndex)
    {
        // 一段每盏墓火破土 2 对（4 枚），二段升为 3 对（6 枚）优雅对称重力抛物线鬼火
        double phaseJitter = (waveIndex % 2 == 0 ? 0.0 : 0.10);
        (double Vx, double Vy, double Ay, BulletColor Color)[] arcs = phase2
            ? new[]
            {
                (0.42 + phaseJitter, -4.45, 3.8, RevivalJade),
                (1.02 + phaseJitter, -3.85, 3.5, RevivalGhost),
                (1.62, -3.15, 3.2, RevivalJade),
            }
            : new[]
            {
                (0.54 + phaseJitter, -4.30, 3.7, RevivalJade),
                (1.28 + phaseJitter, -3.45, 3.3, RevivalGhost),
            };

        foreach (var arc in arcs)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double vx = arc.Vx * side;
                double vy = arc.Vy;
                double speed = Math.Sqrt(vx * vx + vy * vy);
                double angle = Math.Atan2(vy, vx);
                BulletEntity wisp = Shot(manager, gx, gy, angle, speed,
                                         BulletKind.Rice, 2.4, arc.Color, lifetime: 460);
                wisp.Ay = arc.Ay;
                // 逐帧让米弹朝向精准贴合抛物线切线（升空朝上 → 顶点水平 → 回落朝下）
                wisp.OnUpdate = static (b, _, _, _) => b.Angle = Math.Atan2(b.Vy, b.Vx);
            }
        }
    }

    private static void FireCatacombBoneRain(BossEntity boss, BulletManager manager, RevivalState rv)
    {
        int beat = rv.RainBeat++;
        int perSide = rv.WavePhase2 ? 4 : 3;
        double speed = rv.WavePhase2 ? 2.45 : 2.25;
        double sway = Math.Sin(beat * 0.72) * 0.14;
        double originY = boss.Y + 12.0;

        for (int i = 0; i < perSide; i++)
        {
            double t = perSide <= 1 ? 0.0 : i / (double)(perSide - 1);
            // 从 Boss 两侧对称展开的骨白斜雨，左右严格镜像，零自机狙
            double offset = 0.14 + t * 0.84 + sway;
            double v = speed + (i % 2 == 0 ? 0.16 : -0.10);

            Shot(manager, boss.X - 30.0, originY, Down + offset, v, BulletKind.Arrow, 2.4, RevivalNeedle, lifetime: 420);
            Shot(manager, boss.X + 30.0, originY, Down - offset, v, BulletKind.Arrow, 2.4, RevivalNeedle, lifetime: 420);
        }
    }

    private static void RebuildRevivalVisuals(RevivalState rv, int timer, int local, int reviveFrame)
    {
        RevivalVisual fx = rv.Visual;
        fx.Graves.Clear();
        fx.Bursts.Clear();

        foreach (RevivalSeed seed in rv.Seeds)
        {
            if (!seed.Planted || !seed.Bullet.Alive || seed.Bullet.CancelTimer > 0)
                continue;
            int framesLeft = Math.Max(0, reviveFrame - local);
            double progress = Math.Clamp(1.0 - framesLeft / 28.0, 0.0, 1.0);
            fx.Graves.Add(new RevivalGrave(seed.Bullet.X, seed.Bullet.Y, progress, timer * 0.07, seed.SafeToRevive));
        }

        for (int i = rv.Bursts.Count - 1; i >= 0; i--)
        {
            var burst = rv.Bursts[i];
            int nextAge = burst.Age + 1;
            if (nextAge > 20)
            {
                rv.Bursts.RemoveAt(i);
                continue;
            }
            rv.Bursts[i] = (burst.X, burst.Y, nextAge);
            fx.Bursts.Add(new RevivalBurst(burst.X, burst.Y, nextAge / 20.0));
        }
    }

    private static readonly (double X, double Y)[] DreadlordAnchors =
    {
        (Center, 118),
        (192, 130),
        (Center, 112),
        (BulletManager.AreaWidth - 192, 130),
    };

    private static readonly BulletColor DreadlordShadow = new(115, 95, 240);
    private static readonly BulletColor DreadlordHeavyShadow = new(215, 70, 230);
    private static readonly BulletColor DreadlordBlade = new(185, 55, 235);
    private static readonly BulletColor DreadlordFlame = new(65, 225, 240);
    private static readonly BulletColor DreadlordBone = new(238, 238, 242);
    private static readonly BulletColor DreadlordRing = new(175, 65, 235);

    public static void SkullDreadlord(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State state = boss.Stage3Pattern ??= new State();
        DreadlordState d = state.Dreadlord ??= new DreadlordState();

        if (timer == 1)
        {
            d.WaveStart = 1;
            d.WaveIndex = 0;
            d.ShotSerial = 0;
            d.Phase2 = false;
            d.WavePhase2 = false;
            (d.AnchorX, d.AnchorY) = DreadlordAnchors[0];
        }

        // 符卡血量过半或从第 3 轮起进入二段升调（在换轮边界生效，保证单轮节拍稳定）
        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double spellProgress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;
        if (spellProgress >= 0.5 || d.WaveIndex >= 2)
            d.Phase2 = true;

        int cycle = d.WavePhase2 ? 186 : 210;
        int local = timer - d.WaveStart;
        if (local >= cycle)
        {
            d.WaveIndex++;
            d.WaveStart = timer;
            d.WavePhase2 = d.Phase2;
            local = 0;
        }

        // 在副轴双翼骨镰收尾时提前平滑滑向下一轮站位，保证开炮时 Boss 已稳态落位
        int moveStart = d.WavePhase2 ? 158 : 164;
        if (local == moveStart)
            (d.AnchorX, d.AnchorY) = DreadlordAnchors[(d.WaveIndex + 1) % DreadlordAnchors.Length];

        boss.TargetX = d.AnchorX + Math.Sin(timer * 0.025) * 6.0;
        boss.TargetY = d.AnchorY + Math.Cos(timer * 0.032) * 4.0;

        // 两侧术印坐标：主炮阶段紧贴 Boss 两侧，副轴阶段平滑张开成双翼镰座
        double wingT = ComputeWingSpread(local, d.WavePhase2);
        double wingSpan = 64.0 + wingT * (d.WavePhase2 ? 110.0 : 100.0);
        double leftX = Math.Max(58.0, boss.X - wingSpan);
        double rightX = Math.Min(BulletManager.AreaWidth - 58.0, boss.X + wingSpan);
        double sigilY = boss.Y + 18.0 + wingT * 20.0;

        // ---- 主轴：凋灵魔颅炮击（三连发按景深错层落点，避免叠死在同一点）----
        if (local == (d.WavePhase2 ? 18 : 22))
            boss.CueGesture(.85);
        if (!d.WavePhase2)
        {
            if (local == 34)
                FireDreadlordSkull(manager, d, leftX, sigilY, px, py, 0.0, 5.4, 0.72, 195.0, 320.0, heavy: false);
            else if (local == 56)
                FireDreadlordSkull(manager, d, rightX, sigilY, px, py, 0.0, 5.4, 0.86, 225.0, 375.0, heavy: false);
            else if (local == 78)
                FireDreadlordSkull(manager, d, boss.X, boss.Y + 14.0, px, py, 0.0, 5.2, 0.96, 240.0, 405.0, heavy: false);
        }
        else
        {
            if (local == 30)
                FireDreadlordSkull(manager, d, leftX, sigilY, px, py, 0.0, 5.5, 0.74, 195.0, 325.0, heavy: false);
            else if (local == 50)
                FireDreadlordSkull(manager, d, rightX, sigilY, px, py, 0.0, 5.5, 0.88, 225.0, 380.0, heavy: false);
            else if (local == 72)
                FireDreadlordSkull(manager, d, boss.X, boss.Y + 14.0, px, py, 0.0, 5.0, 0.94, 240.0, 400.0, heavy: true);
            else if (local == 94)
            {
                FireDreadlordSkull(manager, d, leftX, sigilY, px, py, -0.28, 5.3, 0.76, 190.0, 320.0, heavy: false);
                FireDreadlordSkull(manager, d, rightX, sigilY, px, py, 0.28, 5.3, 0.76, 190.0, 320.0, heavy: false);
            }
        }

        // ---- 副轴：双翼骸镰（左右术印外展后挥出交错弯曲骨镰 + 边路包抄弧肋）----
        if (!d.WavePhase2)
        {
            // 第一段：7 拍内剪双翼骨镰，弧线交汇于中腹
            if (local is >= 114 and <= 138 && (local - 114) % 4 == 0)
                FireRibcageScytheStep(manager, d, leftX, rightX, sigilY, (local - 114) / 4, 7, inward: true, phase2: false);
            // 第二段：4 拍边路回弧骨肋，收束两侧防止贴墙龟缩
            else if (local is >= 148 and <= 160 && (local - 148) % 4 == 0)
                FireRibcageScytheStep(manager, d, leftX, rightX, sigilY, (local - 148) / 4, 4, inward: false, phase2: false);
        }
        else
        {
            if (local is >= 118 and <= 146 && (local - 118) % 4 == 0)
                FireRibcageScytheStep(manager, d, leftX, rightX, sigilY, (local - 118) / 4, 8, inward: true, phase2: true);
            else if (local is >= 150 and <= 162 && (local - 150) % 4 == 0)
                FireRibcageScytheStep(manager, d, leftX, rightX, sigilY, (local - 150) / 4, 4, inward: false, phase2: true);
        }

        UpdateDreadlordSkulls(manager, d, timer);
        RebuildDreadlordVisuals(d, timer, local, leftX, rightX, sigilY);
    }

    private static void FireDreadlordSkull(BulletManager manager, DreadlordState d,
                                           double x, double y, double px, double py,
                                           double angleOffset, double speed, double depthRatio,
                                           double minRange, double maxRange, bool heavy)
    {
        double dx = px - x;
        double dy = py - y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double heading = Math.Atan2(dy, dx) + angleOffset;
        double armDist = Math.Clamp(dist * depthRatio, minRange, maxRange);

        BulletColor orbColor = heavy ? DreadlordHeavyShadow : DreadlordShadow;
        BulletEntity orb = Shot(manager, x, y, heading, speed, BulletKind.Big, 4.8, orbColor, lifetime: 360);
        orb.SlotOverride = "big24"; // etama.png 第 4 带暗影光玉，由 PickColorSlot 选紫/蓝紫原色变体

        d.Skulls.Add(new DreadlordSkull
        {
            Bullet = orb,
            Heading = heading,
            ArmDistance = armDist,
            Parity = d.ShotSerial++,
            Heavy = heavy,
        });
    }

    private static double ComputeWingSpread(int local, bool phase2)
    {
        int start = phase2 ? 98 : 84;
        int end = phase2 ? 116 : 110;
        if (local <= start)
            return 0.0;
        if (local >= end)
            return 1.0;
        double t = (local - start) / (double)(end - start);
        return t * t * (3.0 - 2.0 * t); // smoothstep 舒展
    }

    private static void FireRibcageScytheStep(BulletManager manager, DreadlordState d,
                                              double leftX, double rightX, double y,
                                              int step, int total, bool inward, bool phase2)
    {
        double t = total <= 1 ? 0.0 : step / (double)(total - 1);
        // 交替使用银白苦无（镰刀锐尖）与骨白针弹（肋骨羽尾），全部使用图集原色
        BulletKind kind = step == 0 || step == 1 ? BulletKind.Knife : BulletKind.Arrow;
        double radius = kind == BulletKind.Knife ? 2.6 : 2.5;

        double angleFromDown;
        double speed;
        double turnRate;
        int curveFrames;

        if (inward)
        {
            // 左右双翼向中路交剪：先快后慢？不，先略慢再微递增，拉出优雅弯月镰刃
            angleFromDown = 0.72 - t * 0.56;
            speed = (phase2 ? 2.25 : 2.15) + t * (phase2 ? 0.92 : 0.84);
            turnRate = 0.0056;
            curveFrames = 64;
        }
        else
        {
            // 边路回弧骨肋：沿左右两侧压下再微向内抱合，形成肋骨轮廓
            angleFromDown = -0.26 + t * 0.34;
            speed = (phase2 ? 2.25 : 2.10) + t * 0.48;
            turnRate = -0.0048;
            curveFrames = 66;
        }

        // 左翼：inward 时向右下挥出并顺时针拉直；outward 时向左下压出并逆时针内扣
        BulletEntity leftBlade = Shot(manager, leftX, y, Down - angleFromDown, speed,
                                      kind, radius, DreadlordBone, lifetime: 460);
        leftBlade.TurnRate = turnRate;
        leftBlade.TurnFrames = curveFrames;

        // 右翼镜像对称
        BulletEntity rightBlade = Shot(manager, rightX, y, Down + angleFromDown, speed,
                                       kind, radius, DreadlordBone, lifetime: 460);
        rightBlade.TurnRate = -turnRate;
        rightBlade.TurnFrames = curveFrames;

        // 镰首锚点：第一拍附带一对紫色环玉标示镰刀边界
        if (inward && step == 0)
        {
            double anchorSpeed = phase2 ? 2.05 : 1.95;
            BulletEntity leftRing = Shot(manager, leftX, y, Down - angleFromDown - 0.08, anchorSpeed,
                                         BulletKind.Circle, 3.0, DreadlordRing, lifetime: 480);
            leftRing.SlotOverride = "g02_00";
            leftRing.TurnRate = turnRate * 0.8;
            leftRing.TurnFrames = curveFrames;

            BulletEntity rightRing = Shot(manager, rightX, y, Down + angleFromDown + 0.08, anchorSpeed,
                                          BulletKind.Circle, 3.0, DreadlordRing, lifetime: 480);
            rightRing.SlotOverride = "g02_00";
            rightRing.TurnRate = -turnRate * 0.8;
            rightRing.TurnFrames = curveFrames;
        }
    }

    private static void UpdateDreadlordSkulls(BulletManager manager, DreadlordState d, int timer)
    {
        const int armDuration = 24;
        const double padX = 54.0;
        const double padTop = 52.0;
        const double padBottom = 66.0;

        for (int i = d.Skulls.Count - 1; i >= 0; i--)
        {
            DreadlordSkull skull = d.Skulls[i];
            BulletEntity b = skull.Bullet;

            // 若母弹已被 Bomb 消除或越界失效，则安全取消，绝不空气引爆
            if (!b.Alive || b.CancelTimer > 0)
            {
                d.Skulls.RemoveAt(i);
                continue;
            }

            if (!skull.Arming)
            {
                double stepDist = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                skull.Traveled += stepDist;
                skull.TrailTick++;
                if (skull.TrailTick % 2 == 0)
                    d.Trails.Add((b.X, b.Y, 0.72, skull.Heavy));

                bool nearEdge = skull.Traveled >= 70.0
                    && (b.X <= padX || b.X >= BulletManager.AreaWidth - padX
                        || b.Y >= BulletManager.AreaHeight - padBottom || b.Y <= padTop);
                if (skull.Traveled >= skull.ArmDistance || nearEdge)
                {
                    skull.Arming = true;
                    skull.ArmTimer = 0;
                }
                continue;
            }

            // 急刹停顿并蓄爆（24 帧清晰缩圈预警）
            b.Vx *= 0.80;
            b.Vy *= 0.80;
            b.X = Math.Clamp(b.X, 46.0, BulletManager.AreaWidth - 46.0);
            b.Y = Math.Clamp(b.Y, 46.0, BulletManager.AreaHeight - 56.0);
            skull.ArmTimer++;

            if (skull.ArmTimer >= armDuration)
            {
                DetonateDreadlordSkull(manager, d, skull);
                b.Alive = false;
                d.Skulls.RemoveAt(i);
            }
        }
    }

    private static void DetonateDreadlordSkull(BulletManager manager, DreadlordState d, DreadlordSkull skull)
    {
        double x = skull.Bullet.X;
        double y = skull.Bullet.Y;
        int count = skull.Heavy ? 18 : 14;
        double step = Math.Tau / count;
        double baseAngle = skull.Heading + (skull.Parity % 2 == 0 ? 0.0 : step * 0.5);

        double outerStart = skull.Heavy ? 3.25 : 3.10;
        double outerCruise = skull.Heavy ? 2.45 : 2.35;
        double innerCap = skull.Heavy ? 2.25 : 2.15;

        for (int i = 0; i < count; i++)
        {
            // 外层快刃：紫红鳞弹，爆发冲出后平稳巡航
            double outerAngle = baseAngle + i * step;
            BulletEntity blade = Shot(manager, x, y, outerAngle, outerStart,
                                      BulletKind.Scale, 2.6, DreadlordBlade, lifetime: 480);
            blade.Brake = 0.025;
            blade.BrakeFloor = outerCruise;

            // 内层慢焰：错开半格的青色米弹，慢起步并缓加速到巡航上限
            double innerAngle = outerAngle + step * 0.5;
            BulletEntity flame = Shot(manager, x, y, innerAngle, 0.95,
                                      BulletKind.Rice, 2.5, DreadlordFlame, lifetime: 540);
            flame.Accel = 0.016;
            flame.MaxSpeed = innerCap;
        }

        d.Ripples.Add((x, y, 0, skull.Heavy));
    }

    private static void RebuildDreadlordVisuals(DreadlordState d, int timer, int local,
                                                double leftX, double rightX, double sigilY)
    {
        DreadlordVisual fx = d.Visual;
        fx.Sigils.Clear();
        fx.Telegraphs.Clear();
        fx.Ripples.Clear();
        fx.Trails.Clear();

        // 1) 两侧死灵术印（覆盖主炮蓄力 + 外展双翼挥镰，之后平滑淡出）
        int sigilEnd = d.WavePhase2 ? 178 : 180;
        if (local >= 10 && local <= sigilEnd)
        {
            double fadeIn = Math.Clamp((local - 10) / 18.0, 0.0, 1.0);
            double fadeOut = Math.Clamp((sigilEnd - local) / 18.0, 0.0, 1.0);
            double alpha = Math.Min(fadeIn, fadeOut);
            double rot = timer * 0.045;

            double leftCharge = ChargePulse(local, d.WavePhase2 ? 30 : 34);
            double rightCharge = ChargePulse(local, d.WavePhase2 ? 50 : 56);
            if (d.WavePhase2)
            {
                double pairCharge = ChargePulse(local, 94);
                leftCharge = Math.Max(leftCharge, pairCharge);
                rightCharge = Math.Max(rightCharge, pairCharge);
            }
            // 双翼骸镰起手时双印同步高光脉动
            double scytheCharge = ChargePulse(local, d.WavePhase2 ? 118 : 114);
            leftCharge = Math.Max(leftCharge, scytheCharge);
            rightCharge = Math.Max(rightCharge, scytheCharge);

            fx.Sigils.Add(new DreadlordSigil(leftX, sigilY, alpha, rot, leftCharge));
            fx.Sigils.Add(new DreadlordSigil(rightX, sigilY, alpha, -rot, rightCharge));
        }

        // 2) 蓄爆缩圈预警
        foreach (DreadlordSkull skull in d.Skulls)
        {
            if (!skull.Arming)
                continue;
            double progress = Math.Clamp(skull.ArmTimer / 24.0, 0.0, 1.0);
            fx.Telegraphs.Add(new DreadlordTelegraph(
                skull.Bullet.X, skull.Bullet.Y, progress, timer * 0.11 + skull.Parity, skull.Heavy));
        }

        // 3) 引爆冲击涟漪（18 帧扩散淡出）
        for (int i = d.Ripples.Count - 1; i >= 0; i--)
        {
            var r = d.Ripples[i];
            int nextAge = r.Age + 1;
            if (nextAge > 18)
            {
                d.Ripples.RemoveAt(i);
                continue;
            }
            d.Ripples[i] = (r.X, r.Y, nextAge, r.Heavy);
            fx.Ripples.Add(new DreadlordRipple(r.X, r.Y, nextAge / 18.0, r.Heavy));
        }

        // 4) 飞行残影（纯渲染层尾迹，不占弹幕对象池）
        for (int i = d.Trails.Count - 1; i >= 0; i--)
        {
            var t = d.Trails[i];
            double nextAlpha = t.Alpha - 0.075;
            if (nextAlpha <= 0.0)
            {
                d.Trails.RemoveAt(i);
                continue;
            }
            d.Trails[i] = (t.X, t.Y, nextAlpha, t.Heavy);
            fx.Trails.Add(new DreadlordTrail(t.X, t.Y, nextAlpha, t.Heavy));
        }
    }

    private static double ChargePulse(int local, int fireFrame)
    {
        int delta = fireFrame - local;
        if (delta is < 0 or > 14)
            return 0.0;
        return 1.0 - delta / 14.0;
    }
}
