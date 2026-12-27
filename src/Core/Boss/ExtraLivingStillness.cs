using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    private static readonly BulletColor Lapis = new(62, 124, 245);
    private static readonly BulletColor Glacier = new(107, 224, 237);
    private static readonly BulletColor Frost = new(205, 224, 255);
    private const float SnakeLift = 64;
    private const int RainStartFrame = 10 * 60 + 1;
    internal static readonly Vector2 MetalHeart = new((float)Center, 295 - SnakeLift);
    internal const int FirstHeartbeat = 1660, SecondHeartbeat = 1708;

    internal sealed class StillnessState
    {
        public int Frame;
        public bool Flute, Heartbeat;
        public readonly List<MetalSnake> Snakes = new(2);
    }

    // Each scale follows the head's path at a fixed distance. Sampling by arc length
    // keeps the collision wall continuous even around the lobes of the heart.
    internal sealed class MetalSnake
    {
        private readonly Vector2[] _path = new Vector2[130];
        private readonly float[] _distance = new float[130];
        private readonly float _spacing;
        public readonly BulletEntity[] Scales; // Tail first.
        public readonly int Start, Freeze, Crack, Interval;
        public readonly bool Far;
        public int Broken;

        public MetalSnake(BulletManager manager, int wave, bool far, int start)
        {
            Far = far;
            bool solo = wave < 2, heart = wave == 4;
            bool mirror = (wave % 2 == 1) != far;
            Start = start + (far && !heart ? 22 : 0);
            Freeze = start + (solo ? 100 : 148);
            Crack = Freeze + (solo ? 28 : 34) + (far && !heart ? 60 : 0);
            Interval = solo || heart ? 3 : 4;
            for (int i = 1; i < _path.Length; i++)
            {
                float u = (i - 1f) / (_path.Length - 2);
                float x, y;
                if (heart)
                {
                    float a = MathF.PI * (1 - u);
                    x = (float)Center - 202 * MathF.Pow(MathF.Sin(a), 3);
                    y = MetalHeart.Y + 65 - 13 * (13 * MathF.Cos(a) - 5 * MathF.Cos(2 * a)
                        - 2 * MathF.Cos(3 * a) - MathF.Cos(4 * a));
                }
                else if (solo)
                {
                    x = 148 + 330 * u;
                    y = 482 - SnakeLift + 88 * MathF.Sin(u * MathF.Tau + .72f) - 52 * u;
                }
                else
                {
                    x = 118 + 340 * u;
                    float arch = 1 - MathF.Sqrt(MathF.Pow(2 * u - 1, 2) + .012f);
                    float slope = (far ? 1 - u : u) - .5f;
                    y = 491 - SnakeLift + 74 * slope + (far ? -1 : 1) * (12 + 112 * arch);
                }
                _path[i] = new(mirror ? (float)Width - x : x, y);
            }
            _path[0] = new(mirror ? (float)Width + 26 : -26, _path[1].Y + (heart ? 20 : -75));
            for (int i = 1; i < _path.Length; i++)
                _distance[i] = _distance[i - 1] + Vector2.Distance(_path[i - 1], _path[i]);
            float bodyLength = _distance[^1] - _distance[1];
            int links = (int)Math.Ceiling(bodyLength / 14);
            _spacing = bodyLength / links;
            Scales = new BulletEntity[links + 1];
            for (int i = 0; i < Scales.Length; i++)
            {
                bool head = i == links;
                var scale = BulletEntity.CreateAngle(_path[0].X, _path[0].Y, 0, 0,
                    BulletKind.Scale, head ? 8 : 6, far ? Glacier : Lapis, 480);
                scale.DrawnBySpell = true;
                scale.IgnoreOffscreen = true;
                // Keep the snake continuous on every difficulty. Park waiting scales
                // outside the field and arm them as they enter the path.
                scale.Harmless = true;
                scale.CollisionRadius = head ? 9 : 7;
                manager.AddEnemyBullet(scale);
                Scales[i] = scale;
            }
        }

        public void Advance(BulletManager manager, int frame)
        {
            if (frame < Start || Broken == Scales.Length)
                return;
            if (frame <= Freeze)
            {
                float u = (frame - Start) / (float)(Freeze - Start);
                float headDistance = _distance[^1] * (u + .12f * MathF.Sin(MathF.PI * u));
                for (int i = 0; i < Scales.Length; i++)
                {
                    var scale = Scales[i];
                    if (!scale.Alive || scale.CancelTimer > 0)
                        continue;
                    float d = headDistance - _spacing * (Scales.Length - 1 - i);
                    if (d <= 0)
                        continue;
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
            if (frame < Crack || (frame - Crack) % Interval != 0)
                return;
            BulletEntity broken = Scales[Broken++];
            if (!broken.Alive || broken.CancelTimer > 0)
                return;
            broken.Alive = false;
            for (int side = -1; side <= 1; side += 2)
            {
                double angle = broken.Angle + side * Down;
                var needle = Shot(manager, broken.X, broken.Y, angle, Far ? 2.65 : 2.35,
                    BulletKind.Knife, 2.6, Far ? Glacier : Frost, 330);
                needle.SlotOverride = "g06_00";
                if (Broken % 3 == 0)
                    CaveCrystal(manager, broken.X, broken.Y, angle - side * .24, 1.7, 13);
            }
        }
    }

    private static void CaveCrystal(BulletManager manager, double x, double y, double angle, double speed, int size)
    {
        var crystal = Shot(manager, x, y, angle, speed, BulletKind.Scale, size * .19, Glacier, 350);
        crystal.HasCustomSprite = true;
        crystal.SpritePath = "sprites/bullets/living_crystal.png";
        crystal.SpriteSize = size;
    }

    internal static void LivingStillness(BossEntity boss, BulletManager manager, int t, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not StillnessState state)
            boss.ExtraPattern = state = new StillnessState();
        state.Frame = t;
        state.Flute = false;
        state.Heartbeat = t is FirstHeartbeat or SecondHeartbeat;
        int wave = t <= 240 ? 0 : t <= 480 ? 1 : t <= 900 ? 2 : t <= 1320 ? 3 : 4;
        int start = wave switch { 0 => 1, 1 => 241, 2 => 481, 3 => 901, _ => 1321 };
        if (t == start)
        {
            state.Snakes.Clear();
            state.Snakes.Add(new MetalSnake(manager, wave, false, start));
            if (wave >= 2)
                state.Snakes.Add(new MetalSnake(manager, wave, true, start));
        }
        foreach (var snake in state.Snakes)
        {
            snake.Advance(manager, t);
            state.Flute |= t == snake.Freeze;
        }

        // Both rows use the same columns so a gap stays open as the second row passes.
        int age = t - start;
        int rainBeat = (t - 1) % 120;
        if (t >= RainStartFrame && wave < 4 && rainBeat is 0 or 24)
        {
            double opening = wave % 2 == 0 ? 166 : Width - 166;
            for (double x = 18; x < Width; x += 36)
                if (Math.Abs(x - opening) > 62)
                    CaveCrystal(manager, x, -12 - 18 * Math.Cos(x / 62 + wave), Down, 2.05,
                        rainBeat == 0 ? 16 : 13);
        }
        if (wave >= 2 && t < 1440 && age % 94 == 18)
            Fan(manager, boss.X, boss.Y + 16, Aim(boss.X, boss.Y, px, py), 7, .84,
                2.8, BulletKind.Rice, 2.5, Frost);
        if (state.Heartbeat)
        {
            double gap = t == FirstHeartbeat ? Down + .19 : Down - .19;
            for (int i = 0; i < 112; i++)
            {
                double angle = gap + Tau * i / 112;
                if (Math.Min(i, 112 - i) <= 2)
                    continue;
                CaveCrystal(manager, MetalHeart.X, MetalHeart.Y, angle, 4.9, i % 4 == 0 ? 21 : 16);
            }
        }
    }
}
