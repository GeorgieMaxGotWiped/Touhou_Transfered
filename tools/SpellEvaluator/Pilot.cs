using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;

namespace SpellEvaluator;

internal record Profile(string Key, string Name, int Delay, int Interval, int Horizon, int Width,
                        double Margin, double Error, double Weight)
{
    public static readonly Profile[] Standard =
    [
        new("novice","新手",22,8,30,2,8,.085,.15),
        new("regular","普通",15,5,50,3,5,.045,.35),
        new("skilled","熟练",10,3,75,4,3,.02,.30),
        new("expert","高手",6,2,100,5,1.5,.008,.20),
        new("probe","极限探针",0,1,180,6,.7,0,0)
    ];

    public static Profile[] Select(bool diagnose) => !diagnose ? Standard :
        [..Standard, Standard[2] with { Key="late", Name="反应 +8 帧", Delay=18, Weight=0 },
         Standard[2] with { Key="short", Name="预判减半", Horizon=38, Weight=0 }];

    public static Profile[] Benchmark(bool diagnose,bool board=false)
    {
        var control = Standard[2] with { Interval=1, Weight=0 };
        Profile[] profiles = [..Select(diagnose).Select(p=>p with { Interval=1 }),
            control with { Key="local", Name="局部预判", Horizon=38 }];
        return !board ? profiles : [..profiles,
            control with { Key="center", Name="中路避弹" },
            control with { Key="chase", Name="追射对照" }];
    }
}

