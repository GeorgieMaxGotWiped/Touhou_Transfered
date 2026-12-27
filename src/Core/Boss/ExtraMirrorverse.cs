using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal const int MirrorDuration = 30 * 60;
    internal const double MirrorY = 116;
    internal const double MirrorInset = 14;
    internal const int MirrorImpactFrames = 16;
    private const double MirrorHeadStart = 146;
    internal static readonly BulletColor MirrorCyan = new(87, 232, 255);
    internal static readonly BulletColor MirrorRose = new(255, 94, 175);
    internal static readonly BulletColor MirrorGold = new(255, 201, 112);
    internal static readonly BulletColor MirrorBlue = new(104, 155, 255);
    internal const string MirrorCyanSlot = "g00_08";
    internal const string MirrorRoseSlot = "g00_04";
    internal const string MirrorGoldSlot = "g00_14";
    internal const string MirrorBlueSlot = "g00_06";
    private static readonly (int Launch, double Entry, double Return)[] MirrorCrossSlits =
    [
        // Stagger the sweeps to leave the center of each horizontal opening clear in the lower arena.
        (610, 219, 365), (1190, 362, 219), (1455, 347, 230),
    ];

    private static readonly (double Entry, double Return)[] MirrorSlits =
    [
        (528, 405), (430, 541), (553, 440), (466, 508), (516, 393), (418, 555),
    ];

    private readonly record struct MirrorTuning(double SideSpeed, double SideGap, double SideSlope, int Spacing,
        int Needles, double NeedleSpeed, double CrossSpeed, double CrossGap);

    private static readonly MirrorTuning[] MirrorStages =
    [
        new(3.6, 78, .27, 250, 5, 4.2, 4.8, 54),
        new(3.9, 72, .34, 218, 7, 4.5, 4.8, 54),
        new(4.3, 64, .42, 186, 9, 4.8, 5.2, 44),
    ];

    internal static int MirrorStageAt(int frame) => frame < 450 ? 0 : frame < 1080 ? 1 : 2;

    internal sealed class MirrorState
    {
        public int Frame;
        public int Cycle;
        public MirrorSweep Next = new(72, 0);
        public int CrossCycle;
        public MirrorSweep? NextCross = new(MirrorCrossSlits[0].Launch, 0, cross: true);
        public readonly List<MirrorSweep> Sweeps = [];
        public readonly List<(BulletEntity Bullet, double EdgeX)> Needles = [];
        public readonly List<MirrorImpact> Impacts = [];
    }

    internal readonly record struct MirrorImpact(double X, double Y, double Angle, int Frame);

    internal sealed class MirrorSweep(int launch, int cycle, bool cross = false)
    {
        private readonly MirrorTuning _tuning = MirrorStages[MirrorStageAt(launch)];
        public readonly int Launch = launch;
        public readonly bool Cross = cross;
        public readonly int Side = cross || cycle % 2 == 0 ? 1 : -1;
        public readonly (double Entry, double Return) Slits = cross
            ? (MirrorCrossSlits[cycle].Entry, MirrorCrossSlits[cycle].Return)
            : MirrorSlits[cycle % MirrorSlits.Length];
        public readonly BulletEntity[] Pieces = new BulletEntity[4];

        public double Span => (Cross ? Height : Width) - 2 * MirrorInset;
        public double Breadth => Cross ? Width : Height;
        public BulletColor Incoming => Cross ? MirrorGold : MirrorCyan;
        public BulletColor Reflected => Cross ? MirrorBlue : MirrorRose;
        public string IncomingSlot => Cross ? MirrorGoldSlot : MirrorCyanSlot;
        public string ReflectedSlot => Cross ? MirrorBlueSlot : MirrorRoseSlot;
        public double Speed => Cross ? _tuning.CrossSpeed : _tuning.SideSpeed;
        public int WarningFrames => Cross ? 80 : 66;
        public double HalfGap => Cross ? _tuning.CrossGap : _tuning.SideGap;
        public double Slope => Cross ? (cycle % 2 == 0 ? .23 : -.23) : (cycle % 4 < 2 ? 1 : -1) * _tuning.SideSlope;
        public double Origin(int frame) => -MirrorHeadStart + Speed * (frame - Launch);
        public double FarEdge => ToArena(Span);
        public double ToArena(double distance) => Side > 0 ? MirrorInset + distance : Width - MirrorInset - distance;
        public double Fold(double origin) => Breadth / 2 + (Span - origin) / Slope;
        public int Spacing => _tuning.Spacing;
        public int NeedleCount => _tuning.Needles;
        public double NeedleSpeed(double fraction) => _tuning.NeedleSpeed + .8 * fraction;
        public int Lifetime => (int)Math.Ceiling((2 * Span + 2 * MirrorHeadStart) / Speed);

        public double Gap(double origin)
        {
            double progress = Math.Clamp((origin - Span + 215) / 410, 0, 1);
            return Mix(Slits.Entry, Slits.Return, progress * progress * (3 - 2 * progress));
        }

        public bool IsReflected(double origin, double across) => (across - Fold(origin)) * Slope > 0;

        public (double X, double Y) Point(double along, double across) =>
            Cross ? (across, along) : (along, across);

        public double ReflectedDistance(double origin, double across)
        {
            // Reflect each point at the pane. The crease moves along the line while it turns.
            double unfolded = origin + (across - Breadth / 2) * Slope;
            return ToArena(Math.Min(unfolded, 2 * Span - unfolded));
        }
    }

    internal static void Mirrorverse(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not MirrorState state)
            boss.ExtraPattern = state = new MirrorState();
        state.Frame = t;
        boss.MoveTo(Center + 17 * Math.Sin(t * .024), MirrorY);
        state.Impacts.RemoveAll(impact => t - impact.Frame >= MirrorImpactFrames);
        ReflectMirrorNeedles(state);

        if (t == state.Next.Launch)
        {
            AddMirrorSweep(state, manager, state.Next);
            state.Next = new MirrorSweep(t + state.Next.Spacing, ++state.Cycle);
        }
        if (state.NextCross is { } cross && t == cross.Launch)
        {
            AddMirrorSweep(state, manager, cross);
            state.CrossCycle++;
            state.NextCross = state.CrossCycle < MirrorCrossSlits.Length
                ? new MirrorSweep(MirrorCrossSlits[state.CrossCycle].Launch, state.CrossCycle, cross: true)
                : null;
        }
        for (int i = state.Sweeps.Count - 1; i >= 0; i--)
        {
            MirrorSweep sweep = state.Sweeps[i];
            double origin = sweep.Origin(t);
            if (origin > 2 * sweep.Span + MirrorHeadStart ||
                Array.Exists(sweep.Pieces, static piece => !piece.Alive || piece.CancelTimer > 0))
            {
                foreach (BulletEntity piece in sweep.Pieces)
                    piece.Alive = false;
                state.Sweeps.RemoveAt(i);
                continue;
            }

            double slit = sweep.Gap(origin);
            // 从缺口两端向外展开，反射后的退场反向收束，不移动安全通道。
            double reach = LaserMotion.Reach(t - sweep.Launch, sweep.Lifetime, (int)Math.Ceiling(MirrorHeadStart / sweep.Speed));
            double low = slit - sweep.HalfGap, high = slit + sweep.HalfGap;
            UpdateMirrorBand(sweep, origin, 0, low * (1 - reach), low);
            UpdateMirrorBand(sweep, origin, 2, high, Mix(high, sweep.Breadth, reach));
            if (!sweep.Cross && t == sweep.Launch + 15)
                LaunchMirrorNeedles(boss, manager, state, sweep);
        }
    }

    private static void AddMirrorSweep(MirrorState state, BulletManager manager, MirrorSweep sweep)
    {
        for (int i = 0; i < sweep.Pieces.Length; i++)
        {
            var beam = BulletEntity.CreateAngle(Center, 0, 0, 0, BulletKind.Beam, 4, sweep.Incoming, sweep.Lifetime);
            beam.CollisionRadius = 8;
            beam.Harmless = true;
            beam.IgnoreOffscreen = true;
            manager.AddEnemyBullet(beam);
            sweep.Pieces[i] = beam;
        }
        state.Sweeps.Add(sweep);
    }

    private static void UpdateMirrorBand(MirrorSweep sweep, double origin, int index, double start, double end)
    {
        double fold = Math.Clamp(sweep.Fold(origin), start, end);
        SetMirrorSegment(sweep, sweep.Pieces[index], origin, start, fold);
        SetMirrorSegment(sweep, sweep.Pieces[index + 1], origin, fold, end);
    }

    private static void SetMirrorSegment(MirrorSweep sweep, BulletEntity beam, double origin, double start, double end)
    {
        beam.Harmless = end - start < .01;
        if (beam.Harmless)
            return;
        (beam.X, beam.Y) = sweep.Point(sweep.ReflectedDistance(origin, start), start);
        var tip = sweep.Point(sweep.ReflectedDistance(origin, end), end);
        double dx = tip.X - beam.X, dy = tip.Y - beam.Y;
        beam.Angle = Math.Atan2(dy, dx);
        beam.RayLength = beam.BeamLength = Math.Sqrt(dx * dx + dy * dy);
        bool reflected = sweep.IsReflected(origin, (start + end) * .5);
        beam.Color = reflected ? sweep.Reflected : sweep.Incoming;
        beam.SlotOverride = reflected ? sweep.ReflectedSlot : sweep.IncomingSlot;
    }

    private static void LaunchMirrorNeedles(BossEntity boss, BulletManager manager, MirrorState state, MirrorSweep sweep)
    {
        for (int i = 0; i < sweep.NeedleCount; i++)
        {
            double fraction = i / (sweep.NeedleCount - 1.0);
            double hitY = Mix(205, 341, fraction);
            double angle = Aim(boss.X, MirrorY, sweep.FarEdge, hitY);
            BulletEntity needle = Shot(manager, boss.X, MirrorY, angle, sweep.NeedleSpeed(fraction),
                BulletKind.Arrow, 3, MirrorCyan, 240);
            if (needle.Alive)
                state.Needles.Add((needle, sweep.FarEdge));
        }
    }

    private static void ReflectMirrorNeedles(MirrorState state)
    {
        for (int i = state.Needles.Count - 1; i >= 0; i--)
        {
            var (bullet, edgeX) = state.Needles[i];
            if (bullet.Alive && bullet.CancelTimer == 0)
            {
                if ((bullet.X - edgeX) * bullet.Vx < 0)
                    continue;
                bullet.X = 2 * edgeX - bullet.X;
                bullet.Vx = -bullet.Vx;
                bullet.Angle = Math.Atan2(bullet.Vy, bullet.Vx);
                bullet.Color = MirrorRose;
                state.Impacts.Add(new MirrorImpact(edgeX, bullet.Y, bullet.Angle, state.Frame));
            }
            state.Needles.RemoveAt(i);
        }
    }
}
