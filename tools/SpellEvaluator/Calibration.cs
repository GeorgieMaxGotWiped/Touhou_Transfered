using System.Text.Json;
using System.Text.Json.Serialization;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;

namespace SpellEvaluator;

internal readonly record struct MotionPoint(int T, double X, double Y, double BossX, double BossY,
    double Hp, int Dx, int Dy, bool Focus);

internal record PracticeInput(int Version, string Id, string Card, string Character, string Art, int Power,
    bool DebugInvincible, bool UsedBomb, bool AutoShoot, bool ForceFocus, string Result,
    PracticeHit[] Hits, PracticeFrame[] Frames);

internal record PlayerRoute(string Id, string Result, string? Hit, bool Truncated, MotionPoint[] Points)
{
    [JsonIgnore] public PracticeFrame[] Source { get; init; } = [];
    public bool? Verified { get; set; }
    public double? MaxBossError { get; set; }
    public double? MaxHpError { get; set; }
    [JsonIgnore] public bool StrictReplay => Verified == true && MaxBossError < 1 && MaxHpError < .01;
    public int? ShiftStart { get; set; }
    public int[]? WinningOffsets { get; set; }
    public BottomRelease? Release { get; set; }

    // After contact the deathbomb window, shield or retry is outside the clean-capture task.
    public static PlayerRoute? Read(PracticeInput r, string hero, string art)
    {
        if (r.Version != 1 || r.Character != hero || r.Art != art || r.Power != RunState.FullPower ||
            r.DebugInvincible || r.ForceFocus || r.AutoShoot || r.Hits == null || r.Frames == null ||
            r.Result is not ("Hit" or "Capture" or "Timeout")) return null;
        var hit = r.Hits.FirstOrDefault();
        if ((hit != null) != (r.Result == "Hit")) return null;
        int end = hit?.Frame ?? r.Frames.Length;
        if (end < 1 || end > r.Frames.Length) return null;
        var points = new List<MotionPoint>();
        for (int i = 0; i < end; i++)
        {
            var f = r.Frames[i];
            if (f.Frame != i+1 || f.GameSpeed != 1 || f.InputLocked ||
                f.Dx is < -1 or > 1 || f.Dy is < -1 or > 1 ||
                f.X < PlayerState.PlayLeft || f.X > PlayerState.PlayRight ||
                f.Y < PlayerState.PlayTop || f.Y > PlayerState.PlayBottom ||
                (r.UsedBomb && f.BombPressed)) return null;
            if (f.SpellFrame > 0)
                points.Add(new(f.SpellFrame,f.X,f.Y,f.BossX,f.BossY,f.BossHp,f.Dx,f.Dy,f.Focus));
        }
        if (points.Count == 0 || (r.UsedBomb && !r.Frames.Skip(end).Any(f => f.BombPressed))) return null;
        return new(r.Id,r.Result,hit?.Cause,end < r.Frames.Length,points.ToArray()) { Source=r.Frames[..end] };
    }
}

internal record ReleaseResult(int Earlier, Outcome Result, int SpellFrame, double X);
internal record BottomRelease(int Start, int Held, int Dx, int Dy, bool Focus, ReleaseResult[] Results);

// Godot spawns the practice boss after the first update, with variable render dt
// during vertical entry. Recover just those steps from the observed Y.
// During the spell the ordinary simulation owns the boss, shots, contacts and damage.
internal record RecordedInput(PracticeFrame[] Frames, int Start = int.MaxValue, int Offset = 0)
{
    // Zero-based index of the first frame without the horizontal key.
    // This experiment only runs with a constant vertical key, focus and fire.
    internal int ReleaseFrom { get; init; } = int.MaxValue;

    public (Move Move,bool Shoot) At(int frame)
    {
        int i = frame-1;
        if (i >= ReleaseFrom)
            return (new Move(0,Frames[^1].Dy,Frames[^1].Focus),Frames[^1].Shoot);
        if (i >= Start && i-Offset < Start) i = Start-1;
        else if (i >= Math.Min(Start,(long)Start+Offset)) i -= Offset;
        if (i >= Frames.Length) return (new Move(0,0,true),Frames[^1].Shoot);
        var f = Frames[i];
        return (new Move(f.Dx,f.Dy,f.Focus,f.BombPressed),f.Shoot);
    }

