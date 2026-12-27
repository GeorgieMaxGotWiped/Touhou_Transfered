using System.Runtime.CompilerServices;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;
using TouhouTransfered.Core.Player;

namespace SpellEvaluator;

// Signed edge distance. Laser coordinates are the visible segment, not its nominal sprite.
internal readonly record struct Shape(double X, double Y, double Radius, double Dx = 0, double Dy = 0)
{
    public bool Line => Dx != 0 || Dy != 0;
    public double Gap(double x, double y)
    {
        double dx = X-x, dy = Y-y;
        return (Line ? CollisionMath.PointSegmentDistance(x,y,X,Y,X+Dx,Y+Dy)
                     : Math.Sqrt(dx*dx + dy*dy)) - Radius - PlayerState.DefaultHitboxRadius;
    }

    public static Shape Beam(double x, double y, double angle, double length, double r) =>
        new(x,y,r,Math.Cos(angle)*length,Math.Sin(angle)*length);

    public static Shape From(BulletEntity b)
    {
        if (b.Kind != BulletKind.Beam && !(b.Kind == BulletKind.Laser && b.LaserHalfLength > 0))
            return new(b.X,b.Y,b.CollisionRadius);
        var span = LaserMotion.Segment(b);
        return Beam(span.X,span.Y,b.Angle,span.Length,span.Radius);
    }
}

// A snapshot owns values only: no callback, live entity, future RNG or preview of the boss script.
internal struct Track
{
    public Shape Shape;
    public double Spin, Vx, Vy, Ax, Ay, Accel, Cap, Brake, Floor, Turn, Margin, BounceSpeed;
    public int TurnFrames, Delay, Bounces, Arm, Expire;
    public int Waiting, Brighten;
    public bool Bottom;

    public static Track Observe(BulletEntity b) => new()
    {
        Shape = Shape.From(b), Vx = b.Vx, Vy = b.Vy, Ax = b.Ax / 60, Ay = b.Ay / 60,
        Accel = b.Accel, Cap = b.MaxSpeed, Brake = b.Brake, Floor = b.BrakeFloor, Delay = b.BrakeDelay,
        Turn = b.TurnRate, TurnFrames = b.TurnFrames, Bounces = b.BounceLeft, Bottom = b.BounceBottom,
        Margin = b.BounceMargin, BounceSpeed = b.BounceSpeedScale,
        Expire = b.Lifetime > 0 ? b.Lifetime - b.Age + 1 : int.MaxValue
    };

    public void Advance(int count)
    {
        if (Waiting>0)
        {
            int rest=Math.Min(Waiting,count);
            Waiting-=rest;
            count-=rest;
            if (count==0) return;
        }
        if (Brighten>0)
        {
            int dim=Math.Min(Brighten,count);
            int remaining=Brighten-dim;
            Brighten=0;
            Advance(dim);
            Brighten=remaining;
            if (remaining==0) { Vx/=.68; Vy/=.68; }
            count-=dim;
            if (count==0) return;
        }
        double x = Shape.X, y = Shape.Y;
        if (Turn == 0 && Accel == 0 && Brake == 0 && Bounces == 0 && Ax == 0 && Ay == 0)
        {
            x += Vx*count;
            y += Vy*count;
        }
        else for (int t = 0; t < count; t++)
        {
            Vx += Ax;
            Vy += Ay;
            if (Accel > 0 || Brake > 0)
            {
                double s = Math.Sqrt(Vx*Vx + Vy*Vy);
                if (s > .001)
                {
                    double v = Cap > 0 ? Math.Max(s, Math.Min(Cap,s+Accel)) : s+Accel;
                    if (Delay <= 0) v = Math.Min(v, Math.Max(Floor,v-Brake));
                    Vx *= v/s;
                    Vy *= v/s;
                }
                Delay--;
            }
            if (Turn != 0)
            {
                var (sin,cos) = Math.SinCos(Turn);
                (Vx,Vy) = (Vx*cos-Vy*sin,Vx*sin+Vy*cos);
                if (--TurnFrames == 0) Turn = 0;
            }
            x += Vx;
            y += Vy;
            if (Bounces > 0)
            {
                bool side = (x < Margin && Vx < 0) || (x > 576-Margin && Vx > 0);
                bool end = (y < Margin && Vy < 0) || (Bottom && y > 670-Margin && Vy > 0);
                if (side) { x = 2*(Vx < 0 ? Margin : 576-Margin)-x; Vx = -Vx; }
                if (end) { y = 2*(Vy < 0 ? Margin : 670-Margin)-y; Vy = -Vy; }
                if (side || end) { Vx *= BounceSpeed; Vy *= BounceSpeed; Bounces--; }
            }
        }
        Shape = Shape with { X = x, Y = y };
        if (Spin != 0)
        {
            var (sin,cos) = Math.SinCos(count*Spin);
            Shape = Shape with { Dx = Shape.Dx*cos-Shape.Dy*sin, Dy = Shape.Dy*cos+Shape.Dx*sin };
        }
    }
}

