using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal const int VoltDuration = 30 * 60;
    private const int VoltFirstWave = 42;
    internal const int VoltWaveWarning = 34;
    internal const int VoltSparkWarning = 28;
    internal const int VoltSparkAge = 62;
    internal const int VoltSpiralStart = VoltDuration / 2;
    internal const int VoltSpiralCharge = 36;
    private const int VoltRailCount = 3;
    private const double VoltPitch = 16;
    private static readonly int[] VoltFolds = [0, -10, -20, -30, -20, -10];
    private static readonly BulletColor VoltRed = new(255, 66, 76);
    private static readonly BulletColor VoltYellow = new(255, 229, 60);
    internal static readonly BulletColor VoltGold = new(255, 204, 88);
    internal static readonly BulletColor[] VoltSpiralColors =
    [
        new(192, 10, 136), new(182, 96, 255), new(91, 132, 252),
        new(80, 227, 240), new(83, 231, 141), new(174, 230, 85),
    ];

    internal sealed class VoltState
    {
        public int Frame;
        public int LaunchAt = VoltFirstWave;
        public int Turn;
        public readonly List<VoltWave> Waves = [];
        public int SpiralAt = VoltSpiralStart + VoltSpiralCharge;
        public double SpiralAngle;

        public int NextSide => Turn % 2 == 0 ? -1 : 1;
        public double NextGate => Center + NextSide * (Turn % 4 >= 2 ? 174 : 128);
        public double NextHalfGap => VoltHalfGap(LaunchAt);
    }

    internal sealed class VoltWave(int launchFrame, int duration, int side, double ramp)
    {
        public readonly int LaunchFrame = launchFrame;
        public readonly int Duration = duration;
        public readonly int Side = side;
        public readonly double Ramp = ramp;
        // Each pair of tracks runs from the gate terminals out toward the edges.
        public readonly List<BulletEntity>[] Tracks = [[], [], [], [], [], []];
        public BulletEntity Terminal(int wing) => Tracks[wing < 0 ? 2 : 3][0];
    }

    private static double VoltRamp(int frame) => Math.Clamp((frame - VoltFirstWave) / (double)(VoltDuration - 240), 0, 1);
    private static double VoltHalfGap(int frame) => Mix(56, 44, VoltRamp(frame));
    internal static BulletColor VoltPolarity(int side) => side < 0 ? VoltRed : VoltYellow;

    internal static void VoltHarvest(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not VoltState state)
            boss.ExtraPattern = state = new VoltState();
        state.Frame = t;
        boss.MoveTo(Center + 30 * Math.Sin(t * .016), 108);

        if (t == state.LaunchAt - VoltWaveWarning || t == VoltSpiralStart)
            boss.CueGesture(.8);

        state.Waves.RemoveAll(wave => t - wave.LaunchFrame > wave.Duration);
        foreach (VoltWave wave in state.Waves)
            if (t - wave.LaunchFrame == VoltSparkAge)
                VoltDischarge(manager, wave);

        if (t == state.LaunchAt)
        {
            double ramp = VoltRamp(t);
            state.Waves.Add(LaunchVoltWave(manager, t, state.NextSide, state.NextGate, state.NextHalfGap, ramp));
            state.Turn++;
            state.LaunchAt += (int)Math.Round(Mix(134, 110, ramp));
        }

        if (t < VoltSpiralStart)
            return;

        double spiralRamp = Math.Clamp((t - VoltSpiralStart - VoltSpiralCharge) / 690.0, 0, 1);
        state.SpiralAngle += Mix(.014, .022, spiralRamp);
        if (t == state.SpiralAt)
        {
            VoltSpiral(boss, manager, state.SpiralAngle, spiralRamp);
            state.SpiralAt += (int)Math.Round(Mix(25, 15, spiralRamp));
        }
    }

    private static VoltWave LaunchVoltWave(BulletManager manager, int frame, int side, double gate, double halfGap, double ramp)
    {
        double vx = -side * Mix(.36, .45, ramp);
        double vy = Mix(3.25, 3.75, ramp);
        int lifetime = (int)Math.Ceiling((Height + 108) / vy);
        var wave = new VoltWave(frame, lifetime, side, ramp);
        double heading = Math.Atan2(vy, vx);
        double speed = Math.Sqrt(vx * vx + vy * vy);
        BulletColor color = VoltPolarity(side);

        for (int rail = 0; rail < VoltRailCount; rail++)
            for (int wing = -1; wing <= 1; wing += 2)
            {
                List<BulletEntity> track = wave.Tracks[rail * 2 + (wing + 1) / 2];
                double edge = gate + side * (rail - 1) * 13 + wing * halfGap;
                // Extend the moving rail beyond the edges so its drift leaves no side pocket.
                double limit = wing < 0 ? -110 : Width + 110;
                int count = 1 + (int)Math.Ceiling((limit - edge) / (wing * VoltPitch));
                for (int i = 0; i < count; i++)
                {
                    double offset = i == 0 ? 0 : (i - rail * .31) * VoltPitch;
                    int fold = VoltFolds[(i + rail * 2) % VoltFolds.Length] - VoltFolds[rail * 2];
                    double y = -28 - rail * 29 + offset * .075 + fold;
                    bool terminal = i == 0;
                    BulletEntity bullet = Shot(manager, edge + wing * offset, y, heading, speed,
                        terminal ? BulletKind.Circle : BulletKind.Scale, terminal ? 12 : 10.4, color, lifetime);
                    bullet.IgnoreOffscreen = true;
                    track.Add(bullet);
                }
            }
        return wave;
    }

    internal static double VoltSparkHeading(VoltWave wave, BulletEntity terminal, int wing)
    {
        // Both fans lean across the gap, with the leading edge mirrored on each pass.
        return Math.Atan2(terminal.Vy, terminal.Vx - wing * .46 + wave.Side * .14);
    }

    internal static bool VoltConducts(BulletEntity bullet) => bullet.Alive && bullet.CancelTimer == 0 && !bullet.Harmless;

    private static void VoltDischarge(BulletManager manager, VoltWave wave)
    {
        for (int wing = -1; wing <= 1; wing += 2)
        {
            BulletEntity terminal = wave.Terminal(wing);
            if (!VoltConducts(terminal))
                continue;

            double heading = VoltSparkHeading(wave, terminal, wing);
            int spread = wave.Ramp < .27 ? 1 : 2;
            for (int i = -spread; i <= spread; i++)
                Shot(manager, terminal.X, terminal.Y, heading + i * .115,
                    Mix(4.8, 5.45, wave.Ramp) + .16 * Math.Abs(i), BulletKind.Arrow, 3, VoltGold, 180);
        }
    }

    private static void VoltSpiral(BossEntity boss, BulletManager manager, double phase, double ramp)
    {
        for (int arm = 0; arm < VoltSpiralColors.Length; arm++)
        {
            double angle = phase + arm * Tau / VoltSpiralColors.Length;
            Shot(manager, boss.X + 26 * Math.Cos(angle), boss.Y + 26 * Math.Sin(angle),
                angle, Mix(2.65, 3.4, ramp), BulletKind.Rice, 3, VoltSpiralColors[arm], 255)
                .TurnRate = Mix(.0018, .0034, ramp);
        }
    }
}