internal readonly record struct Goal(double X, double Y, double Aim, double Vertical, bool FollowBoss = false,
                                     bool Fast = false, bool SideLane = false, bool Curtain = false)
{
    public static Goal Board(double startX,double startY,bool guide)
    {
        if (!guide) return new(288,startY,.22,.28);
        // Stay below and outside the board where there are fewer direct drops.
        // The choice is symmetric and depends only on the starting side.
        double width = ExtraSpells.QuadLeft - PlayerState.PlayLeft;
        double x = startX<288 ? PlayerState.PlayLeft+width/2 : PlayerState.PlayRight-width/2;
        return new(x,startY,.22,.28,SideLane:true);
    }

    public static Goal Choose(BossEntity boss, List<ICombatTarget> targets, PlayerState p, double baseline,
                              bool practice = false, bool guide = true)
    {
        if (guide && boss.Stage6Pattern is Stage6Spells.DominionState { Radius: >0 } ring)
        {
            // The two circles in the playfield show the current boundary.
            // Back away from the advancing rim instead of returning to the bottom.
            double y = Math.Min(baseline,boss.Y + .75*ring.Radius);
            return new(boss.X,y,.85,1);
        }
        if (guide && boss.Stage6Pattern is Stage6Spells.SlumberState)
        {
            // Inward waves enter from all four edges. Keep at least a reaction
            // interval of space below the ship even while the boss is stationary.
            return new(boss.X,Math.Min(baseline,PlayerState.PlayBottom-20*p.SpeedNormal),.85,.45);
        }
        if (guide && boss.ExtraPattern is ExtraSpells.BreachState { Columns.Count:>0 } breach)
        {
            var column = breach.Columns[^1];
            if (column.Age>=6 && column.Age<column.HoldFrames+60)
                return AvoidColumn(column,p.X,p.Y,baseline);
        }
        if (guide && boss.ExtraPattern is ExtraSpells.BreachState or ExtraSpells.StillnessState)
            return new(288,590,.22,.28,Curtain:true);
        if (practice && boss.Stage5Pattern is Stage5Spells.MaxorState maxor &&
            maxor.Phase != Stage5Spells.MaxorPhase.Spiral)
        {
            // No damage is possible yet. Wait near the center until a pickup is visible.
            Stage5Spells.Crystal? next = null;
            foreach (var c in maxor.Crystals)
                if (!c.Collected && c.Y >= 0 && c.Y <= p.Y+20 && (next == null || c.Y > next.Y))
                    next = c;
            return new(next?.X ?? 288,baseline,next == null ? .22 : .85,.32);
        }
        if (boss.Stage5Pattern is Stage5Spells.TerminalState t)
        {
            if (t.CenterOpen) return new(p.Y < Stage5Spells.DoorTop ? 104 : 288,335,5,5);
            int next = Array.IndexOf(t.Solved,false);
            var (x,y) = Stage5Spells.TerminalPoint(Stage5Spells.TerminalPositions[Math.Max(0,next)]);
            return new(x,y,5,5);
        }
        if (practice && guide && boss.ExtraPattern is ExtraSpells.VoltState volt)
        {
            double soonest = 75, mid = p.X;
            foreach (var wave in volt.Waves)
            {
                var a = wave.Terminal(-1);
                var b = wave.Terminal(1);
                if (!a.Alive || !b.Alive || a.Y < 0 || a.Y > 670 || a.Vy <= 0) continue;
                double arrival = (p.Y-a.Y)/a.Vy;
                if (arrival < -12 || arrival >= soonest) continue;
                soonest = arrival;
                mid = (a.X+b.X)*.5;
            }
            return new(mid,baseline,.22,.28,Fast:true);
        }
        if (boss.Stage5Pattern is Stage5Spells.ZooState zoo)
        {
            // Meet the falling bow where it stops. Chasing it up to the bear's
            // spawn point crosses the claws just as they arm.
            if (zoo.Stage == Stage5Spells.ZooStage.BowDrop)
                return new(zoo.BowX,guide ? 448 : zoo.BowY,5,5);
            if (zoo.Stage == Stage5Spells.ZooStage.BowReady)
                return new(boss.X,guide ? 448 : baseline,4,.3);
            if (zoo.Bear is { Alive: true } bear) return new(bear.X,baseline,1,.3);
        }
        if (guide && boss.ExtraPattern is ExtraSpells.MirrorState mirror)
        {
            // Aim for visible slits independently on each axis. Ignore sweeps already behind us.
            double x = 288, y = baseline, tx = 90, ty = 90;
            foreach (var sweep in mirror.Sweeps)
            {
                double across = sweep.Cross ? p.X : p.Y;
                double along = sweep.Cross ? p.Y : p.X;
                double origin = sweep.Origin(mirror.Frame);
                double line = sweep.ReflectedDistance(origin,across);
                double speed = sweep.Speed*sweep.Side*(sweep.IsReflected(origin,across) ? -1 : 1);
                double eta = (along-line)/speed;
                if (eta < -6) continue;
                if (sweep.Cross && eta < tx) { tx = eta; x = sweep.Gap(origin); }
                if (!sweep.Cross && eta < ty) { ty = eta; y = sweep.Gap(origin); }
            }
            return new(x,y,tx < 90 ? 2 : .25,ty < 90 ? 2 : .25);
        }
        if (boss.ExtraPattern is ExtraSpells.ManiaState mania)
        {
            if (mania.ImpelDirection != 0) return new(288,p.Y+mania.ImpelDirection*40,.45,1.5);
            if (mania.Ichor is { } clot && !mania.IchorPushed) return new(clot.X,baseline,2,.3);
        }
        if (boss.IsTimeSpellActive()) return new(288,baseline,.22,.28);
        double aim = boss.X;
        if (targets.Count > 0 && (boss.Invincible || targets[0] != boss))
        {
            double nearest = double.MaxValue;
            foreach (var target in targets)
            {
                var box = target.Hitbox;
                if (target == boss || box.Y > p.Y) continue;
                double distance = Math.Abs(p.X-box.X);
                if (distance < nearest) { nearest = distance; aim = box.X; }
            }
        }
        return new(aim,baseline,.85,.32,aim == boss.X && !boss.Invincible);
    }

    internal static Goal AvoidColumn(ExtraSpells.BreachColumn column,double x,double y,double baseline)
    {
        // Extrapolate only the already visible gravity axis to the current row.
        var a=column.Point(0,0);
        double vy=Math.Sin(column.Direction);
        double center=a.X+(y-a.Y)*Math.Cos(column.Direction)/vy;
        double clearance=ExtraSpells.BreachColumn.BoundHalfWidth/vy + 24;
        double left=center-clearance, right=center+clearance;
        bool goLeft=right>PlayerState.PlayRight-16 || (left>=PlayerState.PlayLeft+16 && x<center);
        return new(goLeft ? left : right,baseline,2,.32,Fast:Math.Abs(x-center)<clearance);
    }
}

internal readonly record struct Move(int X, int Y, bool Focus, bool FireBow=false)
{
    public PlayerInput Input => new() { Shoot = true, Focus = Focus,
        Left = X<0, Right = X>0, Up = Y<0, Down = Y>0 };
}