internal sealed class Observation
{
    public readonly List<Track> Tracks = [];
    public Goal Goal;
    public double BossX, BossY;
    public bool PairedRings;
    public int Impel;
    public int SpellTime;
    public readonly List<Stage3Spells.DreadlordTelegraph> Warnings = [];
    public void Read(BulletManager bullets, BossEntity boss, Goal goal, MotionHistory history)
    {
        history.Begin();
        Goal = goal;
        BossX = boss.X;
        BossY = boss.Y;
        SpellTime = boss.CurrentSpell?.Timer ?? 0;
        PairedRings = boss.ExtraPattern is ExtraSpells.ManiaState;
        Impel = (boss.ExtraPattern as ExtraSpells.ManiaState)?.ImpelDirection ?? 0;
        Warnings.Clear();
        if (Stage3Spells.DreadlordFx(boss) is { } fx) Warnings.AddRange(fx.Telegraphs);
        Tracks.Clear();
        if (ExtraSpells.EnemyCollisionPaused(boss)) return;
        // The visible web is a warning, not immediate damage. Its timing is learnable.
        int web = boss.CurrentSpell?.Pattern.Target is Stage1BossSpells.SoulString
            ? boss.CurrentSpell.Timer % 240 : -1;
        // Only use the visible light-switch countdown. The transparent shapes
        // become dangerous on that beat; currently bright shots go dark.
        int flip=boss.ExtraPattern is ExtraSpells.HiveMindState {ToggleWarning:true} hive
            ? (int)Math.Round((1-hive.ToggleWarnProgress)*ExtraSpells.HiveMindState.ToggleWarnFrames) : 0;
        var zoo=boss.Stage5Pattern as Stage5Spells.ZooState;
        bool incoming=boss.Stage6Pattern is Stage6Spells.SlumberState {Releasing:false};
        foreach (var b in bullets.EnemyBullets)
        {
            if (!b.Alive || b.CancelTimer > 0) continue;
            if (history.LocalVision && b.Kind is not (BulletKind.Beam or BulletKind.Laser) &&
                (b.X < 0 || b.X > 576 || b.Y < 0 || b.Y > 670)) continue;
            bool claw=zoo!=null && b.Harmless && b.Kind==BulletKind.Knife && b.Age<28;
            if (b.Harmless && !claw && !(flip>0 && b.DrawnBySpell)
                && !(web is >= 0 and < 160 && b.Kind == BulletKind.Rice && b.Brake == .1)) continue;
            Track item = history.LocalVision && b.Kind is not (BulletKind.Beam or BulletKind.Laser)
                ? new Track { Shape=Shape.From(b), Expire=int.MaxValue } : Track.Observe(b);
            if (web is >= 0 and < 215 && b.Kind == BulletKind.Rice && b.Brake == .1)
            {
                item.Arm = 160-web;
                item.Expire = 215-web;
                if (b.Harmless)
                    item.Shape = item.Shape with { Radius = BulletEntity.HitboxRadius(b.Kind,b.Radius*1.25)*1.25 };
            }
            history.Estimate(b,ref item);
            if (flip>0)
            {
                if (b.Harmless) item.Arm=item.Brighten=flip;
                else item.Expire=Math.Min(item.Expire,flip);
            }
            if (claw)
            {
                // The three stationary claw lines show both bearing and windup.
                item.Arm=item.Waiting=28-b.Age;
                item.Vx=.9*Math.Cos(b.Angle);
                item.Vy=.9*Math.Sin(b.Angle);
                item.Accel=.058;
                item.Cap=2.82+zoo!.Phase*.28;
            }
            // In a visible inward pull, the measured speed underestimates
            // arrival speed. Apply the first-cycle estimate only to inward shots.
            if (incoming && history.LocalVision &&
                (boss.X-b.X)*item.Vx+(boss.Y-b.Y)*item.Vy>0 && (item.Vx!=0 || item.Vy!=0))
            {
                item.Accel=.030;
                item.Cap=6.2;
            }
            if (!item.Shape.Line && b.Kind == BulletKind.Beam) continue;
            Tracks.Add(item);
        }
        if (boss.Stage5Pattern is Stage5Spells.NuclearState n)
            Tracks.Add(new Track { Shape = new(boss.X,boss.Y,n.Radius), Expire = int.MaxValue });
        if (boss.Stage5Pattern is Stage5Spells.FrenzyState frenzy &&
            frenzy.BeamStep<Stage5Spells.FrenzyState.WarningFrames)
        {
            int arm=Stage5Spells.FrenzyState.WarningFrames-frenzy.BeamStep;
            for(int i=0;i<4;i++)
                Tracks.Add(new Track { Shape=Shape.Beam(boss.X,boss.Y,frenzy.BeamAngle+i*Math.PI/2,
                    Stage5Spells.FrenzyState.BeamExtent,Stage5Spells.FrenzyState.BeamWidth/2),Arm=arm,Expire=int.MaxValue });
        }
        if (boss.Stage6Pattern is Stage6Spells.RayState ray)
            foreach (double angle in ray.Angles)
                Tracks.Add(new Track { Shape = Shape.Beam(ray.Origin.X,ray.Origin.Y,angle,ray.Length,
                    ray.Active ? ray.HalfWidth : 8), Spin = Math.Tau / ray.Count / 540, Arm = ray.Active ? 0 : 104-ray.Frame, Expire = int.MaxValue });
    }
}

