using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal sealed partial class BacteState
    {
        private const int Beat = 108;
        private const int HubY = 246;
        private const int Samples = 20;
        private const int LastBloom = 14 * Beat + 26;
        private const int CoreRelease = LastBloom + Samples * 3;
        private static readonly BulletColor Jade = new(75, 212, 131);
        private static readonly BulletColor Seafoam = new(74, 218, 220);
        private static readonly BulletColor Pearl = new(222, 236, 219);
        private static readonly BulletColor Lilac = new(167, 139, 219);

        private readonly List<BulletEntity> _core = [];
        private readonly List<(BulletEntity Bullet, double Curve)> _curling = [];
        public double Angle { get; private set; }
        private double _spin = .009;
        private double _heading;
        private int _hand = 1;
        private bool _missingLobe, _emitBloom;
        private int _openBlade = -1;

        public void Advance(BossEntity boss, BulletManager manager, int t, double px, double py)
        {
            int bar = Math.Min(14, (t - 1) / Beat);
            int tick = bar == 14 ? t - LastBloom : (t - 1) % Beat;
            int turn = bar < 6 ? 0 : Math.Min(4, 1 + (bar - 6) / 2);
            int hand = turn % 2 == 0 ? 1 : -1;
            // Ease through zero rather than snapping the whole pattern on the turn.
            double target = hand * (.009 + .007 * Math.Clamp((t - RotorStart) / 250.0, 0, 1)
                + .004 * Math.Max(0, turn - 1));
            if (t is >= 1430 and < LastBloom) target *= .10;
            _spin += (target - _spin) * .09;
            Angle += _spin;
            if (t == 1)
            {
                boss.MoveTo(Center, HubY);
                SeedCore(manager);
            }
            AdvanceColosseum(manager, t, px, py);
            AdvanceCore(t, px);
            if (tick == 0)
            {
                _heading = Angle + .47;
                _hand = hand;
                _openBlade = -1;
                _emitBloom = IsBloom(bar);
                if (_missingLobe && _emitBloom)
                {
                    int blades = bar == 14 ? 6 : 3;
                    double aim = Aim(Center, HubY, px, py);
                    double offset = (aim - _heading - _hand * .8) / Tau;
                    _openBlade = ((int)Math.Round(offset * blades) % blades + blades) % blades;
                    _missingLobe = false;
                }
            }
            if (tick >= 0)
            {
                bool turning = bar is 6 or 8 or 10 or 12;
                if (turning)
                    ShedMembrane(manager, tick, turn);
                else if (_emitBloom && tick <= Samples * 3 && tick % (bar == 4 ? 6 : 3) == 0)
                    Unfold(manager, tick / 3, bar);
            }
            // The pressurised inner edge curls for a moment. Both edges then keep the
            // heading they reached and drift out of the arena with normal ballistics.
            for (int i = _curling.Count - 1; i >= 0; i--)
            {
                var (b, curve) = _curling[i];
                b.TurnRate = curve * Math.Max(0, 1 - b.Age / 72.0);
                if (b.Age >= 72 || !b.Alive || b.CancelTimer > 0) _curling.RemoveAt(i);
            }
        }

        private static bool IsBloom(int bar) => bar is 4 or 7 or 9 or 11 or 13 or 14;

        private void SeedCore(BulletManager manager)
        {
            for (int i = 0; i < 15; i++)
            {
                bool node = i % 5 == 0;
                var b = BulletEntity.CreateAngle(Center, HubY, 0, 0,
                    node ? BulletKind.Big : BulletKind.Rice, 3, node ? Jade : Seafoam, 2400);
                b.Harmless = true;
                manager.AddEnemyBullet(b);
                _core.Add(b);
            }
        }

        private void AdvanceCore(int frame, double px)
        {
            if (frame > CoreRelease) return;
            for (int i = 0; i < _core.Count; i++)
            {
                var b = _core[i];
                if (!Live(b) || b.Vx != 0 || b.Vy != 0) continue;
                double phase = Tau * i / _core.Count;
                double a = Angle + phase;
                double r = (32 + 6 * Math.Cos(3 * phase) + 5 * Math.Sin(frame * Tau / Beat + 2 * phase))
                    * Math.Min(1, frame / 48.0);
                r *= _bodyScale;
                // Three incoming Globowls become the lobes of the growing body.
                if (i % 5 == 0 && frame <= 80)
                    r += 138 * Math.Pow(1 - frame / 80.0, 2);
                b.X = Center + r * Math.Cos(a);
                b.Y = HubY + r * Math.Sin(a);
                b.Angle = a + Down;
                b.Harmless = frame < 80;
                if (frame == CoreRelease)
                {
                    // The three lobes fall through the last firing lane in separate
                    // fans. Even the uppermost bead clears the floor before timeout.
                    double lane = Math.Clamp(px, 44, Width - 44) + (i / 5 - 1) * 108 + (i % 5 - 2) * 13;
                    b.Vy = (Height + 68 - b.Y) / 193;
                    b.Vx = (lane - b.X) * b.Vy / (610 - b.Y);
                    b.Angle = Math.Atan2(b.Vy, b.Vx);
                }
            }
        }

        private void Unfold(BulletManager manager, int index, int bar)
        {
            // The tip leaves first. Both edges arrive at the same tip and root, while
            // their intervening points describe the two margins of a swept-back lobe.
            double u = 1 - index / (double)Samples;
            double waist = Math.Sin(Math.PI * u);
            double bend = _hand * (1.08 * u + .18 * waist);
            double opening = (.29 + .15 * u) * waist;
            double speed = 1.50 + 1.28 * u + (bar == 14 ? .85 : bar == 13 ? .60 : 0);
            // In the last bloom each large lobe peels away with a smaller one in tow.
            int blades = bar == 14 ? 6 : 3;
            for (int blade = 0; blade < blades; blade++)
            {
                if (blade == _openBlade) continue;
                bool daughter = blades == 6 && blade % 2 == 1;
                double axis = _heading + blade * Tau / blades + bend * (daughter ? .72 : 1);
                double launchSpeed = daughter ? speed * .82 : speed;
                double curve = _hand * (.004 + .006 * u);
                if (index == 0 || index == Samples)
                {
                    bool tip = index == 0;
                    var b = Cast(manager, axis, axis + _hand * .12, launchSpeed,
                        tip ? BulletKind.Circle : BulletKind.Rice, tip ? Pearl : Jade);
                    _curling.Add((b, curve));
                    continue;
                }
                double spread = daughter ? opening * .64 : opening;
                double left = axis + _hand * spread;
                double right = axis - _hand * spread;
                _curling.Add((Cast(manager, left, left + _hand * .12, launchSpeed, BulletKind.Rice,
                    daughter ? Lilac : Seafoam), curve));
                _curling.Add((Cast(manager, right, right + _hand * .12, launchSpeed, BulletKind.Rice,
                    daughter ? Seafoam : Jade), curve));
                if (index % 5 == 0 && !daughter)
                    _curling.Add((Cast(manager, axis, axis + _hand * .12, launchSpeed,
                        BulletKind.Rice, Pearl), curve));
            }
        }

        private static BulletEntity Cast(BulletManager manager, double origin, double angle,
            double speed, BulletKind kind, BulletColor color)
        {
            var b = Shot(manager, Center + 32 * Math.Cos(origin), HubY + 32 * Math.Sin(origin),
                angle, speed, kind, 3, color, 1200);
            b.Accel = .010;
            return b;
        }

        private void ShedMembrane(BulletManager manager, int tick, int turn)
        {
            // Three pairs of cyan beads trace the borders before the purple front leaves.
            double gap = turn switch { 1 => 0, 2 => .75 * Math.PI, 3 => Math.PI, _ => .25 * Math.PI };
            double halfGap = turn <= 2 ? Down : .25 * Math.PI;
            if (tick is 0 or 20 or 40)
                for (int side = -1; side <= 1; side += 2)
                {
                    double edge = gap + side * halfGap;
                    Cast(manager, edge, edge, 2.9, BulletKind.Rice, Seafoam);
                }
            if (tick is < 60 or > 100) return;
            if (turn == 1 && tick % 2 != 0) return;
            double u = (tick - 60) / 40.0;
            for (int side = -1; side <= 1; side += 2)
            {
                if (tick == 60 && side == 1) continue;
                double a = gap + Math.PI + side * (Math.PI - halfGap) * u;
                double speed = 2.35 + .48 * Math.Pow(Math.Sin(u * Tau), 2);
                Cast(manager, a, a, speed, BulletKind.Scale, Lilac);
                if (tick % 3 == 0) Cast(manager, a, a, speed + .38, BulletKind.Rice, Pearl);
            }
        }

        public void EndTelegraph()
        {
            EndColosseum();
            foreach (var b in _core)
                if (b.Harmless) b.Alive = false;
        }
    }

    internal static void Pandemoglob(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not BacteState state)
            boss.ExtraPattern = state = new BacteState();
        state.Advance(boss, manager, t, px, py);
    }
}