internal sealed class Pilot
{
    readonly record struct Node(double X, double Y, double Cost, Move First, Move Last);
    static readonly Move[] Moves = (from focus in new[] { true,false }
                                   from x in new[] {0,-1,1} from y in new[] {0,-1,1}
                                   where focus || x != 0 || y != 0 select new Move(x,y,focus)).ToArray();
    readonly Profile model;
    readonly Random noise;
    readonly MovementFit? fit;
    readonly Random cadence;
    int nextDecision;
    readonly Stance[]? positions;
    readonly Random posture;
    Stance[]? sideStances;
    int sideWindow;
    readonly MotionHistory history;
    readonly VisualCrowding? crowding;
    readonly RingGuide guide = new();
    double left = double.PositiveInfinity, right = double.NegativeInfinity;
    readonly Stance? resting;
    double retreatX;
    int retreatUntil;
    readonly Observation[] memory;
    readonly Slice[] slices;
    readonly int[] ends;
    Node[] beam, next;
    Move previous = Moves[0];
    const int Layer = 12;

    public Pilot(Profile profile, int seed, MovementFit? fit = null)
    {
        model = profile;
        this.fit = fit;
        cadence = new(seed ^ 398203);
        posture = new(seed ^ 73131);
        if (fit != null)
        {
            positions = fit.Stances[cadence.Next(fit.Stances.Length)];
            resting = new(positions[0].Offset,positions.Max(s=>s.Height));
        }
        noise = new Random(seed);
        history = new(profile,seed ^ 6291,fit!=null);
        if (fit!=null) crowding=new(seed ^ 172013);
        memory = Enumerable.Range(0,1+model.Delay/model.Interval).Select(_ => new Observation()).ToArray();
        beam = new Node[model.Width];
        next = new Node[model.Width];
        var steps = new List<Slice>();
        var layers = new List<int>();
        // Plan for a typical correction. The actual hold is drawn only after the decision.
        int first = fit?.FirstInterval ?? 4;
        for (int frame = 1; frame <= model.Horizon; frame++)
        {
            int stride = frame <= Layer ? (model.Delay <= 6 ? 1 : 2) : frame <= 36 ? 3 : 6;
            bool fine = frame == first && model.Interval <= 3;
            if (frame % stride != 0 && frame != model.Horizon && !fine) continue;
            steps.Add(new Slice { Time = frame });
            if (fine || frame % Layer == 0 || frame == model.Horizon) layers.Add(steps.Count);
        }
        slices = steps.ToArray();
        ends = layers.ToArray();
    }

    public Move Decide(int frame, PlayerState p, BulletManager bullets, BossEntity boss, Goal goal)
    {
        int now = frame/model.Interval;
        if (frame % model.Interval == 0)
            memory[now%memory.Length].Read(bullets,boss,goal,history);
        if (frame < model.Delay || frame < nextDecision || (frame-model.Delay)%model.Interval != 0) return previous;
        var seen = memory[((frame-model.Delay)/model.Interval)%memory.Length];
        crowding?.Observe(seen.Tracks,frame,p,model);
        Forecast(seen,p);
        var target = seen.Goal;
        if (target.Curtain)
            target=ReadCurtain(seen.Tracks,target,p.X,model.Delay,model.Horizon);
        if (target.SideLane && fit != null)
        {
            // Long survival phases outlast most recorded attempts. Continue with
            // another training sequence, without changing the tap/noise streams.
            sideStances ??= positions!;
            int window = Math.Max(0,seen.SpellTime-1)/MovementFit.StanceFrames;
            while (window-sideWindow >= sideStances.Length)
            {
                sideWindow += sideStances.Length;
                sideStances = fit.Stances[posture.Next(fit.Stances.Length)];
            }
            var stance = sideStances[window-sideWindow];
            double reach = (ExtraSpells.QuadLeft-PlayerState.PlayLeft)/2;
            target = target with { X=target.X+Math.Clamp(stance.Offset,-reach,reach),
                Y=Math.Max(target.Y,stance.Height) };
            if (Math.Abs(p.X-target.X) <= ExtraSpells.QuadCell)
                target = FollowGap(seen,p,target);
        }
        if (fit != null && model.Key!="local" && seen.PairedRings)
            target = guide.Choose(seen,frame,model.Delay,p) ?? target;
        if (positions != null && target.FollowBoss)
        {
            left = Math.Min(left,seen.BossX);
            right = Math.Max(right,seen.BossX);
            int window = Math.Max(0,seen.SpellTime-1)/MovementFit.StanceFrames;
            bool stationary = right-left < p.SpeedFocused && !seen.Tracks.Any(t=>t.Shape.Line);
            var stance = stationary ? resting! :
                window < positions.Length ? positions[window] : new Stance(0,positions[^1].Height);
            target = target with {
                X = Math.Clamp(target.X+stance.Offset,PlayerState.PlayLeft,PlayerState.PlayRight),
                Y = stance.Height
            };
            if (stationary)
            {
                double lane = fit!.FirstInterval*p.SpeedFocused;
                target = target with { X=seen.BossX+Math.Clamp(stance.Offset,-lane,lane) };
                if (model.Key!="local" && Math.Abs(p.Y-stance.Height) <= 36)
                    target = FollowGap(seen,p,target);
            }
            if (model.Key!="local") foreach (var warning in seen.Warnings)
            {
                if (double.Hypot(warning.X-p.X,warning.Y-p.Y)>180) continue;
                int side = p.X < warning.X ? -1 : 1;
                if (Math.Abs(p.X-warning.X)<20) side = p.X < 288 ? 1 : -1;
                retreatX = Math.Clamp(warning.X+side*150,60,516);
                retreatUntil = frame+45;
            }
            if (frame<retreatUntil) target = target with { X=retreatX };
        }
        Move choice = Search(p,target);
        // A missed correction holds the previous direction for one input interval.
        if (noise.NextDouble() >= model.Error) previous = choice;
        if (fit != null)
        {
            int[] times = previous.X == 0 && previous.Y == 0 ? fit.Stops : fit.Taps;
            nextDecision = frame + times[cadence.Next(times.Length)];
        }
        return previous;
    }