// Sparse time slices. Insert only shapes within reach of this decision, index circles by cell.
internal sealed class Slice
{
    const int Columns = 18, Rows = 21, Cell = 32;
    readonly int[] heads = new int[Columns*Rows];
    readonly List<(Shape Body, int Next)> items = [];
    readonly List<Shape> large = [];
    public int Time;

    public void Reset(int time)
    {
        Time = time;
        Array.Fill(heads,-1);
        items.Clear();
        large.Clear();
    }

    public void Insert(Shape s)
    {
        if (s.Line || s.Radius > 20) { large.Add(s); return; }
        double r = s.Radius+16;
        int x0 = Math.Max(0,(int)((s.X-r)/Cell)), x1 = Math.Min(Columns-1,(int)((s.X+r)/Cell));
        int y0 = Math.Max(0,(int)((s.Y-r)/Cell)), y1 = Math.Min(Rows-1,(int)((s.Y+r)/Cell));
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int cell = y*Columns+x;
            items.Add((s,heads[cell]));
            heads[cell] = items.Count-1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Gap(double x, double y)
    {
        double gap = 14;
        int cell = (int)y/Cell*Columns+(int)x/Cell;
        for (int i = heads[cell]; i >= 0; )
        {
            var (s,next) = items[i];
            double dx = s.X-x, dy = s.Y-y, r = s.Radius+PlayerState.DefaultHitboxRadius;
            gap = Math.Min(gap,Math.Sqrt(dx*dx+dy*dy)-r);
            i = next;
        }
        foreach (Shape s in large) gap = Math.Min(gap,s.Gap(x,y));
        return gap;
    }
}

// Estimate externally driven positions and sweeping beams from consecutive observations.
// Deliberately omit the next callback. Poorer observers also misread speed and heading.
internal sealed class MotionHistory(Profile profile, int seed, bool localVision = false)
{
    public bool LocalVision => localVision;
    readonly Random random = new(seed);
    Dictionary<int,(double X,double Y,double Angle,double Vx,double Vy,bool Measured)> previous = [], current = [];
    public void Begin()
    {
        (previous,current) = (current,previous);
        current.Clear();
    }

    public void Estimate(BulletEntity b, ref Track track)
    {
        if (localVision && !track.Shape.Line)
        {
            // Estimate motion from the last few observed positions. A new shot has
            // no known direction. Acceleration, turn schedules and lifetime are hidden.
            double vx = 0, vy = 0;
            bool measured = previous.TryGetValue(b.Id,out var old);
            if (measured)
            {
                double alpha = old.Measured ? .2 : 1;
                vx = old.Vx*(1-alpha) + (b.X-old.X)/profile.Interval*alpha;
                vy = old.Vy*(1-alpha) + (b.Y-old.Y)/profile.Interval*alpha;
            }
            current[b.Id] = (b.X,b.Y,b.Angle,vx,vy,measured);
            track = new Track { Shape=track.Shape,Vx=vx,Vy=vy,Arm=track.Arm,Expire=track.Expire };
        }
        else if (b.Kind == BulletKind.Beam || (b.Vx == 0 && b.Vy == 0 && !b.Harmless))
        {
            current[b.Id] = (b.X,b.Y,b.Angle,0,0,false);
            if (previous.TryGetValue(b.Id,out var old))
            {
                double vx = (b.X-old.X)/profile.Interval, vy = (b.Y-old.Y)/profile.Interval;
                if (Math.Abs(vx)+Math.Abs(vy) < 30) (track.Vx,track.Vy) = (vx,vy);
                if (b.Kind == BulletKind.Beam)
                    track.Spin = Math.Clamp(Math.IEEERemainder(b.Angle-old.Angle,Math.Tau)/profile.Interval,-.06,.06);
            }
        }
        if (profile.Error == 0 || (track.Vx == 0 && track.Vy == 0)) return;
        double scale = 1+(random.NextDouble()-.5)*profile.Error*5;
        double twist = (random.NextDouble()-.5)*profile.Error*3;
        (track.Vx,track.Vy) = (scale*track.Vx-twist*track.Vy, scale*track.Vy+twist*track.Vx);
    }
}
