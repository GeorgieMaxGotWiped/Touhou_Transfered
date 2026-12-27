using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class Stage6Spells
{
    internal const int SlashWarning = 72;
    internal const int SlashExtend = 14;

    internal sealed class SlashPath
    {
        public readonly Vector2[] Points;
        public readonly float[] Distances;
        public float Length => Distances[^1];

        public SlashPath(Vector2[] points)
        {
            Points = points;
            Distances = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                Distances[i] = Distances[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        }

        public Vector2 At(float distance, int startSegment = 1)
        {
            for (int i = startSegment; i < Points.Length; i++)
                if (distance <= Distances[i])
                    return Vector2.Lerp(Points[i - 1], Points[i],
                        (distance - Distances[i - 1]) / (Distances[i] - Distances[i - 1]));
            return Points[^1];
        }
    }

    internal sealed class Crack(SlashPath[] paths, Vector2 origin, PythonRandom random)
    {
        public readonly SlashPath[] Paths = paths;
        public readonly Vector2 Origin = origin;
        public readonly PythonRandom Random = random;
        public readonly float Length = paths.Sum(path => path.Length);
        public int Age;
    }

    internal sealed class SlashState
    {
        public readonly List<Crack> Cracks = new();
        public int Next = 80;
        public int Count;
        public int Extra;
        public int TentacleFrame;
        public int Cooldown;
        public bool GrabHit;
        public Vector2 Target;
        public Vector2 ReleaseTarget;
        public Vector2? Displacement;

        public void CancelTentacle()
        {
            TentacleFrame = 0;
            GrabHit = false;
            Displacement = null;
        }
    }

    public static void DimensionalSlash(BossEntity boss, BulletManager bullets, int t, double dt, double px, double py)
    {
        if (boss.Stage6Pattern is not SlashState state)
            boss.Stage6Pattern = state = new SlashState();
        boss.MoveTo(Center, 118 + Math.Sin(t * .021) * 6);

        Vector2 player = new((float)px, (float)py);
        if (state.Next == 12 && state.Count % 2 == 0)
            boss.CueGesture(.62);
        if (state.Next-- <= 0)
        {
            AddCrack(state, bullets, Position(boss), player, 5);
            state.Next = Math.Max(36, 84 - state.Count * 3);
            if (state.Count >= 6 && state.Count % 3 == 0)
                state.Extra = 14;
        }
        if (state.Extra > 0 && --state.Extra == 0)
            AddCrack(state, bullets, Position(boss), player, 11);

        foreach (var crack in state.Cracks)
        {
            crack.Age++;
            int extend = crack.Age - SlashWarning;
            if (extend < 0 && crack.Age % 5 == 0)
                SpawnSlashMark(bullets, crack.Origin, new(255, 120, 128), 26);
            if (extend == 0)
            {
                for (int i = 0; i < 6; i++)
                {
                    double angle = i * Math.Tau / 6 + crack.Random.Uniform(-.2, .2);
                    SpawnSlashMark(bullets, crack.Origin + Direction(angle) * 18, new(255, 160, 170), 10);
                }
            }
            if (extend > 0 && extend < SlashExtend)
            {
                float from = crack.Length * (extend - 1) / SlashExtend;
                float to = crack.Length * extend / SlashExtend;
                foreach (SlashPath path in crack.Paths)
                {
                    RevealSegments(bullets, path, from, to);
                    from -= path.Length;
                    to -= path.Length;
                }
            }
            if (extend == SlashExtend)
                ScatterFragments(bullets, crack);
        }
        state.Cracks.RemoveAll(crack => crack.Age >= SlashWarning + SlashExtend + 50);
        UpdateTentacle(state, Position(boss), player);
    }

    private static void AddCrack(SlashState state, BulletManager bullets, Vector2 boss, Vector2 player, int seed)
    {
        var random = new PythonRandom((uint)(50000 + state.Count * 37 + seed));
        var origin = new Vector2(
            (float)Math.Clamp(boss.X + random.Uniform(-1, 1) * random.Uniform(30, 100), 52, Width - 52),
            (float)Math.Clamp(boss.Y + random.Uniform(-1, 1) * random.Uniform(14, 78), 80, 240));
        int shape = random.NextIndex(state.Count < 2 ? 1 : 3);
        double angle = random.Uniform(0, Math.Tau);
        state.Count++;
        SlashPath Line(Vector2 point, double bearing)
        {
            (var a, var b) = BattlefieldLine(point, Direction(bearing), 1400);
            return new SlashPath([a, b]);
        }
        SlashPath[] paths;
        if (shape == 1)
        {
            var mid = new Vector2((float)random.Uniform(Width * .24, Width * .76), (float)random.Uniform(360, 470));
            double tilt = random.Uniform(-.9, .9);
            paths = [Line(mid, tilt), Line(mid, tilt + Math.PI / 2)];
        }
        else if (shape == 2)
        {
            float middle = Math.Clamp(player.X + (float)random.Uniform(-100, 100), 60, Width - 60);
            Vector2 a = new((float)random.Uniform(Width * .12, Width * .88), -90);
            Vector2 b = new(middle + (float)random.Uniform(-140, 140), Height * .26f);
            Vector2 c = new(middle + (float)random.Uniform(-140, 140), Height * .64f);
            Vector2 d = new((float)random.Uniform(Width * .12, Width * .88), Height + 90);
            float polygonLength = Vector2.Distance(a, b) + Vector2.Distance(b, c) + Vector2.Distance(c, d);
            int segments = Math.Clamp((int)(polygonLength / 22), 24, 90);
            var points = new Vector2[segments + 1];
            for (int i = 0; i < points.Length; i++)
            {
                float f = i / (float)segments;
                float u = 1 - f;
                points[i] = u * u * u * a + 3 * u * u * f * b + 3 * u * f * f * c + f * f * f * d;
            }
            foreach (Vector2 point in points)
            {
                if (!InSlashField(point))
                    continue;
                origin = point;
                break;
            }
            paths = [new SlashPath(points)];
        }
        else
        {
            Vector2 anchor = new(Math.Clamp(player.X + (float)random.Uniform(-70, 70), 70, Width - 70),
                Math.Clamp(player.Y + (float)random.Uniform(-36, 64), 210, 560));
            paths = [Line(anchor, angle)];
        }
        state.Cracks.Add(new Crack(paths, origin, random));
        SpawnSlashMark(bullets, origin, new(255, 84, 92), SlashWarning + 6);
    }

    private static bool InSlashField(Vector2 point) =>
        point.X >= 12 && point.X <= Width - 12 && point.Y >= 12 && point.Y <= Height - 12;

    private static void SpawnSlashMark(BulletManager bullets, Vector2 position, BulletColor color, int lifetime)
    {
        var mark = BulletEntity.CreateAngle(position.X, position.Y, 0, 0, BulletKind.Circle, 3, color, lifetime);
        mark.Harmless = true;
        bullets.AddEnemyBullet(mark);
    }

    private static void RevealSegments(BulletManager bullets, SlashPath path, float from, float to)
    {
        for (int i = 1; i < path.Points.Length; i++)
        {
            float end = Math.Min(to, path.Distances[i]);
            float start = path.Distances[i - 1];
            if (path.Distances[i] <= from || end - start < 5)
                continue;
            var origin = path.Points[i - 1];
            var delta = path.At(end, i) - origin;
            var beam = Fire(bullets, origin, Bearing(delta), 0, BulletKind.Beam, 3, new(255, 70, 82), 30);
            beam.BeamLength = delta.Length();
            beam.DrawnBySpell = true;
        }
    }

    private static void ScatterFragments(BulletManager bullets, Crack crack)
    {
        PythonRandom random = crack.Random;
        BulletColor[] colors = [new(150, 22, 34), new(190, 38, 52), new(118, 14, 26)];
        for (int i = 0; i < 16; i++)
        {
            var path = crack.Paths[random.NextIndex(crack.Paths.Length)];
            Vector2 p = default;
            for (int j = 0; j < 10; j++)
            {
                p = path.At((float)random.Uniform(path.Length * .05, path.Length * .98)) +
                    new Vector2((float)random.Uniform(-8, 8), (float)random.Uniform(-8, 8));
                if (InSlashField(p))
                    break;
            }
            p = Vector2.Clamp(p, new(12, 12), new(Width - 12, Height - 12));
            BulletColor color = colors[random.NextIndex(colors.Length)];
            var shot = Fire(bullets, p, random.Uniform(0, Math.Tau), random.Uniform(.9, 1.9),
                BulletKind.Rice, 2.7, color, 360);
            shot.WobbleAmp = 1.2;
            shot.WobbleFreq = .02;
            shot.WobblePhase = random.Uniform(0, Math.Tau);
        }
    }

    private static void UpdateTentacle(SlashState state, Vector2 boss, Vector2 player)
    {
        state.GrabHit = false;
        state.Displacement = null;
        state.Target = player;
        Vector2 offset = player - boss;
        if (state.TentacleFrame == 0)
        {
            if (state.Cooldown > 0)
                state.Cooldown--;
            else if (offset.LengthSquared() < 104 * 104)
                state.TentacleFrame = 1;
            return;
        }

        state.TentacleFrame++;
        if (state.TentacleFrame is > 26 and <= 40)
        {
            state.Displacement = player - offset * .26f;
            if (state.TentacleFrame == 40 || offset.LengthSquared() < 14 * 14)
            {
                state.ReleaseTarget = boss + Direction(Bearing(offset)) * 92;
                state.TentacleFrame = 40;
                state.GrabHit = true;
            }
        }
        else if (state.TentacleFrame == 41)
            state.Displacement = state.ReleaseTarget;
        else if (state.TentacleFrame == 43)
        {
            state.TentacleFrame = 0;
            state.Cooldown = 130;
        }
    }
}