    public double Step(int frame,BossEntity boss) =>
        frame <= Frames.Length && Frames[frame-1].SpellFrame == 0 && boss.MoveSpeed > 0
        ? Math.Abs(Frames[frame-1].BossY-boss.Y)/boss.MoveSpeed/60 : 1d/60;

    public static void Verify(Card card,PlayerRoute route,Options o,bool testTiming)
    {
        if (route.Source.Length == 0) return;
        var replay = new RecordedInput(route.Source);
        var path = new List<MotionPoint>();
        Trial Play(RecordedInput input,List<MotionPoint>? trace = null) =>
            Simulation.Run(card,Profile.Standard[2],o.Character,o.Seed,0,route.Source.Length+60,
                trace:trace,recording:input);
        Trial check = Play(replay,path);
        route.Verified = Matches(route,check,path);
        if (!route.Verified.Value) return;
        var pairs = path.Zip(route.Points);
        route.MaxBossError = pairs.Max(p=>double.Hypot(p.First.BossX-p.Second.BossX,p.First.BossY-p.Second.BossY));
        route.MaxHpError = pairs.Max(p=>Math.Abs(p.First.Hp-p.Second.Hp));
        if (!testTiming || !route.StrictReplay) return;
        if (check.Result==Outcome.Hit)
        {
            route.Release = replay.CheckBottomRelease(input =>
                Simulation.Run(card,Profile.Standard[2],o.Character,o.Seed,0,route.Source.Length+180,
                    recording:input));
        }
        if (!check.Won) return;
        // Shift the entire suffix following the longest stationary input, preserving
        // the exact lengths of taps and pauses. Keep the selected shift inside the spell.
        int pause = 0, longest = 0, start = 0;
        for (int i=0;i<route.Source.Length;i++)
        {
            var f = route.Source[i];
            if (f.SpellFrame <= 0 || f.BombPressed) { pause=0; continue; }
            if (f.Dx==0 && f.Dy==0) { pause++; continue; }
            if (pause > longest) { longest=pause; start=i; }
            pause=0;
        }
        if (longest < 30) return;
        route.ShiftStart = route.Source[start].SpellFrame;
        route.WinningOffsets = Enumerable.Range(-30,61)
            .Where(d=>Play(replay with { Start=start,Offset=d }).Won).ToArray();
    }

    // Preserve the real prefix. Shorten only the last horizontal press on the
    // bottom edge, then keep the other keys down. Never ask the pilot to take over.
    internal BottomRelease? CheckBottomRelease(Func<RecordedInput,Trial> play)
    {
        int end=Array.FindLastIndex(Frames,f=>f.Dx!=0);
        if (end<0) return null;
        var tap=Frames[end];
        int start=end;
        while (start>0 && Frames[start-1].Dx==tap.Dx) start--;
        if (start==0 || Frames[start-1].Y!=PlayerState.PlayBottom || tap.Dy<0 || !tap.Shoot)
            return null;
        for (int i=start;i<Frames.Length;i++)
        {
            var f=Frames[i];
            if (f.SpellFrame<=0 || f.Y!=PlayerState.PlayBottom || f.Dy!=tap.Dy ||
                f.Focus!=tap.Focus || !f.Shoot || f.InputLocked || f.BombPressed) return null;
        }
        int held=end-start+1;
        var results=new List<ReleaseResult>();
        for (int earlier=0;earlier<=Math.Min(held,20);earlier++)
        {
            var trial=play(this with {ReleaseFrom=end+1-earlier});
            results.Add(new(earlier,trial.Result,trial.SpellFrame,trial.X));
        }
        return new(Frames[start].SpellFrame,held,tap.Dx,tap.Dy,tap.Focus,results.ToArray());
    }

