using TouhouTransfered.Core.Player;

namespace SpellEvaluator;

// Used only on a delayed observation, once per input decision. Parallel streams
// are easy to group. Several converging bearings make it harder to distinguish
// individual shots and compare distant openings at the same time.
internal sealed class VisualCrowding(int seed)
{
    readonly Random sampling = new(seed);
    int lastFrame;
    double sustained;
    public double Load { get; private set; }

    const double Radius = 128;
    const double Lane = 64;
    const double LookAhead = 54;

    static bool Nearby(in Track t,double dx,double dy) =>
        !t.Shape.Line && t.Arm<=0 && t.Waiting<=0 && t.Expire>0 &&
        dx*dx+dy*dy<=Radius*Radius && t.Vx*t.Vx+t.Vy*t.Vy>=.35*.35;

    internal static double Measure(List<Track> tracks,double x,double y)
    {
        int count=0;
        double ux=0,uy=0;
        foreach (var t in tracks)
        {
            double dx=t.Shape.X-x,dy=t.Shape.Y-y;
            if (!Nearby(t,dx,dy)) continue;
            double speed=Math.Sqrt(t.Vx*t.Vx+t.Vy*t.Vy);
            double along=-(dx*t.Vx+dy*t.Vy);
            if (along<0 || along>LookAhead*speed*speed || Math.Abs(dx*t.Vy-dy*t.Vx)>Lane*speed)
                continue;
            count++;
            ux+=t.Vx/speed;
            uy+=t.Vy/speed;
        }
        if (count<=4) return 0;
        // Circular variance. A compact fan of parallel shots contributes very
        // little even if the fan contains dozens of individually visible dots.
        double spread=1-Math.Sqrt(ux*ux+uy*uy)/count;
        return Math.Clamp(Math.Min((count-4)/4d,(spread-.01)/.025),0,1);
    }

    public void Observe(List<Track> tracks,int frame,PlayerState p,Profile model)
    {
        int elapsed=Math.Clamp(frame-lastFrame,0,12);
        lastFrame=frame;
        double local=Measure(tracks,p.X,p.Y);
        sustained+=(local-sustained)*(1-Math.Exp(-elapsed/(local>sustained?24d:14d)));
        Load=Math.Clamp((sustained-.33)/.5,0,1);
        if (Load==0) return;

        // Dither the sampling origin to avoid privileging a particular pixel
        // column. Use the same estimate in the gap guide and the path search.
        // Never feed these errors into collision checks or velocity history.
        double pitch=Math.Clamp(4*model.Margin,6,20);
        double ox=sampling.NextDouble()*pitch,oy=sampling.NextDouble()*pitch;
        for (int i=0;i<tracks.Count;i++)
        {
            var t=tracks[i];
            var s=t.Shape;
            if (!Nearby(t,s.X-p.X,s.Y-p.Y)) continue;
            double x=ox+pitch*Math.Round((s.X-ox)/pitch);
            double y=oy+pitch*Math.Round((s.Y-oy)/pitch);
            t.Shape=s with { X=s.X+(x-s.X)*Load, Y=s.Y+(y-s.Y)*Load };
            tracks[i]=t;
        }
    }
}