    Goal FollowGap(Observation seen, PlayerState p, Goal target)
    {
        // Project descending shots to the current row. Use the opening as an
        // aiming preference, leaving the time-dependent collision check in Search.
        Span<double> room = stackalloc double[41];
        room.Fill(32);
        bool found = false;
        foreach (var t in seen.Tracks)
        {
            if (t.Vy<.5 || t.Shape.Line) continue;
            double eta = (p.Y-t.Shape.Y)/t.Vy;
            if (eta < model.Delay || eta>model.Delay+36) continue;
            double dx = t.Shape.X+t.Vx*eta-p.X;
            if (Math.Abs(dx)>96) continue;
            found = true;
            for(int i=0;i<room.Length;i++)
                room[i] = Math.Min(room[i],Math.Abs(dx-(i-20)*4)-t.Shape.Radius);
        }
        if(!found) return target;
        double best = double.NegativeInfinity, x = p.X;
        int inset=(int)Math.Round(16*(crowding?.Load??0));
        for(int i=inset;i<room.Length-inset;i++)
        {
            double test = p.X+(i-20)*4;
            if(test<48 || test>528) continue;
            double score = room[i]-.18*Math.Abs(p.X-test)-.12*Math.Abs(test-target.X);
            if(score>best) { best=score; x=test; }
        }
        // Do not track the locally widest gap indefinitely as it drifts out
        // of the firing lane. A crowded field favours holding the current aim.
        double load=crowding?.Load??0;
        return target with { X=x+(target.X-x)*load };
    }

    // Look for a wide seam in the visible rain. No access to the scripted
    // passage coordinates, future emitters or unloaded rows.
    internal static Goal ReadCurtain(IEnumerable<Track> tracks,Goal target,double x,int delay,int horizon)
    {
        Span<double> clear=stackalloc double[61];
        clear.Fill(54);
        int count=0;
        foreach (var t in tracks)
        {
            if (t.Shape.Line || t.Vy<1 || Math.Abs(t.Vx)>.5*t.Vy) continue;
            double eta=(target.Y-t.Shape.Y)/t.Vy;
            if (eta<delay || eta>delay+horizon || eta<t.Arm || eta>=t.Expire) continue;
            double at=t.Shape.X+t.Vx*eta;
            if (at<0 || at>576) continue;
            count++;
            for(int i=0;i<clear.Length;i++)
                clear[i]=Math.Min(clear[i],Math.Abs(at-(48+i*8))-t.Shape.Radius);
        }
        if (count<10) return target;
        double best=double.NegativeInfinity,aim=x;
        for(int i=0;i<clear.Length;i++)
        {
            double test=48+i*8;
            double score=clear[i]-.075*Math.Abs(test-x)-.025*Math.Abs(test-288);
            if (clear[i]>=22 && score>best) (best,aim)=(score,test);
        }
        return double.IsNegativeInfinity(best) ? target : target with { X=aim, Aim=.85, Vertical=.7 };
    }

