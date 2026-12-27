using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Assets;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    private const double BreachDegree = Math.PI / 180;
    private const double BreachY = Height * .22;
    internal const int BreachMemoryFirst = 54, BreachMemorySpacing = 156, BreachMemoryCount = 10;
    internal const int BreachMemoryDisplaySpan = 138;
    private const int MemoryDuration = 132;
    internal const int BreachPhaseShift = 1152;
    private const int FractureStart = 460 + BreachPhaseShift;
    private const int ClosingStart = 1206 + BreachPhaseShift;
    private const int CurtainStart = 756 + BreachPhaseShift;
    private const int CurtainSurge = 1176 + BreachPhaseShift;
    internal const int BreachCollapse = 1648 + BreachPhaseShift;
    internal const int BreachShakeStart = BreachCollapse + 16;
    internal const int BreachFlash = BreachShakeStart + 48;
    internal const int BreachDuration = BreachFlash + 94;
    internal const int BreachPassageStart = 794 + BreachPhaseShift;
    internal const int BreachPierceStart = 844 + BreachPhaseShift;
    internal const int BreachPierceInterval = 96;
    internal const double BreachPassageY = 590, BreachPassageHalfHeight = 20, BreachPassageHalfWidth = 31;

    internal static readonly BulletColor BreachViolet = new(188, 100, 255);
    internal static readonly BulletColor BreachBlue = new(124, 173, 255);
    internal static readonly BulletColor BreachCrossColor = new(255, 69, 144);
    internal static readonly BulletColor BreachAmber = new(255, 195, 63);
    private static readonly BulletColor MemoryGold = new(255, 218, 67);
    private static readonly BulletColor MemoryGreen = new(121, 225, 105);
    private static readonly BulletColor MemoryJade = new(81, 218, 153);
    private static readonly BulletColor MemoryBacteJade = new(75, 212, 131);
    private static readonly BulletColor MemoryBacteSeafoam = new(74, 218, 220);
    private static readonly BulletColor MemoryBactePearl = new(222, 236, 219);
    private static readonly BulletColor MemoryBacteLilac = new(167, 139, 219);
    private static readonly BulletColor MemoryBlood = new(255, 79, 100);
    private static readonly BulletColor MemorySilver = new(242, 240, 250);

    internal static readonly (double X, double Y, BulletColor Color)[] BreachCampaignEmitters =
    [
        (7, .18 * Height, new(255, 68, 76)), (7, .36 * Height, new(255, 146, 54)),
        (7, .54 * Height, new(255, 220, 62)), (7, .72 * Height, new(92, 224, 104)),
        (Width - 7, .27 * Height, new(62, 220, 226)), (Width - 7, .45 * Height, new(78, 142, 255)),
        (Width - 7, .63 * Height, new(190, 104, 255)),
    ];

    internal readonly record struct BreachMemoryMeta(string Label, BulletColor Color, BulletColor Accent);

    internal static readonly BreachMemoryMeta[] BreachMemories =
    [
        new("01 · 时符「Riftwalker」", RiftPurple, RiftBlue),
        new("02 · 林符「Wyld Woods」", MemoryGreen, new(216, 255, 176)),
        new("03 · 沼符「Leech Supreme」", MemoryJade, new(214, 255, 238)),
        new("04 · 镜符「Mirrorverse」", MirrorCyan, MirrorRose),
        new("05 · 电符「Volt Harvest」", VoltRed, VoltGold),
        new("06 · 政符「Barry's Campaign」", MemoryGold, new(78, 142, 255)),
        new("07 · 晶符「Living Stillness」", Glacier, Frost),
        new("08 · 瘴符「Bacte's Pandemoglob」", MemoryBacteJade, MemoryBacteLilac),
        new("09 · 血符「Riftstalker's Mania」", MemoryBlood, MemorySilver),
        new("10 · 智符「Shen's Hive Mind」", HiveMindState.ChaosViolet, HiveMindState.AlbedoCyan),
    ];

    internal static int BreachMemoryStartFrame(int index) => BreachMemoryFirst + index * BreachMemorySpacing;

    private static readonly (int Frame, double X)[] BreachPassageTurns =
    [
        (918 + BreachPhaseShift, .50), (1038 + BreachPhaseShift, .28), (1074 + BreachPhaseShift, .28),
        (1248 + BreachPhaseShift, .61), (1290 + BreachPhaseShift, .61), (1424 + BreachPhaseShift, .38),
        (1464 + BreachPhaseShift, .38), (1612 + BreachPhaseShift, .65),
    ];

    private static readonly (BulletColor Color, string Column)[] BreachRainbow =
    [
        (new(255, 63, 76), "02"), (new(255, 144, 41), "14"), (new(255, 225, 65), "13"),
        (new(76, 224, 83), "10"), (new(80, 229, 241), "08"), (new(77, 119, 255), "06"),
        (new(189, 91, 255), "04"),
    ];
    private static readonly int[] BreachPierceOffsets = [0, -20, 14, -9, 22, 0, -16, 18];

    internal static BulletColor BreachRainbowColor(int index) => BreachRainbow[index % BreachRainbow.Length].Color;

    internal readonly record struct BreachPose(double Width, double Length, double Tilt)
    {
        public (double X, double Y) Point(double across, double along)
        {
            double sine = Math.Sin(Tilt), cosine = Math.Cos(Tilt);
            return (Center + across * cosine + along * sine, BreachY - across * sine + along * cosine);
        }

        public (double X, double Y) Emitter(int side) => Point(side * Width / 2, Length * .29);
    }

    private readonly record struct BreachVolley(int Frame, int Tilt, int Opening, int Spread,
        int Count, double Speed, int CrossAfter = -1, int Shift = 0, int Layers = 1)
    {
        public double Heading(int side) => Down - (side * Opening + Tilt * .48 + Shift) * BreachDegree;
    }

    private static readonly BreachVolley[] BreachVolleys =
    [
        new(528 + BreachPhaseShift,   0, 18, 28, 11, .37, 35),
        new(597 + BreachPhaseShift, -20, 24, 32, 12, .39, 35),
        new(666 + BreachPhaseShift,  21, 30, 35, 12, .40, 35),
        new(735 + BreachPhaseShift, -16, 21, 29, 11, .38, 35),
        new(804 + BreachPhaseShift,  18, 23, 38, 17, .43, 35, Layers: 3),
        new(873 + BreachPhaseShift, -23, 25, 40, 17, .44, 35, Layers: 3),
        new(942 + BreachPhaseShift,  22, 18, 37, 18, .44, 35, Layers: 3),
        new(1011 + BreachPhaseShift,-18, 23, 42, 18, .45, 35, Layers: 3),
        new(1080 + BreachPhaseShift, 19, 24, 40, 19, .46, 35, Layers: 3),
        new(1149 + BreachPhaseShift,  0, 18, 41, 19, .46, 35, Layers: 3),
        new(1256 + BreachPhaseShift,-22, 21, 43, 20, .46, Layers: 3),
        new(1325 + BreachPhaseShift, 22, 22, 44, 20, .47, 0, Layers: 4),
        new(1394 + BreachPhaseShift,  0, 20, 44, 21, .48, 28, Shift: -12, Layers: 4),
        new(1439 + BreachPhaseShift,  0, 22, 45, 21, .49, 28, Layers: 4),
        new(1484 + BreachPhaseShift,  0, 20, 45, 21, .50, 28, Shift: 12, Layers: 4),
    ];

    internal sealed class MemoryVoltRail(int launchFrame, int side)
    {
        public const int SparkAge = 28, SparkWarning = 14;
        public readonly int LaunchFrame = launchFrame;
        public readonly int Side = side;
        public readonly List<BulletEntity> LeftTrack = [];
        public readonly List<BulletEntity> RightTrack = [];
        public BulletEntity Terminal(int wing) => wing < 0 ? LeftTrack[0] : RightTrack[0];
    }

    internal sealed class MemoryCrystalSnake
    {
        private readonly Vector2[] _path = new Vector2[72];
        private readonly float[] _distance = new float[72];
        private readonly float _spacing;
        public readonly BulletEntity[] Scales;
        public readonly int Start, Freeze, Crack;
        public readonly bool Far;
        public int Broken;

        public MemoryCrystalSnake(BulletManager manager, int startFrame, bool far)
        {
            Start = startFrame;
            Far = far;
            Freeze = startFrame + 36;
            Crack = Freeze + 10;
            for (int i = 1; i < _path.Length; i++)
            {
                float u = (i - 1f) / (_path.Length - 2);
                float x = 80f + 416f * u;
                float y = (far ? 292f : 226f) + (far ? -48f : 54f) * MathF.Sin(u * MathF.Tau + .4f) - 14f * u;
                _path[i] = new(far ? (float)Width - x : x, y);
            }
            _path[0] = new(far ? (float)Width + 24f : -24f, _path[1].Y - 34f);
            for (int i = 1; i < _path.Length; i++)
                _distance[i] = _distance[i - 1] + Vector2.Distance(_path[i - 1], _path[i]);

            float bodyLength = _distance[^1] - _distance[1];
            const int links = 17;
            _spacing = bodyLength / links;
            Scales = new BulletEntity[links + 1];
            for (int i = 0; i < Scales.Length; i++)
            {
                bool head = i == links;
                var scale = BulletEntity.CreateAngle(_path[0].X, _path[0].Y, 0, 0,
                    BulletKind.Scale, head ? 7.5 : 5.5, far ? Glacier : Lapis, 240);
                scale.DrawnBySpell = true;
                scale.IgnoreOffscreen = true;
                scale.Harmless = true;
                scale.CollisionRadius = head ? 8 : 6;
                manager.AddEnemyBullet(scale);
                Scales[i] = scale;
            }
        }

        public void Advance(BulletManager manager, int frame)
        {
            if (frame < Start || Broken >= Scales.Length)
                return;
            if (frame <= Freeze)
            {
                float u = (frame - Start) / (float)(Freeze - Start);
                float headDistance = _distance[^1] * (u + .10f * MathF.Sin(MathF.PI * u));
                for (int i = 0; i < Scales.Length; i++)
                {
                    var scale = Scales[i];
                    if (!scale.Alive || scale.CancelTimer > 0) continue;
                    float d = headDistance - _spacing * (Scales.Length - 1 - i);
                    if (d <= 0) continue;
                    int k = Array.BinarySearch(_distance, d);
                    k = Math.Clamp(k < 0 ? ~k : k, 1, _path.Length - 1);
                    Vector2 v = _path[k] - _path[k - 1];
                    Vector2 p = _path[k - 1] + v * ((d - _distance[k - 1]) / (_distance[k] - _distance[k - 1]));
                    scale.X = p.X;
                    scale.Y = p.Y;
                    scale.Angle = Math.Atan2(v.Y, v.X);
                    scale.Harmless = false;
                }
            }
            if (frame < Crack || (frame - Crack) % 2 != 0)
                return;
            BulletEntity broken = Scales[Broken++];
            if (!broken.Alive || broken.CancelTimer > 0)
                return;
            broken.Alive = false;
            for (int side = -1; side <= 1; side += 2)
            {
                double angle = broken.Angle + side * Down;
                var needle = Shot(manager, broken.X, broken.Y, angle, Far ? 3.2 : 2.95,
                    BulletKind.Knife, 2.5, Far ? Glacier : Frost, 260);
                needle.SlotOverride = "g06_00";
                if (Broken % 3 == 0 && side > 0)
                    CaveCrystal(manager, broken.X, broken.Y, angle - .22, 2.35, 14);
            }
        }
    }

    internal readonly record struct BreachBurstSpark(float X, float Y, float Angle, BulletColor Color);

    internal sealed class BreachState
    {
        private readonly record struct FrozenBullet(BulletEntity Bullet, double BaseX, double BaseY, double BaseAngle, int Seed);
        private readonly Vine[] _memoryVines =
        [
            new(Center - .09 * Width, BreachY + 12, -.32 * Width, .25 * Height, .90),
            new(Center + .09 * Width, BreachY + 12, .32 * Width, .25 * Height, -.90),
            new(Center - .04 * Width, BreachY + 22, -.19 * Width, .32 * Height, -.72),
            new(Center + .04 * Width, BreachY + 22, .19 * Width, .32 * Height, .72),
        ];
        private readonly List<BulletEntity> _riftBullets = [];
        private readonly List<VineShot> _vineShots = [];
        private readonly List<Mine> _leechMines = [];
        private readonly List<(BulletEntity Bullet, double EdgeX)> _mirrorNeedles = [];
        private readonly List<(BulletEntity Bullet, double Curve)> _bacteCurling = [];
        private readonly List<(BulletEntity Bullet, int Phase, double LitSpeed, double DimSpeed, BulletColor Color)> _hiveBullets = [];
        private readonly List<FrozenBullet> _frozenBullets = [];

        public int Frame { get; private set; }
        public BreachPose Pose => BreachPoseAt(Frame);
        public readonly List<BreachColumn> Columns = new(BreachColumnCount);
        public float CollapseShake { get; private set; }
        public readonly List<BreachBurstSpark> BurstSparks = new(56);

        // Visual cues exposed to BreachView so each of the 10 sequential echoes reads unmistakably.
        public int ActiveMemoryIndex { get; private set; } = -1;
        public int ActiveMemoryAge { get; private set; }
        public int RiftRewindFrame { get; private set; } = -1;
        public Vector2 RiftPlatformPos { get; private set; }
        public float RiftPlatformAlpha { get; private set; }
        public float VineAlpha { get; private set; }
        public float VineOuterGrowth { get; private set; }
        public float VineInnerGrowth { get; private set; }
        public readonly List<Ripple> LeechRipples = [];
        public float MirrorAlpha { get; private set; }
        public readonly List<MirrorImpact> MirrorImpacts = [];
        public readonly List<MemoryVoltRail> VoltRails = [];
        public float CampaignAlpha { get; private set; }
        public double CampaignBalance { get; private set; }
        public readonly List<MemoryCrystalSnake> CrystalSnakes = [];
        public float BacteAlpha { get; private set; }
        public double BacteAngle { get; private set; }
        public float ManiaWarn { get; private set; }
        public double ManiaClawTilt { get; private set; }
        public float HiveAlpha { get; private set; }
        public float HiveWarn { get; private set; }
        public int HiveActivePhase { get; private set; }
        public int HiveFlipCount { get; private set; }
        public readonly List<HiveMindState.GhostBulletVisual> HiveGhosts = [];
        public readonly List<HiveMindState.ToggleWave> HiveWaves = [];

        public int MemoryVineCount => _memoryVines.Length;

        public (double X, double Y) SampleMemoryVine(int vineIndex, double fraction)
        {
            Vine vine = _memoryVines[vineIndex];
            var (x, y, _) = vine.Sample(Math.Clamp(fraction, 0, 1) * vine.Length);
            return (x, y);
        }

        public void Advance(BulletManager manager, int frame, double playerX, double playerY)
        {
            Frame = frame;
            if (frame >= BreachCollapse)
            {
                AdvanceFinale(manager, frame);
                return;
            }

            UpdateMemoryTrackers(manager, frame);

            ActiveMemoryIndex = -1;
            for (int card = 0; card < BreachMemoryCount; card++)
            {
                int tick = frame - BreachMemoryStartFrame(card);
                if (tick is >= 0 and < BreachMemoryDisplaySpan)
                {
                    ActiveMemoryIndex = card;
                    ActiveMemoryAge = tick;
                }
                if (tick is >= 0 and < MemoryDuration)
                    Memory(manager, frame, card, tick);
            }

            if (StartsBreachColumn(frame))
                Columns.Add(new BreachColumn(manager, frame, playerX, playerY));
            for (int i = Columns.Count - 1; i >= 0; i--)
            {
                BreachColumn column = Columns[i];
                column.Advance(manager, frame - column.StartFrame);
                if (column.Finished) Columns.RemoveAt(i);
            }

            int curtain = BreachCurtainBeat(frame);
            if (curtain >= 0)
                EmitCurtain(manager, frame, curtain);

            int pierce = frame - BreachPierceStart;
            if (pierce >= 0 && pierce % BreachPierceInterval == 0 && pierce / BreachPierceInterval < BreachPierceOffsets.Length)
                EmitPiercingBeads(manager, frame, pierce / BreachPierceInterval);

            for (int round = 0; round < BreachVolleys.Length; round++)
            {
                BreachVolley volley = BreachVolleys[round];
                int elapsed = frame - volley.Frame;
                const int rippleInterval = 8;
                int layer = elapsed / rippleInterval;
                bool fan = elapsed >= 0 && layer < volley.Layers && elapsed % rippleInterval == 0;
                bool cross = volley.CrossAfter >= 0 && elapsed == volley.CrossAfter;
                if (!fan && !cross)
                    continue;

                var pose = Pose;
                for (int side = -1; side <= 1; side += 2)
                {
                    var (x, y) = pose.Emitter(side);
                    if (fan)
                    {
                        double phase = layer * side * 2.9 * BreachDegree;
                        double speed = Height * (volley.Speed - layer * .019) / 60;
                        double heading = volley.Heading(side) + phase;
                        double spread = (volley.Spread - layer * 2.5) * BreachDegree;
                        int count = volley.Count - layer * 2;
                        for (int i = 0; i < count; i++)
                            BreachShot(manager, frame, x, y, heading + spread * (i / (count - 1.0) - .5),
                                speed, BulletKind.Rice, 2.55, round + layer + i / 3 + (side > 0 ? 3 : 0));
                    }
                    if (cross)
                    {
                        int strands = BreachCrossStrands(frame);
                        for (int strand = 0; strand < strands; strand++)
                        {
                            double angle = BreachCrossHeading(pose, side, strand);
                            double dx = Math.Cos(angle), dy = Math.Sin(angle);
                            for (int bead = 0; bead < 5; bead++)
                            {
                                double offset = Height * (.018 * bead + .009 * strand);
                                BreachShot(manager, frame, x + dx * offset, y + dy * offset, angle, Height * (.46 + strand * .024) / 60,
                                    BulletKind.Knife, 2.65, round + strand + bead + (side > 0 ? 3 : 0));
                            }
                        }
                    }
                }
            }
        }

        private void UpdateMemoryTrackers(BulletManager manager, int frame)
        {
            // 0. Riftwalker gliding golden platform visual
            int riftTick = frame - BreachMemoryStartFrame(0);
            if (riftTick is >= 0 and < 126)
            {
                double u = riftTick / 126.0;
                var (rx, ry) = RiftRoute(0, u);
                RiftPlatformPos = new((float)rx, (float)ry);
                RiftPlatformAlpha = riftTick < 12 ? riftTick / 12f
                    : riftTick > 106 ? MathF.Max(0f, 1f - (riftTick - 106) / 20f) : 1f;
            }
            else
            {
                RiftPlatformAlpha = 0f;
            }

            // 1. Wyld Woods twin pairs of emerald vines
            int vineTick = frame - BreachMemoryStartFrame(1);
            VineOuterGrowth = vineTick < 0 ? 0f : MathF.Min(1f, vineTick / 26f);
            VineInnerGrowth = vineTick < 32 ? 0f : MathF.Min(1f, (vineTick - 32) / 26f);
            VineAlpha = vineTick is < 0 or >= 140 ? 0f
                : vineTick < 14 ? vineTick / 14f
                : vineTick > 112 ? MathF.Max(0f, 1f - (vineTick - 112) / 28f) : 1f;
            for (int i = _vineShots.Count - 1; i >= 0; i--)
            {
                VineShot shot = _vineShots[i];
                BulletEntity b = shot.Bullet;
                if (!b.Alive || b.CancelTimer > 0)
                {
                    _vineShots.RemoveAt(i);
                    continue;
                }
                shot.Distance += shot.Speed;
                var (x, y, angle) = shot.Path.Sample(shot.Distance);
                (b.X, b.Y, b.Angle) = (x, y, angle);
                if (shot.Distance >= shot.Path.Length)
                {
                    Velocity(b, angle, shot.Speed);
                    _vineShots.RemoveAt(i);
                }
            }

            // 2. Leech Supreme swamp mines & ripples
            LeechRipples.RemoveAll(static r => ++r.Age >= 46);
            for (int i = _leechMines.Count - 1; i >= 0; i--)
            {
                Mine mine = _leechMines[i];
                BulletEntity b = mine.Bullet;
                if (!b.Alive || b.CancelTimer > 0)
                {
                    _leechMines.RemoveAt(i);
                    continue;
                }
                if (mine.Charge == 0 && b.Y >= mine.Stop)
                {
                    b.Y = mine.Stop;
                    b.Vy = 0;
                    mine.Charge = 18;
                    LeechRipples.Add(new Ripple(b.X, b.Y, .55, 115));
                }
                else if (mine.Charge > 0 && --mine.Charge == 0)
                {
                    b.Alive = false;
                    _leechMines.RemoveAt(i);
                    double baseAngle = i * .72 + .18 + (frame % 17) * .08;
                    EmitLeechMemoryRing(manager, b.X, b.Y, 14, baseAngle, 3.15, 2.8, new(214, 255, 238));
                    EmitLeechMemoryRing(manager, b.X, b.Y, 7, baseAngle + Math.PI / 7, 2.25, 2.4, MemoryJade);
                    LeechRipples.Add(new Ripple(b.X, b.Y, .95, 175));
                }
            }

            // 3. Mirrorverse panes & needle reflections
            int mirrorTick = frame - BreachMemoryStartFrame(3);
            MirrorAlpha = mirrorTick is < 0 or >= 132 ? 0f
                : mirrorTick < 12 ? mirrorTick / 12f
                : mirrorTick > 106 ? MathF.Max(0f, 1f - (mirrorTick - 106) / 26f) : 1f;
            MirrorImpacts.RemoveAll(impact => frame - impact.Frame >= MirrorImpactFrames);
            for (int i = _mirrorNeedles.Count - 1; i >= 0; i--)
            {
                var (b, edgeX) = _mirrorNeedles[i];
                if (!b.Alive || b.CancelTimer > 0)
                {
                    _mirrorNeedles.RemoveAt(i);
                    continue;
                }
                if ((b.X - edgeX) * b.Vx < 0)
                    continue;
                b.X = 2 * edgeX - b.X;
                b.Vx = -b.Vx;
                b.Angle = Math.Atan2(b.Vy, b.Vx);
                b.Color = MirrorRose;
                MirrorImpacts.Add(new MirrorImpact(edgeX, b.Y, b.Angle, frame));
                _mirrorNeedles.RemoveAt(i);
            }

            // 4. Volt Harvest rails & terminal spark discharges
            for (int i = VoltRails.Count - 1; i >= 0; i--)
            {
                MemoryVoltRail rail = VoltRails[i];
                int age = frame - rail.LaunchFrame;
                if (age == MemoryVoltRail.SparkAge)
                {
                    for (int wing = -1; wing <= 1; wing += 2)
                    {
                        BulletEntity terminal = rail.Terminal(wing);
                        if (!VoltConducts(terminal)) continue;
                        double heading = Math.Atan2(terminal.Vy, terminal.Vx - wing * .44 + rail.Side * .12);
                        for (int k = -1; k <= 1; k++)
                            Shot(manager, terminal.X, terminal.Y, heading + k * .13,
                                5.2 + .18 * Math.Abs(k), BulletKind.Arrow, 2.7, VoltGold, 190);
                    }
                }
                if (age > 175)
                    VoltRails.RemoveAt(i);
            }

            // 5. Barry's Campaign edge emitters glow & oscillating top/bottom balance
            int campaignTick = frame - BreachMemoryStartFrame(5);
            CampaignAlpha = campaignTick is < 0 or >= 134 ? 0f
                : campaignTick < 12 ? campaignTick / 12f
                : campaignTick > 106 ? MathF.Max(0f, 1f - (campaignTick - 106) / 28f) : 1f;
            CampaignBalance = campaignTick < 0 ? 0 : .5 - .5 * Math.Cos(Math.Clamp(campaignTick, 0, 120) * Tau / 120);

            // 6. Living Stillness twin crystalline snakes
            for (int i = CrystalSnakes.Count - 1; i >= 0; i--)
            {
                MemoryCrystalSnake snake = CrystalSnakes[i];
                snake.Advance(manager, frame);
                if (snake.Broken >= snake.Scales.Length && frame > snake.Crack + 60)
                    CrystalSnakes.RemoveAt(i);
            }

            // 7. Bacte's Pandemoglob counter-rotating organic blooms
            int bacteTick = frame - BreachMemoryStartFrame(7);
            BacteAlpha = bacteTick is < 0 or >= 134 ? 0f
                : bacteTick < 12 ? bacteTick / 12f
                : bacteTick > 106 ? MathF.Max(0f, 1f - (bacteTick - 106) / 28f) : 1f;
            BacteAngle += bacteTick >= 54 ? -.024 : .024;
            for (int i = _bacteCurling.Count - 1; i >= 0; i--)
            {
                var (b, curve) = _bacteCurling[i];
                if (!b.Alive || b.CancelTimer > 0 || b.Age >= 62)
                {
                    if (b.Alive) b.TurnRate = 0;
                    _bacteCurling.RemoveAt(i);
                    continue;
                }
                b.TurnRate = curve * Math.Max(0, 1 - b.Age / 62.0);
            }

            // 8. Riftstalker's Mania twin claw warnings (main + echo)
            int maniaTick = frame - BreachMemoryStartFrame(8);
            ManiaWarn = maniaTick is >= 10 and < 38 ? (maniaTick - 10) / 28f
                : maniaTick is >= 54 and < 82 ? (maniaTick - 54) / 28f : 0f;

            // 9. Shen's Hive Mind dual Lights-Out Toggle flips
            int hiveTick = frame - BreachMemoryStartFrame(9);
            HiveAlpha = hiveTick is < 0 or >= 134 ? 0f
                : hiveTick < 12 ? hiveTick / 12f
                : hiveTick > 110 ? MathF.Max(0f, 1f - (hiveTick - 110) / 24f) : 1f;
            HiveWarn = hiveTick is >= 26 and < 48 ? (hiveTick - 26) / 22f
                : hiveTick is >= 70 and < 92 ? (hiveTick - 70) / 22f : 0f;
            if ((hiveTick == 48 && HiveFlipCount == 0) || (hiveTick == 92 && HiveFlipCount == 1))
            {
                HiveFlipCount++;
                HiveActivePhase ^= 1;
                BulletColor waveCol = HiveFlipCount == 1 ? HiveMindState.AlbedoCyan : HiveMindState.CitrinitasGold;
                HiveWaves.Add(new HiveMindState.ToggleWave(new((float)Center, (float)BreachY), 0, 26, 340f, waveCol));
                for (int i = _hiveBullets.Count - 1; i >= 0; i--)
                {
                    var item = _hiveBullets[i];
                    if (!item.Bullet.Alive || item.Bullet.CancelTimer > 0)
                    {
                        _hiveBullets.RemoveAt(i);
                        continue;
                    }
                    bool nowLit = item.Phase == HiveActivePhase;
                    item.Bullet.Harmless = !nowLit;
                    item.Bullet.DrawnBySpell = !nowLit;
                    item.Bullet.SetVelocity(item.Bullet.Angle, nowLit ? item.LitSpeed : item.DimSpeed);
                }
            }
            if (hiveTick == 124)
            {
                for (int i = _hiveBullets.Count - 1; i >= 0; i--)
                {
                    if (_hiveBullets[i].Bullet.Harmless)
                        _hiveBullets[i].Bullet.Alive = false;
                }
                _hiveBullets.Clear();
            }
            HiveGhosts.Clear();
            for (int i = _hiveBullets.Count - 1; i >= 0; i--)
            {
                var item = _hiveBullets[i];
                if (!item.Bullet.Alive || item.Bullet.CancelTimer > 0)
                {
                    _hiveBullets.RemoveAt(i);
                    continue;
                }
                if (item.Bullet.Harmless)
                    HiveGhosts.Add(new HiveMindState.GhostBulletVisual(
                        new((float)item.Bullet.X, (float)item.Bullet.Y), item.Bullet.Angle,
                        item.Bullet.Kind, (float)item.Bullet.VisualRadius, item.Color));
            }
            for (int i = HiveWaves.Count - 1; i >= 0; i--)
            {
                var w = HiveWaves[i];
                if (w.Age + 1 >= w.MaxAge) HiveWaves.RemoveAt(i);
                else HiveWaves[i] = w with { Age = w.Age + 1 };
            }
        }

        private static void EmitLeechMemoryRing(BulletManager manager, double x, double y, int count,
            double startAngle, double speed, double radius, BulletColor color)
        {
            for (int i = 0; i < count; i++)
            {
                double a = startAngle + i * Tau / count;
                var b = Shot(manager, x + 5 * Math.Cos(a), y + 5 * Math.Sin(a), a, speed,
                    BulletKind.Circle, radius, color, 420);
                b.Brake = .014;
                b.BrakeFloor = 1.05;
            }
        }

        private void EmitCurtain(BulletManager manager, int frame, int beat)
        {
            // Adjacent rows drift against each other. The phase displaces the seams down the field.
            int hand = beat % 2 == 0 ? 1 : -1;
            double phase = beat * .39;
            for (int lane = -2; lane <= 21; lane++)
            {
                double wave = Math.Sin(lane * .86 + phase);
                double x = Width * (lane + .5) / 20 + hand * (7 + 8 * Math.Sin(phase));
                double y = -18 + 12 * wave;
                double speed = Height * (.32 + .037 * (1 + wave)) / 60;
                double angle = Down + hand * (.20 + .12 * Math.Cos(lane * .58 + phase));
                BreachShot(manager, frame, Math.Clamp(x, -56, Width + 56), y, angle, speed,
                    hand > 0 ? BulletKind.Scale : BulletKind.Arrow, 2.25, beat / 2 + (lane + 2) / 3 + beat % 2 * 3);
            }
        }

        private void EmitPiercingBeads(BulletManager manager, int frame, int pulse)
        {
            const int flight = 96;
            var (originX, originY) = Pose.Emitter(pulse % 2 == 0 ? -1 : 1);
            // A short line crosses one part of the opening. It aims at the spell geometry.
            for (int bead = 0; bead < 4; bead++)
            {
                int travel = flight + bead * 4;
                double targetX = BreachPassageX(frame + travel) + BreachPierceOffsets[pulse] + (bead - 1.5) * 3;
                double dx = targetX - originX, dy = BreachPassageY - originY;
                BreachRainbowShot(manager, originX, originY, Math.Atan2(dy, dx), double.Hypot(dx, dy) / travel,
                    BulletKind.Circle, 3.1, pulse);
            }
        }

        private void Memory(BulletManager manager, int frame, int card, int tick)
        {
            var (leftX, leftY) = Pose.Emitter(-1);
            var (rightX, rightY) = Pose.Emitter(1);
            switch (card)
            {
                case 0: // 时符「Riftwalker」：三轮公转螺旋环 + 巡游星火轨迹 + REWIND 时间回溯复制
                    if (tick is 0 or 20 or 40)
                    {
                        double phase = tick * .038 + .18;
                        for (int i = 0; i < 18; i++)
                        {
                            double angle = phase + i * Tau / 18;
                            if (Math.Abs(Math.IEEERemainder(angle - Down, Tau)) < .26) continue;
                            BulletColor col = i % 3 == 0 ? RiftPurple : i % 3 == 1 ? RiftBlue : RiftWhite;
                            var b = Shot(manager, Center + 44 * Math.Cos(angle), BreachY + 44 * Math.Sin(angle),
                                angle, 0, BulletKind.Rice, 2.6, col, 380);
                            b.Orbiting = true;
                            b.IgnoreOffscreen = true;
                            b.OrbitCenterX = Center;
                            b.OrbitCenterY = BreachY;
                            b.OrbitAngle = angle;
                            b.OrbitRadius = 44;
                            b.OrbitSpeed = .026;
                            b.OrbitGrow = 1.95;
                            b.OrbitBreak = 24;
                            b.OrbitBreakSpeed = 3.25;
                            b.OrbitBreakInField = true;
                            if (b.Alive) _riftBullets.Add(b);
                        }
                    }
                    else if (tick == 68)
                    {
                        RiftRewindFrame = frame;
                        foreach (BulletEntity orig in _riftBullets)
                        {
                            if (!orig.Alive || orig.CancelTimer > 0 || orig.Orbiting) continue;
                            double ex = orig.X - orig.Vx * 12, ey = orig.Y - orig.Vy * 12;
                            var echo = Shot(manager, ex, ey, orig.Angle, double.Hypot(orig.Vx, orig.Vy),
                                BulletKind.Rice, 2.5, RiftPurple, 300);
                            echo.Vx = orig.Vx;
                            echo.Vy = orig.Vy;
                        }
                        _riftBullets.Clear();
                    }
                    break;

                case 1: // 林符「Wyld Woods」：内外两对绿藤先后蜿蜒生长 + 沿藤爬行叶玉与飘叶
                    if (tick <= 84 && tick % 7 == 0)
                    {
                        int activeVines = tick >= 32 ? 4 : 2;
                        for (int v = 0; v < activeVines; v++)
                        {
                            Vine vine = _memoryVines[v];
                            var (x, y, angle) = vine.Sample(0);
                            BulletColor col = (tick / 7 + v) % 2 == 0 ? new(216, 255, 176) : MemoryGreen;
                            var bead = Shot(manager, x, y, angle, 0, BulletKind.Circle, 2.45, col, 340);
                            if (bead.Alive) _vineShots.Add(new VineShot(bead, vine, 4.4));
                        }
                    }
                    if (tick is 20 or 46 or 72)
                        for (int i = -1; i <= 1; i++)
                            Shot(manager, Center, BreachY + 18, Down + i * .38 + (tick == 46 ? .12 : 0), 3.25,
                                BulletKind.Scale, 2.45, MemoryGreen, 300);
                    break;

                case 2: // 沼符「Leech Supreme」：两波沼雷错拍降落驻留 + 涟漪减速环 + 蛇形苦无
                    if (tick == 0)
                    {
                        (double X, double Stop)[] wave1 = [(142, 246), (Center, 196), (Width - 142, 246)];
                        for (int i = 0; i < wave1.Length; i++)
                        {
                            var bomb = Shot(manager, wave1[i].X, 56, Down, 6.0, BulletKind.Big, 4.8,
                                i == 1 ? new(196, 255, 176) : new(104, 208, 120), 280);
                            if (bomb.Alive) _leechMines.Add(new Mine(bomb, wave1[i].Stop));
                        }
                    }
                    else if (tick == 38)
                    {
                        (double X, double Stop)[] wave2 = [(202, 272), (Width - 202, 272)];
                        for (int i = 0; i < wave2.Length; i++)
                        {
                            var bomb = Shot(manager, wave2[i].X, 56, Down, 5.8, BulletKind.Big, 4.8,
                                i == 0 ? new(196, 255, 176) : new(104, 208, 120), 280);
                            if (bomb.Alive) _leechMines.Add(new Mine(bomb, wave2[i].Stop));
                        }
                    }
                    if (tick is 10 or 32 or 54 or 76)
                        for (int arm = 0; arm < 5; arm++)
                        {
                            var knife = Shot(manager, Center, BreachY, -Down + tick * .024 + arm * Tau / 5,
                                3.55, BulletKind.Knife, 2.45, new(170, 246, 214), 280);
                            knife.WobbleAmp = .85;
                            knife.WobbleFreq = .34;
                        }
                    break;

                case 3: // 镜符「Mirrorverse」：双侧镜壁长驻 + 五轮扫角青针撞镜化玫红交织
                    if (tick is 6 or 22 or 38 or 54 or 70)
                    {
                        int wave = (tick - 6) / 16;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double ox = side < 0 ? leftX : rightX;
                            double oy = side < 0 ? leftY : rightY;
                            double edgeX = side < 0 ? MirrorInset : Width - MirrorInset;
                            double sweep = (wave % 2 == 0 ? 1 : -1) * 26;
                            for (int i = 0; i < 4; i++)
                            {
                                double hitY = Mix(200, 385, i / 3.0) + sweep + wave * 8;
                                var needle = Shot(manager, ox, oy, Aim(ox, oy, edgeX, hitY),
                                    5.7 + i * .30, BulletKind.Arrow, 2.7, MirrorCyan, 260);
                                if (needle.Alive) _mirrorNeedles.Add((needle, edgeX));
                            }
                        }
                    }
                    break;

                case 4: // 电符「Volt Harvest」：三波红黄极性锯齿电网 + 端点金火花 + 六色螺旋米弹
                    if (tick is 6 or 40 or 74)
                    {
                        int wave = (tick - 6) / 34;
                        int side = wave % 2 == 0 ? -1 : 1;
                        double gate = Center + side * (wave == 2 ? 64 : 104);
                        const double halfGap = 68;
                        double vx = -side * .35, vy = 4.55;
                        double heading = Math.Atan2(vy, vx), speed = double.Hypot(vx, vy);
                        BulletColor color = VoltPolarity(side);
                        var rail = new MemoryVoltRail(frame, side);
                        for (int wing = -1; wing <= 1; wing += 2)
                        {
                            List<BulletEntity> track = wing < 0 ? rail.LeftTrack : rail.RightTrack;
                            double edge = gate + wing * halfGap;
                            double limit = wing < 0 ? -48 : Width + 48;
                            int count = 1 + (int)Math.Ceiling((limit - edge) / (wing * 24));
                            for (int i = 0; i < count; i++)
                            {
                                bool terminal = i == 0;
                                double offset = i * 24;
                                int fold = VoltFolds[i % VoltFolds.Length];
                                var b = Shot(manager, edge + wing * offset, 18 + offset * .06 + fold * .7,
                                    heading, speed, terminal ? BulletKind.Circle : BulletKind.Scale,
                                    terminal ? 3.2 : 2.5, color, 210);
                                b.IgnoreOffscreen = true;
                                track.Add(b);
                            }
                        }
                        VoltRails.Add(rail);
                    }
                    if (tick is 52 or 68 or 84)
                    {
                        double phase = tick * .045;
                        for (int arm = 0; arm < VoltSpiralColors.Length; arm++)
                        {
                            double a = phase + arm * Tau / VoltSpiralColors.Length;
                            Shot(manager, Center + 24 * Math.Cos(a), BreachY + 24 * Math.Sin(a),
                                a, 3.15, BulletKind.Rice, 2.5, VoltSpiralColors[arm], 240).TurnRate = .0028;
                        }
                    }
                    break;

                case 5: // 政符「Barry's Campaign」：左右七色发弹点按天平潮汐交替对射弯曲弧线
                    if (tick is 4 or 14 or 24 or 34 or 74 or 84 or 94)
                        for (int i = 0; i < 4; i++)
                        {
                            var (x, y, color) = BreachCampaignEmitters[i];
                            double phase = tick * .038 + i * .55;
                            Shot(manager, x + 6, y, Math.Sin(phase) * .68, 3.25,
                                BulletKind.Circle, 2.5, color, 280).TurnRate = .0036;
                        }
                    if (tick is 38 or 48 or 58 or 68 or 78)
                        for (int i = 4; i < BreachCampaignEmitters.Length; i++)
                        {
                            var (x, y, color) = BreachCampaignEmitters[i];
                            double phase = tick * .038 + i * .55;
                            Shot(manager, x - 6, y, Math.PI + Math.Sin(phase) * .64, 3.05,
                                BulletKind.Circle, 2.45, color, 280).TurnRate = -.0036;
                        }
                    break;

                case 6: // 晶符「Living Stillness」：蓝/青双晶蛇镜像蜿蜒定格崩裂 + 晶雨
                    if (tick == 0)
                        CrystalSnakes.Add(new MemoryCrystalSnake(manager, frame, far: false));
                    if (tick == 36)
                        CrystalSnakes.Add(new MemoryCrystalSnake(manager, frame, far: true));
                    if (tick is 24 or 62)
                    {
                        double opening = tick == 24 ? 176 : Width - 176;
                        for (double x = 24; x < Width; x += 48)
                            if (Math.Abs(x - opening) > 76)
                                CaveCrystal(manager, x, -10 - 14 * Math.Cos(x / 60), Down, 2.85, 15);
                    }
                    break;

                case 7: // 瘴符「Bacte's Pandemoglob」：顺/逆双轮三叶旋卷花瓣 + 紫膜蜕皮弧
                    if (tick <= 39 && tick % 3 == 0)
                        EmitBacteMemorySample(manager, tick / 3, hand: 1, baseHeading: .35);
                    if (tick is >= 48 and <= 64 && tick % 2 == 0)
                    {
                        double u = (tick - 48) / 16.0;
                        double hubY = 212;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double a = Down + Math.PI + side * (Math.PI - .42 * Math.PI) * u;
                            var b = Shot(manager, Center + 30 * Math.Cos(a), hubY + 30 * Math.Sin(a),
                                a, 2.95, BulletKind.Scale, 2.5, MemoryBacteLilac, 240);
                            b.Accel = .007;
                        }
                    }
                    if (tick is >= 66 and <= 102 && (tick - 66) % 3 == 0)
                        EmitBacteMemorySample(manager, (tick - 66) / 3, hand: -1, baseHeading: 1.15);
                    break;

                case 8: // 血符「Riftstalker's Mania」：三拍红银双缺口环 + 主爪/回响双血爪
                    if (tick is 6 or 44 or 82)
                    {
                        double hubY = BreachY + 28;
                        double swing = tick == 6 ? .30 : tick == 44 ? -.30 : .18;
                        EmitManiaMemoryRing(manager, hubY, false, Down + swing, -Down + swing * .7);
                        EmitManiaMemoryRing(manager, hubY, true, Down + swing, -Down + swing * .7);
                    }
                    if (tick == 10) ManiaClawTilt = 28 * BreachDegree;
                    if (tick == 54) ManiaClawTilt = 16 * BreachDegree;
                    if (tick is 38 or 82)
                    {
                        double hubY = BreachY + 28;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double angle = Down - side * ManiaClawTilt;
                            double dx = Math.Cos(angle), dy = Math.Sin(angle);
                            for (int tine = -1; tine <= 1; tine++)
                                for (int i = 0; i < 7; i++)
                                {
                                    double u = i / 6.0;
                                    double along = 24 + 74 * u + (1 - Math.Abs(tine)) * 10 * u;
                                    double across = side * (12 + tine * (8 + 6 * u) + 42 * u * (1 - u) - 10 * u * u);
                                    var needle = Shot(manager, Center + along * dx + across * dy,
                                        hubY + along * dy - across * dx, angle, 6.2,
                                        BulletKind.Arrow, 2.7, MemoryBlood, 140);
                                    needle.SlotOverride = "g06_02";
                                }
                        }
                    }
                    break;

                case 9: // 智符「Shen's Hive Mind」：双阶炼金双相位弹阵 + 两轮 Lights-Out 亮灭翻转
                    if (tick is 0 or 14 or 28 or 42 or 56 or 70)
                    {
                        int beat = tick / 14;
                        bool warm = tick >= 42;
                        double rotA = beat * .24;
                        double rotB = -beat * .24 + Math.PI / 8;
                        BulletColor colA = warm ? HiveMindState.RubedoCrimson : HiveMindState.ChaosViolet;
                        BulletColor colB = warm ? HiveMindState.CitrinitasGold : HiveMindState.AlbedoCyan;
                        for (int i = 0; i < 8; i++)
                        {
                            SpawnHiveMemory(manager, 0, rotA + i * Tau / 8, 3.15, BulletKind.Scale, colA, .0044);
                            SpawnHiveMemory(manager, 1, rotB + i * Tau / 8, 3.25, BulletKind.Rice, colB, -.0044);
                        }
                        if (beat is 1 or 4)
                            for (int i = 0; i < 6; i++)
                                SpawnHiveMemory(manager, beat == 1 ? 1 : 0, .28 + i * Tau / 6, 3.05,
                                    BulletKind.Circle, HiveMindState.CitrinitasGold, 0);
                    }
                    break;
            }
        }

        private void EmitBacteMemorySample(BulletManager manager, int sample, int hand, double baseHeading)
        {
            const int maxSample = 13;
            double u = 1 - sample / (double)maxSample;
            double waist = Math.Sin(Math.PI * u);
            double bend = hand * (1.02 * u + .16 * waist);
            double opening = (.27 + .13 * u) * waist;
            double speed = 2.05 + 1.35 * u;
            double hubY = 212;
            for (int blade = 0; blade < 3; blade++)
            {
                double axis = baseHeading + blade * Tau / 3 + bend;
                double curve = hand * (.0045 + .0055 * u);
                if (sample == 0 || sample == maxSample)
                {
                    var b = Shot(manager, Center + 28 * Math.Cos(axis), hubY + 28 * Math.Sin(axis),
                        axis + hand * .12, speed, sample == 0 ? BulletKind.Circle : BulletKind.Rice,
                        2.7, sample == 0 ? MemoryBactePearl : MemoryBacteJade, 260);
                    b.Accel = .008;
                    b.MaxSpeed = 4.5;
                    if (b.Alive) _bacteCurling.Add((b, curve));
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    double a = axis + side * opening;
                    BulletColor col = side > 0
                        ? (sample % 4 == 0 ? MemoryBacteLilac : MemoryBacteSeafoam)
                        : MemoryBacteJade;
                    var b = Shot(manager, Center + 28 * Math.Cos(a), hubY + 28 * Math.Sin(a),
                        a + hand * .12, speed, BulletKind.Rice, 2.55, col, 260);
                    b.Accel = .008;
                    b.MaxSpeed = 4.5;
                    if (b.Alive) _bacteCurling.Add((b, curve));
                }
            }
        }

        private static void EmitManiaMemoryRing(BulletManager manager, double hubY, bool inward,
            double mainGate, double returnGate)
        {
            double radius = inward ? 390 : 44;
            double speed = inward ? 3.15 : 3.55;
            int life = inward ? (int)((radius - 20) / speed) : 220;
            const int count = 30;
            for (int i = 0; i < count; i++)
            {
                double angle = Down + (i - count / 2.0 + (inward ? .5 : 0)) * Tau / count;
                if (Math.Abs(Math.IEEERemainder(angle - mainGate, Tau)) < 22 * BreachDegree ||
                    Math.Abs(Math.IEEERemainder(angle - returnGate, Tau)) < 22 * BreachDegree)
                    continue;
                var bead = Shot(manager, Center + radius * Math.Cos(angle), hubY + radius * Math.Sin(angle),
                    inward ? angle + Math.PI : angle, speed, BulletKind.Circle, 2.75,
                    inward ? MemorySilver : MemoryBlood, life);
                bead.IgnoreOffscreen = inward;
            }
        }

        private void SpawnHiveMemory(BulletManager manager, int phase, double angle, double litSpeed,
            BulletKind kind, BulletColor color, double turnRate)
        {
            bool lit = phase == HiveActivePhase;
            double dimSpeed = litSpeed * .66;
            var b = BulletEntity.CreateAngle(Center, BreachY, angle, lit ? litSpeed : dimSpeed,
                kind, 2.45, color, 260);
            if (Math.Abs(turnRate) > 1e-6)
            {
                b.TurnRate = turnRate;
                b.TurnFrames = 48;
            }
            b.Harmless = !lit;
            b.DrawnBySpell = !lit;
            int prev = manager.EnemyBullets.Count;
            manager.AddEnemyBullet(b);
            if (manager.EnemyBullets.Count == prev) return;
            _hiveBullets.Add((b, phase, litSpeed, dimSpeed, color));
        }

        private void AdvanceFinale(BulletManager manager, int frame)
        {
            // Beat 1 (BreachCollapse): Suddenly freeze all bullets in mid-air.
            if (frame == BreachCollapse)
            {
                _frozenBullets.Clear();
                BurstSparks.Clear();
                int seed = 1;
                foreach (BulletEntity b in manager.EnemyBullets)
                {
                    if (!b.Alive || b.CancelTimer > 0) continue;
                    b.Vx = 0;
                    b.Vy = 0;
                    b.Ax = 0;
                    b.Ay = 0;
                    b.Accel = 0;
                    b.TurnRate = 0;
                    b.WobbleAmp = 0;
                    b.Orbiting = false;
                    b.Harmless = true;
                    b.IgnoreOffscreen = true;
                    b.Lifetime = Math.Max(b.Lifetime, b.Age + 160);
                    _frozenBullets.Add(new FrozenBullet(b, b.X, b.Y, b.Angle, seed++));
                }
                CollapseShake = 0f;
                return;
            }

            // Beat 2 (BreachShakeStart .. BreachFlash - 1): Escalating out-of-phase tremor.
            if (frame >= BreachShakeStart && frame < BreachFlash)
            {
                double t = (frame - BreachShakeStart) / (double)(BreachFlash - BreachShakeStart);
                CollapseShake = (float)t;
                double amp = .65 + 6.0 * t * t;
                double rotAmp = .04 + .26 * t * t;
                foreach (var entry in _frozenBullets)
                {
                    BulletEntity b = entry.Bullet;
                    if (!b.Alive || b.CancelTimer > 0) continue;
                    double sx = Math.Sin(frame * 1.93 + entry.Seed * 3.17) * Math.Cos(frame * .71 + entry.Seed);
                    double sy = Math.Cos(frame * 2.17 + entry.Seed * 2.41) * Math.Sin(frame * .83 + entry.Seed * 1.7);
                    double sr = Math.Sin(frame * 2.45 + entry.Seed * 4.13);
                    b.X = entry.BaseX + amp * sx;
                    b.Y = entry.BaseY + amp * sy;
                    b.Angle = entry.BaseAngle + rotAmp * sr;
                }
                return;
            }

            // Beat 3 (BreachFlash): All trembling bullets simultaneously shatter & burst outward!
            if (frame == BreachFlash)
            {
                CollapseShake = 0f;
                int total = _frozenBullets.Count;
                const int visualBudget = 140;
                int stride = Math.Max(1, (total + visualBudget - 1) / visualBudget);
                int sparkStep = Math.Max(1, total / 56);
                for (int i = 0; i < total; i++)
                {
                    var entry = _frozenBullets[i];
                    BulletEntity b = entry.Bullet;
                    if (!b.Alive || b.CancelTimer > 0) continue;
                    b.X = entry.BaseX;
                    b.Y = entry.BaseY;
                    b.Angle = entry.BaseAngle;
                    double dist = double.Hypot(b.X - Center, b.Y - BreachY);
                    int delay = Math.Min(8, (int)(dist / 78.0));
                    b.StartCancel(Center, BreachY, delay, b.Color, i % stride == 0);
                    // Keep burst stagger deterministic across replays without coupling to global cancel serial.
                    b.CancelDuration = BulletEntity.CancelDurationBase + i % 3;
                    b.CancelTimer = b.CancelDuration;
                    if (BurstSparks.Count < 56 && i % sparkStep == 0 &&
                        b.X is >= 0 and <= Width && b.Y is >= 0 and <= Height)
                    {
                        float angle = (float)Math.Atan2(b.Y - BreachY, b.X - Center);
                        BurstSparks.Add(new BreachBurstSpark((float)b.X, (float)b.Y, angle, b.Color));
                    }
                }
                _frozenBullets.Clear();
                return;
            }

            CollapseShake = 0f;
        }
    }

    internal static double BreachPassageX(int frame)
    {
        for (int i = 1; i < BreachPassageTurns.Length; i++)
        {
            var next = BreachPassageTurns[i];
            if (frame > next.Frame) continue;

            var previous = BreachPassageTurns[i - 1];
            double turn = BreachEase((frame - previous.Frame) / (double)(next.Frame - previous.Frame));
            return Width * Mix(previous.X, next.X, turn);
        }

        return Width * BreachPassageTurns[^1].X;
    }

    private static void BreachShot(BulletManager manager, int frame, double x, double y,
        double angle, double speed, BulletKind kind, double radius, int paletteIndex)
    {
        // Check the sweep where it reaches the bottom. Each layer has different flight times.
        const double padding = 8;
        double vx = speed * Math.Cos(angle), vy = speed * Math.Sin(angle);
        int first = Math.Max(Math.Max(0, BreachPassageStart - frame),
            (int)Math.Ceiling((BreachPassageY - BreachPassageHalfHeight - padding - y) / vy));
        int last = Math.Min(BreachCollapse - frame - 1,
            (int)Math.Floor((BreachPassageY + BreachPassageHalfHeight + padding - y) / vy));
        for (int age = first; age <= last; age++)
            if (Math.Abs(x + vx * age - BreachPassageX(frame + age)) < BreachPassageHalfWidth + padding)
                return;

        BreachRainbowShot(manager, x, y, angle, speed, kind, radius, paletteIndex);
    }

    private static void BreachRainbowShot(BulletManager manager, double x, double y, double angle,
        double speed, BulletKind kind, double radius, int paletteIndex) =>
        manager.AddEnemyBullet(CreateBreachRainbowBullet(x, y, angle, speed, kind, radius, paletteIndex));

    private static BulletEntity CreateBreachRainbowBullet(double x, double y, double angle,
        double speed, BulletKind kind, double radius, int paletteIndex)
    {
        var (color, column) = BreachRainbow[paletteIndex % BreachRainbow.Length];
        var bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, 900);
        bullet.SlotOverride = EnemyBulletSprites.SlotFor(kind)[..^2] + column;
        return bullet;
    }

    private static double BreachEase(double progress)
    {
        double t = Math.Clamp(progress, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static BreachPose BreachPoseAt(int frame)
    {
        double tilt = 0;
        int previousFrame = FractureStart;
        foreach (var volley in BreachVolleys)
        {
            if (frame < volley.Frame)
            {
                tilt = Mix(tilt, volley.Tilt, BreachEase((frame - previousFrame - 30) / (volley.Frame - previousFrame - 30.0)));
                break;
            }
            tilt = volley.Tilt;
            previousFrame = volley.Frame;
        }

        double appear = BreachEase(frame / 44.0);
        double grow = BreachEase((frame - FractureStart) / 62.0);
        double closing = BreachEase((frame - ClosingStart) / (double)(BreachVolleys[^1].Frame - ClosingStart));
        double snap = 1 - BreachEase((frame - (BreachFlash - 22)) / 22.0);
        return new(Width * Mix(.18, .025, closing) * appear * snap,
            Height * Mix(.25, .41, grow) * Mix(1, .32, closing) * appear * snap, tilt * BreachDegree);
    }

    internal static int BreachCurtainBeat(int frame)
    {
        int elapsed = frame - CurtainStart;
        if (elapsed < 0 || frame >= BreachCollapse - 12)
            return -1;
        if (frame < CurtainSurge)
            return elapsed % 15 == 0 ? elapsed / 15 : -1;
        int surge = frame - CurtainSurge;
        return surge % 12 == 0 ? (CurtainSurge - CurtainStart) / 15 + surge / 12 : -1;
    }

    internal static int BreachCrossStrands(int frame) => frame < CurtainStart ? 1 : 3;

    internal static double BreachCrossHeading(BreachPose pose, int side, int strand)
    {
        var (x, y) = pose.Emitter(side);
        // Put the intersection down in the player's lanes, where the preceding V leaves room.
        double crossingX = Center + Width * .13 * Math.Sin(pose.Tilt);
        double crossingY = Height * (.86 + .05 * Math.Sin(3 * pose.Tilt));
        if (strand > 0)
            crossingX -= side * Width * (.08 + strand * .13);
        return Aim(x, y, crossingX, crossingY);
    }

    internal static (BreachPose Pose, double Left, double Right, double Spread, float Strength, int Strands) BreachWarning(int frame)
    {
        foreach (var volley in BreachVolleys)
        {
            int left = volley.Frame - frame;
            if (left is >= 0 and <= 19)
                return (BreachPoseAt(volley.Frame), volley.Heading(-1), volley.Heading(1),
                    volley.Spread * BreachDegree, 1 - left / 20f, volley.CrossAfter == 0 ? BreachCrossStrands(volley.Frame) : 0);
            if (volley.CrossAfter <= 0) continue;
            int cross = left + volley.CrossAfter;
            if (cross is >= 0 and <= 14)
            {
                var pose = BreachPoseAt(volley.Frame + volley.CrossAfter);
                return (pose, 0, 0, 0, 1 - cross / 15f, BreachCrossStrands(volley.Frame + volley.CrossAfter));
            }
        }
        return default;
    }

    internal static void Breach(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not BreachState state)
            boss.ExtraPattern = state = new BreachState();
        if (t == FractureStart - 12 || t == BreachCollapse - 18)
            boss.CueGesture(1.2, special: true);
        state.Advance(manager, t, px, py);
    }
}
