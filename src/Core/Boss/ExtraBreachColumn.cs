using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal const int BreachColumnStart = 500 + BreachPhaseShift, BreachColumnInterval = 76, BreachColumnCount = 3;

    internal static bool StartsBreachColumn(int frame)
    {
        int elapsed = frame - BreachColumnStart;
        return elapsed >= 0 && elapsed < BreachColumnInterval * BreachColumnCount && elapsed % BreachColumnInterval == 0;
    }

    internal sealed class BreachColumn
    {
        internal const int InitialHoldFrames = 38, StandardHoldFrames = 26, ScatterInterval = 10;
        internal const int GatherFrames = 32;
        internal const double HalfWidth = Width / 6, BoundHalfWidth = HalfWidth * 1.06, Length = Height * .58;
        private const int OrbCount = 6, ShardCount = 246;
        private static readonly (string Slot, BulletColor Color)[] LargeOrbs =
        [
            ("big_orb0", new(246, 47, 57)), ("big_orb3", new(254, 233, 49)),
            ("big_orb2", new(54, 224, 60)), ("big_orb1", new(89, 82, 252)),
        ];

        private const double OriginY = -16;
        private readonly double _dx, _dy;

        private readonly record struct Piece(
            BulletEntity Bullet, double TargetAcross, double FinalAcross, double TargetAlong,
            double X, double Y, double Speed, int Delay, int Ramp, double HoverSpeed,
            double SourceX, double SourceY, double Arc, int Enter, int Arrive, int Palette);

        private readonly List<Piece> _pieces = new(OrbCount + ShardCount);
        private readonly List<int> _trailIndices = new(24);
        private readonly List<int> _leftAnchors = new(4);
        private readonly List<int> _rightAnchors = new(4);

        public int StartFrame { get; }
        public double Direction { get; }
        public int Age { get; private set; }
        public int HoldFrames => StartFrame == BreachColumnStart ? InitialHoldFrames : StandardHoldFrames;
        public bool Holding => Age < HoldFrames;
        public bool Finished => Age >= HoldFrames + 126;
        public int TrailCount => _trailIndices.Count;

        public BreachColumn(BulletManager manager, int startFrame, double targetX, double targetY)
        {
            StartFrame = startFrame;
            int volley = (startFrame - BreachColumnStart) / BreachColumnInterval;
            double dx = targetX - Center, dy = targetY - OriginY;
            Direction = Math.Abs(dx) + Math.Abs(dy) < .001 ? Down : Math.Atan2(dy, dx);
            _dx = Math.Cos(Direction);
            _dy = Math.Sin(Direction);

            // Six heavy rainbow orbs pulled into the gravity channel and trailing behind the lighter shards.
            for (int i = 0; i < OrbCount; i++)
            {
                var (slot, color) = LargeOrbs[(volley + i) % LargeOrbs.Length];
                var orb = BulletEntity.CreateAngle(Center, OriginY, Direction, 0, BulletKind.BigOrb, 18, color, 250);
                orb.SlotOverride = slot;
                double frac = (i + .45 + ((i * 7 + volley * 3) % 5 - 2) * .05) / OrbCount;
                double across = ((i % 2 == 0 ? -1 : 1) * (.16 + (i * 5 + volley) % 3 * .07)) * HalfWidth;
                double finalAcross = Math.Clamp(across + (i % 2 == 0 ? -8 : 8), -BoundHalfWidth * .85, BoundHalfWidth * .85);
                double along = Length * (.09 + .82 * frac);
                int seed = i * 29 + volley * 11 + 7;
                int delay = (i * 4 + volley * 3) % 10;
                Seat(manager, orb, across, finalAcross, along,
                    speed: 7.55 + (i % 3) * .34, delay: delay, ramp: 13 + i % 4,
                    hoverSpeed: .64 + (i % 3) * .14, seed: seed, palette: i + volley);
            }

            // Organic quasi-random cloud of rainbow shards (no rigid rows, no solid border, no wobble).
            const double phi = 0.6180339887498949;
            const double plastic = 0.7548776662466927;
            for (int i = 0; i < ShardCount; i++)
            {
                int seed = i * 37 + volley * 53 + 13;
                double uAlong = .04 + .90 * ((i * phi + volley * .29) % 1.0);
                double rawAcross = ((i * plastic + volley * .41) % 1.0) * 2.0 - 1.0;
                // Natural teardrop gravity envelope: fuller in the mid-core, gently converging at top and leading tip.
                double shapedAcross = Math.Sign(rawAcross) * Math.Pow(Math.Abs(rawAcross), .86);
                double envelope = .38 + .60 * Math.Pow(Math.Sin(uAlong * Math.PI), .46);
                double across = shapedAcross * HalfWidth * envelope;
                double along = uAlong * Length;

                // Each particle gets a fixed monotonic dispersion lane inside the bounded corridor (zero oscillation).
                double spreadShift = ((seed % 11) - 5) * 4.4;
                double finalAcross = Math.Clamp(across + spreadShift, -BoundHalfWidth * .92, BoundHalfWidth * .92);

                int kindPick = (i + volley * 3) % 10;
                BulletKind kind;
                double radius, baseSpeed;
                if (kindPick < 2)
                {
                    kind = BulletKind.Arrow;
                    radius = 2.55;
                    baseSpeed = 9.55 + (seed % 9) * .17;
                }
                else if (kindPick < 6)
                {
                    kind = BulletKind.Rice;
                    radius = 2.55;
                    baseSpeed = 8.45 + (seed % 8) * .16;
                }
                else if (kindPick < 8)
                {
                    kind = BulletKind.Scale;
                    radius = 2.45;
                    baseSpeed = 8.15 + (seed % 7) * .18;
                }
                else
                {
                    kind = BulletKind.Circle;
                    radius = 2.65;
                    baseSpeed = 8.05 + (seed % 7) * .17;
                }

                int palette = i % BreachRainbow.Length + volley * 2;
                var bullet = CreateBreachRainbowBullet(Center, OriginY, Direction, 0, kind, radius, palette);
                // Upper particles peel off slightly sooner so the tail clears cleanly between consecutive streams.
                int maxDelay = (int)Math.Round(Mix(8, 24, uAlong));
                int delay = i < 8 ? i % 3 : (seed * 13 + i * 7) % (maxDelay + 1);
                int ramp = 8 + seed % 11;
                double hoverSpeed = .68 + (seed % 11) * .065;

                int idx = _pieces.Count;
                Seat(manager, bullet, across, finalAcross, along, baseSpeed, delay, ramp, hoverSpeed, seed, palette);

                if (i % 10 == 0 && _trailIndices.Count < 24)
                    _trailIndices.Add(idx);
                if (across < -HalfWidth * .55 && _leftAnchors.Count < 4 && uAlong > .14 && uAlong < .64)
                    _leftAnchors.Add(idx);
                if (across > HalfWidth * .55 && _rightAnchors.Count < 4 && uAlong > .14 && uAlong < .64)
                    _rightAnchors.Add(idx);
            }
        }

        private void Seat(BulletManager manager, BulletEntity bullet, double across, double finalAcross,
            double along, double speed, int delay, int ramp, double hoverSpeed, int seed, int palette)
        {
            var (x, y) = Point(across, along);
            int side = x < 0 ? 1 : x > Width ? -1 : across < 0 ? -1 : 1;
            if (Math.Abs(across) < HalfWidth * .22 && seed % 5 == 0) side = -side;
            double inset = (bullet.Kind == BulletKind.BigOrb ? 54 : 18) + seed % 14;
            double fromX = side < 0 ? -inset : Width + inset;
            double fromY = Math.Clamp(y + (seed % 19 - 9) * 6.5 - 26 + side * 14, 10, Height * .64);
            double arc = 48 + seed % 46 + (side > 0 ? 12 : 0);
            int enter = seed % 12;
            int arrive = Math.Min(HoldFrames - 2, enter + 15 + (seed / 5) % 8);
            var piece = new Piece(bullet, across, finalAcross, along, x, y, speed, delay, ramp, hoverSpeed,
                fromX, fromY, arc, enter, arrive, palette);
            (bullet.X, bullet.Y) = (piece.SourceX, piece.SourceY);
            bullet.Angle = Math.Atan2(y - fromY, x - fromX);
            bullet.Harmless = true;
            bullet.IgnoreOffscreen = true;
            manager.AddEnemyBullet(bullet);
            _pieces.Add(piece);
        }

        public (double X, double Y) Point(double across, double along) =>
            (Center + _dx * along + _dy * across, OriginY + _dy * along - _dx * across);

        private (double X, double Y) ConvergePoint(Piece piece, int age)
        {
            if (age <= piece.Enter) return (piece.SourceX, piece.SourceY);
            if (age < piece.Arrive)
            {
                double t = BreachEase((age - piece.Enter) / (double)(piece.Arrive - piece.Enter));
                double u = 1 - t;
                double first = 3 * u * u * t, second = 3 * u * t * t;
                double turn = piece.Arc * .66;
                return (
                    u * u * u * piece.SourceX + first * Mix(piece.SourceX, piece.X, .46) +
                        second * (piece.X - _dx * turn) + t * t * t * piece.X,
                    u * u * u * piece.SourceY + first * (Mix(piece.SourceY, piece.Y, .34) - piece.Arc) +
                        second * (piece.Y - _dy * turn) + t * t * t * piece.Y);
            }
            // Glide steadily downward along the gravity axis without freezing solid or wobbling laterally.
            double hover = age - piece.Arrive;
            return Point(piece.TargetAcross, piece.TargetAlong + hover * piece.HoverSpeed);
        }

        public (double X, double Y) TrailPoint(int index, int framesBehind) =>
            ConvergePoint(_pieces[_trailIndices[index]], Age - framesBehind);

        public BulletColor TrailColor(int index) =>
            BreachRainbowColor(_pieces[_trailIndices[index]].Palette);

        public (double X, double Y) ScatterPoint(int index, int side)
        {
            var list = side < 0 ? _leftAnchors : _rightAnchors;
            if (list.Count == 0) return Point(side * HalfWidth * .8, Length * (.25 + index * .18));
            var bullet = _pieces[list[index % list.Count]].Bullet;
            return (bullet.X, bullet.Y);
        }

        public void Advance(BulletManager manager, int age)
        {
            Age = age;
            int hold = HoldFrames;
            foreach (var piece in _pieces)
            {
                var bullet = piece.Bullet;
                if (!bullet.Alive || bullet.CancelTimer > 0) continue;
                int falling = age - hold - piece.Delay;
                if (falling < 0)
                {
                    var (x, y) = ConvergePoint(piece, age);
                    double dx = x - bullet.X, dy = y - bullet.Y;
                    if (Math.Abs(dx) + Math.Abs(dy) > .001)
                        bullet.Angle = Math.Atan2(dy, dx);
                    (bullet.X, bullet.Y) = (x, y);
                    continue;
                }
                if (falling == 0)
                {
                    bullet.Harmless = false;
                    bullet.Lifetime = hold + piece.Delay + 114;
                }

                // Pure gravity-fall with monotonic slight lane dispersion (zero oscillation / wobble).
                double rampT = BreachEase(falling / (double)piece.Ramp);
                double forward = Mix(piece.HoverSpeed + 1.05, piece.Speed, rampT);
                if (StartFrame == BreachColumnStart)
                    forward *= 1 + .20 * BreachEase(falling / 26.0);

                double curAcross = (bullet.X - Center) * _dy - (bullet.Y - OriginY) * _dx;
                double maxCross = forward * .22;
                double cross = Math.Clamp((piece.FinalAcross - curAcross) * .065, -maxCross, maxCross);

                bullet.Vx = _dx * forward + _dy * cross;
                bullet.Vy = _dy * forward - _dx * cross;
                bullet.Angle = Math.Atan2(bullet.Vy, bullet.Vx);
                if (bullet.Y >= -54) bullet.IgnoreOffscreen = false;
            }

            if ((age == hold || age == hold + ScatterInterval) &&
                _pieces.Exists(piece => piece.Bullet.Alive && piece.Bullet.CancelTimer == 0))
                Scatter(manager, age == hold ? 0 : 1);
        }

        private void Scatter(BulletManager manager, int burst)
        {
            // Light, airy sparks shedding off the outer edge of the gravity stream.
            for (int side = -1; side <= 1; side += 2)
                for (int row = 0; row < 4; row++)
                {
                    var (x, y) = ScatterPoint(row, side);
                    int count = burst == 0 ? 2 : 1;
                    for (int i = 0; i < count; i++)
                    {
                        double angle = (burst == 0 ? 64 + 18 * i : 76) + (row * 7 + burst * 5) % 11;
                        double heading = Direction - side * angle * BreachDegree;
                        BreachRainbowShot(manager, x, y, heading, 4.3 + row * .34 + i * .32 + burst * .38,
                            BulletKind.Scale, 2.45, row * 2 + i + burst * 3 + (side > 0 ? 3 : 0));
                    }
                }
        }
    }
}