    void Forecast(Observation seen, PlayerState p)
    {
        foreach (var slice in slices) slice.Reset(slice.Time);
        foreach (var item in seen.Tracks)
        {
            if (item.Arm > model.Horizon+model.Delay || item.Expire <= model.Delay) continue;
            var track = item;
            double distance = Math.Max(Math.Abs(p.X-item.Shape.X),Math.Abs(p.Y-item.Shape.Y))-item.Shape.Radius;
            double speed = Math.Sqrt(item.Vx*item.Vx + item.Vy*item.Vy);
            bool linear = item.Brighten==0 && item.Accel == 0 && item.Ax == 0 && item.Ay == 0 && item.BounceSpeed <= 1 && !item.Shape.Line;
            if (linear && distance > 18 + p.SpeedNormal*model.Horizon + speed*(model.Horizon+model.Delay)) continue;
            int last = 0;
            foreach (var slice in slices)
            {
                int t = slice.Time+model.Delay;
                if (t >= item.Expire) break;
                if (t < item.Arm || (linear && distance > 18 + p.SpeedNormal*slice.Time + speed*t)) continue;
                track.Advance(t-last);
                last = t;
                var s = track.Shape;
                if (!s.Line && Math.Max(Math.Abs(p.X-s.X),Math.Abs(p.Y-s.Y)) > 16+s.Radius+p.SpeedNormal*slice.Time) continue;
                slice.Insert(s);
            }
        }
    }

    // Time-expanded beam search. Retain spatially distinct paths and execute only the first input.
    Move Search(PlayerState p, Goal goal)
    {
        // High-speed corrections cover much more ground before the next
        // decision. Prefer staying focused if several paths cross nearby.
        double load=crowding?.Load??0;
        double fastCost=.18+2*load;
        beam[0] = new(p.X,p.Y,0,previous,previous);
        int count = 1, start = 0;
        foreach (int end in ends)
        {
            int begin = start == 0 ? 0 : slices[start-1].Time;
            int size = 0;
            for (int i = 0; i < count; i++)
            foreach (var input in Moves)
            {
                if (goal.Fast && input.Focus && (input.X!=0 || input.Y!=0)) continue;
                var move = goal.Fast ? input with { Focus=false } : input;
                var n = beam[i];
                double speed = (move.Focus ? p.SpeedFocused : p.SpeedNormal)
                    * (move.X*move.Y != 0 ? PlayerState.DiagonalScale : 1);
                double x = n.X, y = n.Y;
                double cost = n.Cost + (move == n.Last ? 0 : .24) + (move.Focus ? 0 : fastCost);
                int last = begin;
                for (int j = start; j < end; j++)
                {
                    var slice = slices[j];
                    int dt = slice.Time-last;
                    last = slice.Time;
                    x = Math.Clamp(x+move.X*speed*dt, PlayerState.PlayLeft, PlayerState.PlayRight);
                    y = Math.Clamp(y+move.Y*speed*dt, PlayerState.PlayTop, PlayerState.PlayBottom);
                    double gap = slice.Gap(x,y);
                    if (gap <= 0)
                    {
                        cost += 100000.0/(slice.Time+1);
                        break;
                    }
                    double deficit = Math.Max(0, model.Margin+3-gap);
                    cost += dt*(deficit*deficit*.115 + .8/(gap+.25))/(1+slice.Time*.055);
                }
                // A habitual low position is legal. Keep the edge cost for the sides and
                // the top. Do not apply an aiming tolerance to puzzle or pickup goals.
                double bottom = 654-y;
                if (fit != null && (goal.FollowBoss || goal.SideLane))
                    bottom += Math.Max(0,goal.Y - (PlayerState.PlayBottom-36));
                double edge = Math.Min(Math.Min(x-32,544-x),Math.Min(y-16,bottom));
                double drift = Math.Abs(x-goal.X)*goal.Aim + Math.Abs(y-goal.Y)*goal.Vertical;
                // Crossing several moving streams requires a new visual fix.
                // Price actual travel (holding down at the boundary costs zero).
                cost += .12*load*(Math.Abs(x-n.X)+Math.Abs(y-n.Y))/(1+begin*.04);
                cost += (.04*drift + .13*Math.Max(0,36-edge))/(1+begin*.04);
                if (size == next.Length && cost >= next[size-1].Cost) continue;
                int replace = size;
                for (int j = 0; j < size; j++)
                    if (Math.Abs(x-next[j].X)<8 && Math.Abs(y-next[j].Y)<8) { replace = j; break; }
                if (replace < size && cost >= next[replace].Cost) continue;
                if (replace == size && size < next.Length) size++;
                int slot = Math.Min(replace,next.Length-1);
                while (slot > 0 && cost < next[slot-1].Cost) { next[slot] = next[slot-1]; slot--; }
                next[slot] = new(x,y,cost,start == 0 ? move : n.First,move);
            }
            (next,beam) = (beam,next);
            count = size;
            start = end;
        }
        return beam[0].First;
    }
}