    internal static bool Matches(PlayerRoute route, Trial check, IReadOnlyList<MotionPoint> path)
    {
        // StageState.OnPlayerHit records all non-bullet stage 5/6 hazards as "Hazard".
        string cause = check.Cause is "Terminal" or "Nuclear" or "Ray" or "Grab" ? "Hazard" : check.Cause;
        return check.Frame == route.Source.Length && check.Result.ToString() == route.Result &&
            (route.Hit == null || route.Hit == cause) && path.Count == route.Points.Length &&
            path.Zip(route.Points).All(p => p.First.T==p.Second.T &&
                Math.Abs(p.First.X-p.Second.X)<.001 && Math.Abs(p.First.Y-p.Second.Y)<.001 &&
                double.IsFinite(p.First.BossX) && double.IsFinite(p.First.BossY) && double.IsFinite(p.First.Hp)) &&
            path.Count > 0 && Math.Abs(path[^1].Hp-route.Points[^1].Hp)<.01;
    }
}

internal sealed class MotionStats
{
    public int Frames { get; private set; }
    public int Low { get; private set; }
    public int Idle { get; private set; }
    public int Steps { get; private set; }
    public int Still { get; private set; }
    public int PressedStill { get; private set; }
    public int Bottom { get; private set; }
    public int Focused { get; private set; }
    public int Turns { get; private set; }
    public double OffsetSum { get; private set; }
    public double Travel { get; private set; }
    public List<int> Holds { get; } = [];
    public List<int> Pauses { get; } = [];

    public void Add(IReadOnlyList<MotionPoint> points)
    {
        // Neither endpoint is guaranteed to be a complete key hold. Never join two attempts.
        int start = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            Frames++;
            OffsetSum += Math.Abs(p.X-p.BossX);
            if (i>0)
            {
                var prev=points[i-1];
                Steps++;
                Travel += Math.Abs(p.X-prev.X);
                if (p.X==prev.X && p.Y==prev.Y)
                {
                    Still++;
                    if (p.Dx!=0 || p.Dy!=0) PressedStill++;
                }
            }
            if (p.Y==PlayerState.PlayBottom) Bottom++;
            if (p.Y >= 600) Low++;
            if (p.Dx == 0 && p.Dy == 0) Idle++;
            if (p.Focus) Focused++;
            var first = points[start];
            if (first.Dx == p.Dx && first.Dy == p.Dy) continue;
            Turns++;
            if (start > 0) (first.Dx == 0 && first.Dy == 0 ? Pauses : Holds).Add(i-start);
            start = i;
        }
    }

    public object Summary()
    {
        double? Pct(int n,int total) => total == 0 ? null : Math.Round(100d*n/total,1);
        return new { Frames, Low = Pct(Low,Frames), Idle = Pct(Idle,Frames), Focus = Pct(Focused,Frames),
            Bottom=Pct(Bottom,Frames), Still=Pct(Still,Steps), PressedStill=Pct(PressedStill,Steps),
            MeanOffset = Math.Round(OffsetSum/Math.Max(1,Frames),1),
            TravelPerSecond = Math.Round(60*Travel/Math.Max(1,Frames),1),
            Turns = Math.Round(Turns*60d/Math.Max(1,Frames),2), Count = Holds.Count,
            Short = Pct(Holds.Count(n=>n<=3),Holds.Count),
            MoveMedian = Holds.Count == 0 ? (double?)null : Median(Holds.Select(n=>(double)n)),
            PauseMedian = Pauses.Count == 0 ? (double?)null : Median(Pauses.Select(n=>(double)n)) };
    }

    public static double Median(IEnumerable<double> values)
    {
        double[] a = values.Order().ToArray();
        return (a[a.Length/2]+a[(a.Length-1)/2])/2;
    }
}

internal record Stance(double Offset, double Height);
internal record MovementFit(int Runs, Stance[][] Stances, int[] Taps, int[] Stops)
{
    public const int StanceFrames = 60;
    [JsonIgnore] public int FirstInterval { get; } =
        (int)Math.Ceiling(MotionStats.Median(Taps.Concat(Stops).Select(n=>(double)n)));
    public static MovementFit? Train(IEnumerable<PlayerRoute> routes,string? exclude = null)
    {
        var data = routes.Where(r => r.Id != exclude).ToArray();
        var stats = new MotionStats();
        foreach (var r in data) stats.Add(r.Points);
        if (stats.Holds.Count == 0 || stats.Pauses.Count == 0) return null;
        // A decision may continue the preceding input. Cap the interval at
        // one search layer, leaving long crossings to successive decisions.
        int[] Intervals(List<int> values)
        {
            return values.Select(n=>Math.Min(n,12)).Order().ToArray();
        }
        // Sample a joint distribution of height and horizontal offset, not a fixed
        // bottom lane. A stance is a soft goal only; movement uses real inputs.
        var stances = data.Select(r => r.Points.Chunk(StanceFrames)
            .Where(w => w.Length>=StanceFrames/2)
            .Select(w=>new Stance(MotionStats.Median(w.Select(p=>p.X-p.BossX)),
                                  MotionStats.Median(w.Select(p=>p.Y)))).ToArray())
            .Where(series=>series.Length>0).ToArray();
        return stances.Length == 0 ? null : new(data.Length,stances,
            Intervals(stats.Holds),Intervals(stats.Pauses));
    }
}

