using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal sealed partial class BacteState
    {
        private const int FirstRoot = 24;
        private const int RotorStart = 3 * Beat + 1;
        private const int PracticeRoot = 454;
        private const int SpikedRoot = 788;
        private const int LastRoot = 1128;

        private sealed class Globowl(BulletEntity body, int approach)
        {
            public readonly BulletEntity Body = body;
            public bool Pushed;
            public readonly int Approach = approach;
        }

        private readonly List<BulletEntity> _rotor = [];
        private readonly List<BulletEntity> _root = [];
        private readonly List<Globowl> _globowls = [];
        private readonly List<(BulletEntity Seed, int Warning)> _floorSpikes = [];
        private BulletEntity? _cyst;
        private bool _coreExposed;
        private int _frame, _rootStart, _rootSide, _smallUntil, _slackUntil;
        private double _footX, _footY, _armScale, _bodyScale = 1;
        private const double KickAimCos = .78;
        private const int RecoilBeat = 36;
        private int _impactFrame, _recoilBeats;
        private double _recoilX, _recoilY;
        private static readonly BulletColor Honey = new(254, 201, 65);
        private static readonly BulletColor Rose = new(231, 83, 116);

        private static bool Live(BulletEntity b) => b.Alive && b.CancelTimer == 0;

        private BulletEntity? KickTarget => _root.Count > 0 ? _root[^1] : _cyst;

        private void AdvanceColosseum(BulletManager manager, int t, double px, double py)
        {
            _frame = t;
            _bodyScale += ((t < _smallUntil ? .35 : 1.22) - _bodyScale) * .065;
            if (t == RotorStart)
                for (int i = 0; i < 48; i++)
                    _rotor.Add(LinkedBead(manager, i % 11 == 0 ? BulletKind.Circle : BulletKind.Rice,
                        i % 2 == 0 ? Jade : Seafoam));
            AdvanceRotor(manager, t);

            if (t is FirstRoot or PracticeRoot or SpikedRoot or LastRoot)
            {
                _rootStart = t;
                _footX = t switch { FirstRoot => Math.Clamp(px, 64, Width - 64),
                    PracticeRoot => 225, SpikedRoot => 376, _ => 199 };
                _rootSide = _footX <= Center ? -1 : 1;
                _footY = t == SpikedRoot ? 398 : 425;
                for (int i = 0; i < 17; i++)
                    _root.Add(LinkedBead(manager, i == 16 ? BulletKind.Big : BulletKind.Scale, Lilac));
            }

            int age = t - _rootStart;
            if (_root.Count != 0)
            {
                AdvanceRoot(age);
                if (_rootStart >= SpikedRoot && (age == 195 || (_rootStart == LastRoot && age == 95)))
                {
                    // The warning travels from the foot to the player's old position.
                    for (int i = 0; i < 3; i++)
                    {
                        double u = (i + 1) / 3.0;
                        PlantSpike(manager, Mix(_footX, Math.Clamp(px, 24, Width - 24), u),
                            Mix(_footY, Math.Clamp(py, 36, Height - 24), u), i);
                    }
                }
                if (age >= 320 || !Live(_root[^1])) ReleaseRoot(false);
            }
            if (_rootStart != 0 && (age is 60 or 186) &&
                (_root.Count > 0 || (_rootStart != FirstRoot && _cyst is { Alive: true, CancelTimer: 0 })))
            {
                int sign = (age == 60 ? -1 : 1) * _rootSide;
                bool opening = _rootStart == FirstRoot;
                var orb = BulletEntity.CreateAngle(sign > 0 ? -25 : Width + 25, _footY + 112,
                    sign > 0 ? 0 : Math.PI, _rootStart <= PracticeRoot ? 1.85 : 2.45, BulletKind.Big, 7, Honey, 1000);
                orb.Harmless = true;
                orb.ModulateAtlasWithColor = true;
                orb.WobbleAmp = opening ? 0 : 8;
                orb.WobbleFreq = .05;
                manager.AddEnemyBullet(orb);
                _globowls.Add(new Globowl(orb, opening ? sign : 0));
            }
            AdvanceGlobowls();
            if (t >= FirstRoot && t < RotorStart)
            {
                OpeningPetals(manager, t - FirstRoot);
                int recovery = t - _impactFrame;
                if (_impactFrame > 0 && recovery >= 24 && (recovery - 24) % 64 == 0)
                    Shot(manager, Center, HubY, Aim(Center, HubY, px, py), 2.55, BulletKind.Circle, 3, Jade);
            }
            AdvanceWake(manager, t, px, py);
            for (int i = _floorSpikes.Count - 1; i >= 0; i--)
            {
                var (b, wait) = _floorSpikes[i];
                if (Live(b) && b.Age < wait) continue;
                if (Live(b))
                {
                    // The same red seeds become the rising needles.
                    double fan = .65 * Math.Cos(b.Angle);
                    b.Color = Seafoam;
                    b.Harmless = false;
                    Velocity(b, -Down + fan, 2.9 + .8 * Math.Cos(fan * 2));
                    b.Accel = .010;
                }
                _floorSpikes.RemoveAt(i);
            }
        }

        private void OpeningPetals(BulletManager manager, int age)
        {
            // Two loose leaves frame the return shot; their centres never cross its lane.
            int tick = age % 64;
            if (tick > 24 || tick % 6 != 0) return;
            double u = tick / 24.0;
            for (int side = -1; side <= 1; side += 2)
            {
                double spread = .16 + .34 * Math.Sin(Math.PI * u);
                Shot(manager, _footX + side * (36 + 15 * u), HubY + 24,
                    Down - side * spread, 1.75 + .60 * u, BulletKind.Rice, 3, Seafoam);
            }
        }

        private static BulletEntity LinkedBead(BulletManager manager, BulletKind kind, BulletColor color)
        {
            var b = BulletEntity.CreateAngle(Center, HubY, 0, 0, kind, 3, color, 2200);
            b.Harmless = true;
            b.IgnoreOffscreen = true;
            manager.AddEnemyBullet(b);
            return b;
        }

        private void AdvanceRotor(BulletManager manager, int t)
        {
            _armScale += ((t < _slackUntil ? .36 : 1) - _armScale) * .035;
            double extension = Math.Clamp((t - RotorStart) / 120.0, 0, 1) * _armScale;
            for (int i = 0; i < _rotor.Count; i++)
            {
                var b = _rotor[i];
                // Bombs can cut holes in the arm. Grow the missing beads out from
                // the hub on a later beat before restoring their collision.
                if (!Live(b) && t % Beat == 0 && t < LastBloom - Beat)
                    _rotor[i] = b = LinkedBead(manager, b.Kind, b.Color);
                if (!Live(b)) continue;
                double u = (i / 2 + .32 * (i % 2)) / 23.32;
                double growth = Math.Min(1, b.Age / 48.0);
                double r = 25 + (296 + 23 * Math.Sin(t * .021)) * u * extension * growth;
                double a = Angle - _spin * 14 * u * u;
                double width = (i % 2 == 0 ? 1 : -1) * (2 + 9 * Math.Sin(Math.PI * u)) * extension;
                b.X = Center + r * Math.Cos(a) - width * Math.Sin(a);
                b.Y = HubY + r * Math.Sin(a) + width * Math.Cos(a);
                b.Angle = a;
                b.Harmless = t < RotorStart + 80 || growth < 1;
                if (t == LastBloom)
                    Unpin(b, a + _hand * (.55 + .72 * u), 3.8 + u);
            }
            if (t == LastBloom) _rotor.Clear();
        }

        private static void Unpin(BulletEntity b, double direction, double speed)
        {
            b.IgnoreOffscreen = false;
            Velocity(b, direction, speed);
            b.Accel = .009;
        }

        private void AdvanceRoot(int age)
        {
            double grow = Math.Min(1, age / 62.0);
            grow *= 2 - grow;
            for (int i = 0; i < _root.Count; i++)
            {
                var b = _root[i];
                if (!Live(b)) continue;
                double u = i / 16.0 * grow;
                double bow = _rootSide * (48 + 13 * Math.Sin(age * .045)) * Math.Sin(u * Math.PI);
                b.X = Mix(Center, _footX, u) + bow;
                b.Y = Mix(HubY, _footY, u);
                b.Angle = Math.Atan2(_footY - HubY, _footX - Center +
                    _rootSide * 48 * Math.PI * Math.Cos(u * Math.PI));
                b.Harmless = age < 55;
            }
        }

        private void ReleaseRoot(bool struck)
        {
            for (int i = 0; i < _root.Count; i++)
            {
                var b = _root[i];
                if (!Live(b)) continue;
                if (i == _root.Count - 1 && struck)
                {
                    // The last knot survives the impact as a moving Blobbercyst.
                    _cyst = b;
                    b.Color = BulletColor.Purple;
                    Unpin(b, Aim(b.X, b.Y, Center, HubY), 1.8);
                }
                else
                {
                    double u = i / 16.0;
                    int side = struck && i % 2 == 0 ? -_rootSide : _rootSide;
                    Unpin(b, -Down + side * (.5 + u * .95), 2.5 + u * 1.2);
                }
            }
            _root.Clear();
            if (struck)
            {
                _slackUntil = _frame + 130;
                _impactFrame = _frame;
                _recoilX = _footX;
                _recoilY = _footY;
                _recoilBeats = _rootStart switch { FirstRoot => 0, PracticeRoot => 1, SpikedRoot => 2, _ => 4 };
            }
        }

        private void AdvanceWake(BulletManager manager, int t, double px, double py)
        {
            if (t < RotorStart || t >= LastBloom) return;
            int age = t - _impactFrame - 1;
            bool recoil = age >= 0 && age < _recoilBeats * RecoilBeat;
            int beat, stroke;
            double x, y;
            if (recoil)
            {
                beat = age / RecoilBeat;
                stroke = age % RecoilBeat;
                if (stroke is not (0 or 6)) return;
                // Each pair of crests starts farther up the recoiling vine.
                double retreat = .20 * beat;
                x = Mix(_recoilX, Center, retreat);
                y = Mix(_recoilY, HubY, retreat);
            }
            else
            {
                int bar = (t - 1) / Beat;
                if (bar != 5) return;
                int tick = (t - 1) % Beat;
                beat = tick / (Beat / 2);
                stroke = tick % (Beat / 2) - 8;
                if (stroke is not (0 or 6) || _rotor.Count == 0) return;
                var arm = _rotor[28 + beat * 8];
                if (!Live(arm)) return;
                x = arm.X;
                y = arm.Y;
            }
            if (Math.Pow(px - x, 2) + Math.Pow(py - y, 2) < 80 * 80) return;
            // A pointed first crest crosses the old player position. Its following
            // crescent has an open middle so the player can step back through.
            double aim = Aim(x, y, px, py);
            int teeth = _rootStart < SpikedRoot ? 2 : 4;
            for (int i = -teeth; i <= teeth; i++)
            {
                if (stroke != 0 && (Math.Abs(i) < 2 || Math.Abs(i) % 2 == 1)) continue;
                double offset = i * .166 + (stroke == 0 ? 0 : Math.Sign(i) * .068);
                double speed = (stroke == 0 ? 3.65 : 3.20) - .13 * Math.Abs(i);
                var drop = Shot(manager, x, y, aim + offset, speed,
                    stroke == 0 ? BulletKind.Scale : BulletKind.Rice, 3, stroke == 0 ? Jade : Seafoam);
                drop.Accel = .009;
            }
        }

        private void PlantSpike(BulletManager manager, double x, double y, int row)
        {
            for (int j = 0; j < 7; j++)
            {
                double a = j * Tau / 7;
                int warning = 42 + row * 8;
                var b = BulletEntity.CreateAngle(x + 31 * Math.Cos(a), y + 31 * Math.Sin(a),
                    a + Math.PI, 25.0 / warning, BulletKind.Arrow, 3, Rose, 1000);
                b.Harmless = true;
                manager.AddEnemyBullet(b);
                _floorSpikes.Add((b, warning));
            }
        }

        public void ResolveShots(BulletManager manager)
        {
            foreach (var orb in _globowls)
            {
                if (orb.Pushed || !Live(orb.Body)) continue;
                foreach (var shot in manager.PlayerBullets)
                {
                    if (!Live(shot) || !CollisionSystem.TouchesOrb(shot, orb.Body, 18) || !shot.TryHit(orb.Body))
                        continue;
                    var b = orb.Body;
                    double a = shot.IsRay ? shot.Angle : Math.Atan2(shot.Vy, shot.Vx);
                    var target = KickTarget;
                    if (target != null && Live(target))
                    {
                        double aim = Aim(b.X, b.Y, target.X, target.Y);
                        if (Math.Cos(aim - a) >= KickAimCos) a = aim;
                    }
                    b.WobbleAmp = 0;
                    Velocity(b, a, orb.Approach == 0 ? 7.2 : 5.1);
                    orb.Pushed = true;
                    break;
                }
            }
            if (_cyst is { Alive: true, CancelTimer: 0 } cyst)
                foreach (var shot in manager.PlayerBullets)
                    if (Live(shot) && CollisionSystem.TouchesOrb(shot, cyst, 15) && shot.TryHit(cyst))
                    {
                        BreakCyst(cyst);
                        break;
                    }
            if (!_coreExposed || _frame >= _smallUntil || _bodyScale > .72) return;
            foreach (var lobe in _core)
            {
                if (lobe.Kind != BulletKind.Big || !Live(lobe) || lobe.Vx != 0 || lobe.Vy != 0) continue;
                foreach (var shot in manager.PlayerBullets)
                {
                    if (!Live(shot) || !CollisionSystem.TouchesOrb(shot, lobe, 15) || !shot.TryHit(lobe)) continue;
                    Unpin(lobe, Aim(Center, HubY, lobe.X, lobe.Y), 4.2);
                    _missingLobe = true;
                    _coreExposed = false;
                    return;
                }
            }
        }

        private void AdvanceGlobowls()
        {
            _globowls.RemoveAll(static g => !Live(g.Body));
            for (int i = _globowls.Count - 1; i >= 0; i--)
            {
                var orb = _globowls[i];
                var target = KickTarget;
                var b = orb.Body;
                if (target == null || !Live(target))
                {
                    if (!orb.Pushed)
                    {
                        b.Color = Pearl;
                        b.ModulateAtlasWithColor = false;
                        b.WobbleAmp = 0;
                        int side = orb.Approach != 0 ? orb.Approach : Math.Sign(b.Vx);
                        Unpin(b, Math.Atan2(-1, side * 2), 4.6);
                    }
                    _globowls.RemoveAt(i);
                    continue;
                }
                if (!orb.Pushed)
                {
                    if (orb.Approach != 0)
                    {
                        // Ease precisely into the firing lane, linger for a second, then drift on.
                        const int travel = 82;
                        double distance = orb.Approach > 0 ? _footX + 25 : Width + 25 - _footX;
                        double speed = b.Age < travel
                            ? distance / travel * (1 + Math.Cos(Math.PI * (b.Age + .5) / travel))
                            : Math.Clamp((b.Age - travel - 64) * .10, 0, 3.6);
                        b.Vx = orb.Approach * speed;
                        b.Vy = .22 * Math.Cos(b.Age * .045);
                    }
                    continue;
                }
                double dx = b.X - target.X, dy = b.Y - target.Y;
                if (dx * dx + dy * dy > 25 * 25) continue;
                // Deflect the projectile through the arena after impact.
                b.Color = Pearl;
                b.ModulateAtlasWithColor = false;
                Velocity(b, b.Angle - _rootSide * 1.05, 6);
                if (_root.Count > 0) ReleaseRoot(true);
                else BreakCyst(target);
                // This Globowl has spent its one impact and flies on independently.
                _globowls.RemoveAt(i);
            }
        }

        private void BreakCyst(BulletEntity cyst)
        {
            _smallUntil = _frame + 135;
            _coreExposed = true;
            _slackUntil = _smallUntil;
            cyst.Color = Seafoam;
            Unpin(cyst, cyst.Angle, 5);
            _cyst = null;
        }

        private void EndColosseum()
        {
            foreach (var b in _rotor) if (b.Harmless) b.Alive = false;
            foreach (var b in _root) if (b.Harmless) b.Alive = false;
            foreach (var (b, _) in _floorSpikes) if (b.Harmless) b.Alive = false;
            foreach (var g in _globowls) g.Body.Alive = false;
        }
    }
}
