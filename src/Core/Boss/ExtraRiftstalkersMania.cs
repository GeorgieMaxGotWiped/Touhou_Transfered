using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal enum ManiaPhase { Mania, Impel, Crimson }

    internal sealed partial class ManiaState
    {
        internal const double HubY = Height * .28;
        internal const int WarningFrames = 36;
        private const double Degree = Math.PI / 180;
        private static readonly BulletColor Blood = new(255, 79, 100);
        private static readonly BulletColor Silver = new(242, 240, 250);
        private static readonly BulletColor Claw = new(255, 111, 142);
        private int _nextRing = 44, _wave, _phaseWave;
        private int _launch, _echoWarning;
        internal int WarningLeft { get; private set; }
        internal double ClawTilt { get; private set; }
        internal double Heat { get; private set; }
        internal ManiaPhase Phase { get; private set; }
        internal double NextHpFraction => Phase switch
        {
            ManiaPhase.Mania => .65,
            ManiaPhase.Impel => .30,
            _ => 0,
        };

        internal void Advance(BossEntity boss, BulletManager manager, int t, double playerY)
        {
            if (t == _nextRing)
            {
                // Finish the announced stroke or command before changing the beat.
                if (Phase != ManiaPhase.Crimson && boss.Hp <= boss.MaxHp * NextHpFraction &&
                    _phaseWave >= 3 && ImpelDirection == 0)
                {
                    Phase++;
                    _phaseWave = 0;
                }
                bool crimson = Phase == ManiaPhase.Crimson;
                Heat = Phase switch
                {
                    ManiaPhase.Mania => 0,
                    ManiaPhase.Impel => .35,
                    _ => Math.Clamp(1 - boss.Hp / boss.MaxHp, .70, 1),
                };
                // Reverse the sweep before either gate leads off the top. Red
                // and silver share the same two openings when this pair meets.
                double swing = Math.Sin(_wave * Tau / 20);
                double mainGate = Down + (43 + 5 * Heat) * Degree * swing;
                double returnGate = (-4 + (21 + 3 * Heat) * swing) * Degree;
                EmitRing(manager, false, mainGate, returnGate);
                EmitRing(manager, true, mainGate, returnGate);
                if (_phaseWave % 5 == 0 && Phase != ManiaPhase.Mania)
                {
                    if (crimson && _phaseWave % 10 == 0)
                        SpawnIchor(manager, t);
                    else
                        BeginImpel(t, playerY);
                }
                if (_phaseWave % 5 == 2)
                {
                    Warn(boss, t, 27);
                    if (crimson) _echoWarning = t + 48;
                }
                _nextRing += Phase switch
                {
                    ManiaPhase.Mania => 48,
                    ManiaPhase.Impel => 44,
                    _ => (int)Math.Round(46 - 7 * Heat),
                };
                _wave++;
                _phaseWave++;
                // Leave one longer space behind the fifth pair for retreat.
                if (_phaseWave % 5 == 0) _nextRing += 48;
            }
            if (t == _echoWarning) Warn(boss, t, 16);
            WarningLeft = Math.Max(0, _launch - t);
            if (t == _launch)
                for (int side = -1; side <= 1; side += 2)
                    EmitClaw(manager, side);
            AdvanceMechanics(manager, t, playerY);
        }

        private void Warn(BossEntity boss, int t, double tilt)
        {
            ClawTilt = tilt * Degree;
            _launch = t + WarningFrames;
            boss.CueGesture(.82);
        }

        private void EmitRing(BulletManager manager, bool inward, double mainGate, double returnGate)
        {
            double radius = Height * (inward ? .90 : .08);
            double speed = Height * (inward ? .24 : .30) / 60;
            // Absorb the return wave inside Barry's body before it can fan out again.
            int life = inward ? (int)((radius - 22) / speed) : 240;
            double phase = ((_wave * .381966 + (inward ? .5 : 0)) % 1);
            // At the bottom edge the same angular step spans many more pixels.
            // Sample that sector more densely so the two gates still matter there.
            for (int sector = 0; sector < 48;)
            {
                int offset = sector - 24;
                // Above Barry the wider spacing gives a player near the ceiling
                // room to cross back down even on the far side of the return gate.
                int stride = sector < 14 || sector >= 34 ? 2 : 1;
                int samples = Math.Abs(offset) <= 4 ? 6 : Math.Abs(offset) <= 6 ? 2 : 1;
                for (int j = 0; j < samples; j++)
                {
                    double angle = Down + (offset - .5 + stride * (j + phase) / samples) * Tau / 48;
                    if (Math.Abs(Math.IEEERemainder(angle - mainGate, Tau)) < 16 * Degree ||
                        Math.Abs(Math.IEEERemainder(angle - returnGate, Tau)) < 16 * Degree)
                        continue;
                    var bead = Shot(manager, Center + radius * Math.Cos(angle), HubY + radius * Math.Sin(angle),
                        inward ? angle + Math.PI : angle, speed, BulletKind.Circle, 3,
                        inward ? Silver : Blood, life);
                    bead.IgnoreOffscreen = inward;
                }
                sector += stride;
            }
        }

        private void EmitClaw(BulletManager manager, int side)
        {
            double angle = Down - side * ClawTilt;
            double dx = Math.Cos(angle), dy = Math.Sin(angle);
            for (int tine = -1; tine <= 1; tine++)
                for (int i = 0; i < 9; i++)
                {
                    double u = i / 8.0;
                    // Three quadratic strokes, swept back at the base and hooked
                    // inward at the tips. The whole silhouette translates rigidly.
                    double along = 26 + 83 * u + (1 - Math.Abs(tine)) * 12 * u;
                    double across = side * (12 + tine * (9 + 7 * u) + 52 * u * (1 - u) - 12 * u * u);
                    var needle = Shot(manager, Center + along * dx + across * dy, HubY + along * dy - across * dx,
                        angle, Height * .65 / 60, BulletKind.Arrow, 3, Claw, 125);
                    needle.ModulateAtlasWithColor = true;
                    if (Ichor != null && needle.Alive) _ichorClaws.Add(needle);
                }
        }
    }

    internal static void RiftstalkersMania(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not ManiaState state)
            boss.ExtraPattern = state = new ManiaState();
        state.Advance(boss, manager, t, py);
    }
}