internal static class Calibration
{
    internal record Pool(Card[] Cards, List<PlayerRoute> Routes, Dictionary<string,int> Excluded, int Files);

    internal static Pool Load(Options o,JsonSerializerOptions json, Card[]? selection=null)
    {
        if (o.CoreMask && selection!=null) return new(selection,[],[],0);
        string folder = Path.Combine(Assets.Root(),"practice-records");
        var catalog = Card.All().ToDictionary(c=>c.Id);
        if (selection!=null) foreach (var card in selection) catalog[card.Id]=card;
        var routes = new List<PlayerRoute>();
        int files = 0;
        foreach (string file in Directory.Exists(folder) ? Directory.EnumerateFiles(folder,"*.json").Order() : Enumerable.Empty<string>())
        {
            files++;
            try
            {
                using var input = File.OpenRead(file);
                var r = JsonSerializer.Deserialize<PracticeInput>(input,json);
                if (r?.Id != null && catalog.TryGetValue(r.Id,out var card) && r.Card == card.Info.CardName &&
                    PlayerRoute.Read(r,o.Character,o.Art) is { } route) routes.Add(route);
            }
            catch (JsonException) { Console.WriteLine($"跳过无效记录 {Path.GetFileName(file)}"); }
        }
        var cards = selection ?? (o.All || o.Stage != null || o.Id != null || o.Boss != null || o.Index != null || o.Mid
            ? o.Select().Select(c=>catalog[c.Id]).ToArray() : catalog.Values.Where(c=>routes.Any(r=>r.Id==c.Id)).ToArray());
        if (selection==null && routes.Count==0) throw new ArgumentException($"没有匹配 {o.Character} / {o.Art} 的常速练习记录。");
        // A mechanics revision may invalidate an old route without changing its ID.
        // Check the training cards too, even on a single-card run without example traces.
        var selectedIds = cards.Select(c=>c.Id).ToHashSet();
        Assets.LoadMasks(cards.Concat(routes.Select(r=>catalog[r.Id])).DistinctBy(c=>c.Id).ToArray(),o.Art);
        foreach (var route in routes)
            RecordedInput.Verify(catalog[route.Id],route,o,selection==null && !o.NoReplay && selectedIds.Contains(route.Id));
        var excluded = routes.Where(r=>r.Verified!=true).GroupBy(r=>r.Id)
            .ToDictionary(g=>g.Key,g=>g.Count());
        foreach (var (id,n) in excluded) Console.WriteLine($"{id} 复现不符，排除 {n} 局");
        routes.RemoveAll(r=>r.Verified!=true);
        return new(cards,routes,excluded,files);
    }

