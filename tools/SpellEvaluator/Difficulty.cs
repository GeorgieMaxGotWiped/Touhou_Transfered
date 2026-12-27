using System.Security.Cryptography;
using System.Text.Json;

namespace SpellEvaluator;

internal readonly record struct CombatCounts(int Active,int Samples,int Close,int Vulnerable,int Dry);
internal record TimingCheck(int Start,Outcome Early,Outcome Late);

// Replay the same physical inputs. Only the length of ONE neutral segment changes.
// Do not change the world seed, the starting coordinates or the speed of a tap.
internal sealed class InputTape
{
    readonly List<Move> moves = [];
    int waiting, longest;
    bool locked;
    public int Start { get; private set; }
    public bool Eligible => longest>=2 && !locked;

    public void Record(Move move,bool active,bool inputLocked)
    {
        locked |= inputLocked;
        if (!active || move.FireBow) waiting=0;
        else if (move.X==0 && move.Y==0) waiting++;
        else
        {
            if (waiting>longest) (Start,longest)=(moves.Count,waiting);
            waiting=0;
        }
        moves.Add(move);
    }

    public Move At(int index,int shift)
    {
        if (index>=Start+shift) index-=shift;
        else if (index>=Start) index=Start-1;
        return index<moves.Count ? moves[index] : new(0,0,true);
    }
}

internal record PlayerSample(int Attempts,int Captures,int StrictReplays);
internal record Dimensions(double? Evasion, double? Precision, double? Planning, double? Output,
    double? PressureSeconds,double? ClearSeconds,int Samples,int VulnerableFrames,int TimedRoutes,
    int TimingFailures,int TimingLimits,int Pairs,int LostWithoutGuide,int WonWithoutGuide,
    int ClearCount,int Seeds,double? Low,double? High,
    double? EarlyHitPct,double? HitSeconds,int HitCount);

internal static class Difficulty
{
    // No dependence on the order or contents of cards selected for this run.
    // If a character lacks training data, use an explicit synthetic reference.
    public static readonly MovementFit Reference = new(0,[[new Stance(0,590)]],
        [3,6,9,12,12],[3,6,10,12,12]);

    public static string Signature(MovementFit fit) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fit)))[..16];

    public static Trial Run(Card card,Profile model,Options o,MovementFit fit,int seed,int repeat)
    {
        var tape = model.Key=="skilled" ? new InputTape() : null;
        var style = model.Key=="probe" ? null : fit;
        var trial = Simulation.Run(card,model,o.Character,seed,repeat,o.Limit,fit:style,commands:tape);
        if (tape is not { Eligible:true } || !trial.Won) return trial;
        Outcome Shift(int delta) => Simulation.Run(card,model,o.Character,seed,repeat,o.Limit,
            fit:style,commands:tape,offset:delta).Result;
        return trial with {Timing=new(tape.Start+1,Shift(-2),Shift(2))};
    }

    // Each component has its own denominator. These explain the observed
    // failure rate. Adding them as penalties would count the same death twice.
    public static Dimensions Describe(Trial[] trials,bool survival,double? score)
    {
        var skilled = trials.Where(t=>t.Profile=="skilled").ToArray();
        var local = trials.Where(t=>t.Profile=="local").ToDictionary(t=>(t.Seed,t.Repeat));
        int lost=0, reverse=0, comparable=0, routes=0, failures=0, censored=0;
        foreach (var t in skilled)
        {
            if (t.Won && t.Timing is { } test)
            {
                if (test.Early==Outcome.Limit || test.Late==Outcome.Limit) censored++;
                else
                {
                    routes++;
                    if (test.Early!=Outcome.Capture) failures++;
                    if (test.Late!=Outcome.Capture) failures++;
                }
            }
            if (!local.TryGetValue((t.Seed,t.Repeat),out var b) ||
                (t.StartX,t.StartY)!=(b.StartX,b.StartY) || t.Result==Outcome.Limit || b.Result==Outcome.Limit) continue;
            comparable++;
            if (t.Won)
            {
                if (!b.Won) lost++;
            }
            else if (b.Won) reverse++;
        }
        int n = skilled.Select(t=>t.Seed).Distinct().Count();
        // Bound variation of the per-seed weighted mean (including all repeats).
        // One seed contributes one value in [0,100], regardless of profile count.
        double bound = 100*Math.Sqrt(Math.Log(40)/(2*Math.Max(1,n)));
        double? low = score is double s && n>0 ? Math.Max(0,Math.Floor((s-bound)*10)/10) : null;
        double? high = score is double v && n>0 ? Math.Min(100,Math.Ceiling((v+bound)*10)/10) : null;
        double? Pct(long x,long y) => y>0 ? Math.Round(100d*x/y,2) : null;
        var clears = skilled.Where(t=>t.Won && t.Combat.Active>0).ToArray();
        double? Median(Func<Trial,double> f) => clears.Length>0 ?
            Math.Round(MotionStats.Median(clears.Select(f)),2) : null;
        int samples=skilled.Sum(t=>t.Combat.Samples), vulnerable=skilled.Sum(t=>t.Combat.Vulnerable);
        bool complete = skilled.All(t=>t.Result!=Outcome.Limit);
        // Give context even when no route clears. Conditional hit time and
        // unconditional early-hit risk have different denominators.
        var hits=skilled.Where(t=>t.Result==Outcome.Hit).ToArray();
        return new(
            complete ? Pct(skilled.Sum(t=>t.Combat.Close),samples) : null,
            complete && censored==0 ? Pct(failures,2*routes) : null,
            complete && comparable==skilled.Length && (clears.Length>0 || reverse>0)
                ? Pct(lost-reverse,comparable) : null,
            complete && !survival ? Pct(skilled.Sum(t=>t.Combat.Dry),vulnerable) : null,
            complete ? Median(t=>t.Combat.Close*3d/60) : null,
            complete ? Median(t=>t.Combat.Active/60d) : null,
            samples,vulnerable,routes,failures,censored,comparable,lost,reverse,clears.Length,n,low,high,
            complete ? Pct(hits.Count(t=>t.Combat.Active<=300),skilled.Length) : null,
            complete && hits.Length>0 ? Math.Round(MotionStats.Median(hits.Select(t=>t.Combat.Active/60d)),2) : null,
            hits.Length);
    }
}
