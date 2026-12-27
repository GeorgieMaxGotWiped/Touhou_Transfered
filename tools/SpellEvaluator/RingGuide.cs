using TouhouTransfered.Core.Player;

namespace SpellEvaluator;

// Read the open arc in an expanding ring while the complete lower half is visible.
// The return wave shares the opening. Aim to cross both at similar distances.
internal sealed class RingGuide
{
    readonly List<double> bearings = [];
    readonly List<(double Time,double Bearing)> crossings = [];
    const double Degree = Math.PI/180;

    internal bool FindOpening(IReadOnlyList<Track> dots, double cx, double cy,
                              out double bearing, out double radius, out double speed)
    {
        bearing = radius = speed = 0;
        bearings.Clear();
        double visibleRadius = Math.Min(cx,576-cx);
        foreach (var t in dots)
        {
            double x = t.Shape.X-cx, y = t.Shape.Y-cy;
            if (y<0 || t.Shape.Line || t.Shape.Radius>8) continue;
            double r = Math.Sqrt(x*x+y*y);
            if (r<40 || r>visibleRadius || (radius>0 && r>radius+3)) continue;
            double v = (x*t.Vx+y*t.Vy)/r;
            if (v<1 || Math.Abs(x*t.Vy-y*t.Vx) > .08*r*v) continue;
            if (radius==0 || r<radius-3)
            {
                bearings.Clear();
                speed = 0;
                radius = r;
            }
            bearings.Add(Math.Atan2(x,y));
            speed += v;
        }
        if (bearings.Count < 12) return false;
        speed /= bearings.Count;
        bearings.Sort();
        double width = 20*Degree;
        for (int i=1;i<bearings.Count;i++)
        {
            double gap = bearings[i]-bearings[i-1];
            double mid = (bearings[i]+bearings[i-1])*.5;
            if (gap < width || gap>60*Degree || Math.Abs(mid)>60*Degree) continue;
            bearing = mid;
            width = gap;
        }
        return width>20*Degree;
    }

    internal Goal? Choose(Observation seen, int frame, int delay, PlayerState p)
    {
        double cx = seen.BossX, cy = seen.BossY;
        double distance = .75*(PlayerState.PlayBottom-cy);
        if (FindOpening(seen.Tracks,cx,cy,out double angle,out double radius,out double speed))
        {
            double time = frame-delay+(distance-radius)/speed;
            if (crossings.Count == 0 || time-crossings[^1].Time>15)
                crossings.Add((time,angle));
        }
        double look = frame+8;
        while (crossings.Count>1 && crossings[1].Time<=look) crossings.RemoveAt(0);
        if (crossings.Count==0 || look-crossings[^1].Time>72) return null;
        double aim = crossings[0].Bearing;
        if (crossings.Count>=2 && look>crossings[0].Time)
        {
            double u = (look-crossings[0].Time)/(crossings[1].Time-crossings[0].Time);
            aim += u*(crossings[1].Bearing-aim);
        }
        double x = cx+distance*Math.Sin(aim), y = cy+distance*Math.Cos(aim);
        if (seen.Impel!=0) y = p.Y+seen.Impel*40;
        return new(x,y,1.2,seen.Impel!=0 ? 1.6 : .75);
    }
}