    public static int Run(Options o,JsonSerializerOptions json,bool openReport)
    {
        if (o.CoreMask || o.List || o.Diagnose || o.Repeats != 1)
            throw new ArgumentException("真人校准使用实机蒙板，每种子一组配对输入。");
        var (cards,routes,excluded,files)=Load(o,json);
        var full = MovementFit.Train(routes) ?? throw new ArgumentException(
            $"没有足够的 {o.Character} / {o.Art} 可复现移动与停顿记录。");
        string output = Path.GetFullPath(o.Output ?? Path.Combine(Assets.Root(),"previews","checks","spells",
            DateTime.Now.ToString("'calibration-'yyyyMMdd-HHmmss-fff")));
        Directory.CreateDirectory(output);
        Console.WriteLine($"纳入 {routes.Count}/{files} 局，每张卡 {o.Runs} 对 · {output}");
        var overview = new MotionStats();
        foreach (var r in routes) overview.Add(r.Points);
        var pairedOriginal = new MotionStats();
        var pairedAdapted = new MotionStats();
        var results = new List<object>();
        var standard = Profile.Standard.Single(p=>p.Key=="skilled");
        // Observe on tick boundaries so an empirical five-tick hold is actually five
        // ticks. Reaction delay, forecast horizon and spatial search width stay fixed.
        var adapted = standard with { Key="adapted", Name="按键校准", Interval=1, Weight=0 };
        bool limited = false;
        foreach (var card in cards)
        {
            var human = routes.Where(r=>r.Id==card.Id).ToArray();
            var stats = new MotionStats();
            foreach (var route in human) stats.Add(route.Points);
            var fit = MovementFit.Train(routes,card.Id);
            Console.WriteLine($"{card.Id} 训练 {fit?.Runs ?? 0} 局，留出 {human.Length} 局");
            int? pairedSeed = null;
            object Evaluate(Profile model,MovementFit? style)
            {
                var trials = new Trial[o.Runs];
                var sum = new MotionStats();
                Parallel.For(0,o.Runs,new ParallelOptions {MaxDegreeOfParallelism=o.Jobs},i=>
                {
                    var trace = new List<MotionPoint>();
                    trials[i] = Simulation.Run(card,model,o.Character,o.Seed+i,0,o.Limit,fit:style,trace:trace);
                    lock (sum)
                    {
                        sum.Add(trace);
                        if (human.Length>0 && fit!=null)
                            (style==null ? pairedOriginal : pairedAdapted).Add(trace);
                    }
                });
                int wins = trials.Count(t=>t.Won);
                int limits = trials.Count(t=>t.Result==Outcome.Limit);
                limited |= limits > 0;
                Console.WriteLine($"  {model.Name} {wins}/{o.Runs}  截断 {limits}  {JsonSerializer.Serialize(sum.Summary(),json)}");
                // Show one actual trial close to the median duration, without favoring clears.
                // Re-run just that seed to bound memory even on large batches.
                object? example = null;
                if (!o.NoReplay && human.Length>0)
                {
                    pairedSeed ??= trials.OrderBy(t=>t.SpellFrame).ThenBy(t=>t.Seed).ElementAt((o.Runs-1)/2).Seed;
                    Trial selected = trials[pairedSeed.Value-o.Seed];
                    var path = new List<MotionPoint>();
                    Trial replay = Simulation.Run(card,model,o.Character,selected.Seed,0,o.Limit,fit:style,trace:path);
                    if (replay != selected) throw new InvalidOperationException($"复测不一致 {card.Id} {model.Key}");
                    example = new { selected.Seed, selected.Result, selected.SpellFrame, selected.Cause,
                        points = path.Select(p=>new {p.T,X=Math.Round(p.X,1),Y=Math.Round(p.Y,1)}) };
                }
                return new { wins,limits, stats=sum.Summary(),trials,example };
            }
            var boss = card.Timeline.CreateBoss!();
            double? endHp = card.Survival ? null : boss.RingThresholds()?.SpTo;
            var calibrated = fit==null ? null : Evaluate(adapted,fit);
            results.Add(new {card.Id,card.Info.CardName,card.Info.BossName,card.Survival,endHp,fit,human,stats=stats.Summary(),
                original=Evaluate(standard,null),adapted=calibrated});
        }
        var data = JsonSerializer.Serialize(new { o.Runs,o.Character,o.Art,o.Seed,files,excluded,full,
            stats=overview.Summary(),original=pairedOriginal.Summary(),adapted=pairedAdapted.Summary(),
            cards=results },json);
        File.WriteAllText(Path.Combine(output,"calibration.json"),data);
        File.WriteAllText(Path.Combine(output,"index.html"),Assets.Resource("Calibration.html").Replace("/*DATA*/",data));
        Console.WriteLine(Path.Combine(output,"index.html"));
        if (openReport && !Console.IsInputRedirected)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(output,"index.html"))
                { UseShellExecute=true });
        return limited ? 2 : 0;
    }
}
