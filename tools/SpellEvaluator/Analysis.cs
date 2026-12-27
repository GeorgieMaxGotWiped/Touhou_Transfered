namespace SpellEvaluator;

internal record Rate(string Key, int Total, int Captures, int Hits, int Timeouts, int Limits,
    double? RatePct, double? Low, double? High, double? ClearSeconds);
internal record Risk(int Second, int Entered, int Hits, int Captures, int Timeouts, int Limits,
    double Percent, double Lower);
internal record Diagnostics(double? Gap, double ClosePct, double Turns, double Switches,
    double? DelayLoss, double? HorizonLoss, double? SeedSpread);
internal record Example(Trial Run, List<Snapshot> Frames);
internal record Report(string Id, int Stage, string Boss, string Name, bool Last, bool Survival,
    double? Score, string Grade, Rate[] Rates, Risk[] Curve, Risk? Peak, Diagnostics Metrics,
    string[] Notes, Trial[] Trials, Example? Replay = null)
{
    public Dimensions? Axes { get; init; }
    public int TrainingRuns { get; init; }
    public string? StyleId { get; init; }
    public PlayerSample? Observed { get; init; }
    public int Excluded { get; init; }
}
internal record Batch(string Version, string Character, string Art, int Seed, int Runs, int Repeats,
    int MaxFrames, Profile[] Profiles, List<Report> Cards);

internal static class Analysis
{
    static double Round(double x) => Math.Round(x,2);
    static double? Mean(IEnumerable<double> xs) => xs.Select(x => (double?)x).Average() is double avg ? Round(avg) : null;

    internal static (double Low,double High) Wilson(int wins, int n)
    {
        const double z = 1.959964;
        double p = (double)wins/n, z2 = z*z;
        double m = (p+z2/(2*n))/(1+z2/n), d = z*Math.Sqrt(p*(1-p)/n+z2/(4*n*n))/(1+z2/n);
        return (Round(Math.Max(0,m-d)*100),Round(Math.Min(1,m+d)*100));
    }

    static Rate Summarize(IGrouping<string,Trial> group)
    {
        int n = group.Count(), wins = group.Count(t => t.Won), limits = group.Count(t => t.Result == Outcome.Limit);
        bool interval = limits == 0 && group.All(t => t.Repeat == 0);
        var (lo,hi) = Wilson(wins,n);
        return new(group.Key,n,wins,group.Count(t => t.Result == Outcome.Hit),
            group.Count(t => t.Result == Outcome.Timeout),limits,limits > 0 ? null : 100.0*wins/n,
            interval ? lo : null,interval ? hi : null,Mean(group.Where(t => t.Won).Select(t => t.Frame/60.0)));
    }

    internal static Risk[] Curve(Trial[] trials)
    {
        int n = trials.Length;
        var counts = trials.ToLookup(t => (t.Frame-1)/60);
        var curve = new List<Risk>();
        for (int second = 0; n > 0; second++)
        {
            var group = counts[second];
            int hits = group.Count(t => t.Result == Outcome.Hit);
            curve.Add(new(second,n,hits,group.Count(t => t.Won), group.Count(t => t.Result == Outcome.Timeout),
                group.Count(t => t.Result == Outcome.Limit),Round(100.0*hits/n),Wilson(hits,n).Low));
            n -= group.Count();
        }
        return curve.ToArray();
    }

    static double Variance(double[] values)
    {
        double mean = values.Average();
        return values.Sum(x => (x-mean)*(x-mean))/(values.Length-1);
    }

    // Paired across the four profiles. Remove estimated within-seed input variance.
    static double? SeedSpread(Trial[] core, Dictionary<string,double> weights)
    {
        var groups = core.GroupBy(t => t.Seed).Select(seed => seed.GroupBy(t => t.Repeat)
            .Select(rep => rep.Sum(t => t.Won ? weights[t.Profile]*100 : 0)).ToArray()).ToArray();
        if (groups.Length < 2 || groups[0].Length < 2 || core.Any(t => t.Result == Outcome.Limit)) return null;
        double variance = Variance(groups.Select(g => g.Average()).ToArray());
        double noise = groups.Average(g => Variance(g)/g.Length);
        return Round(Math.Sqrt(Math.Max(0,variance-noise)));
    }

    public static Report Build(Card card, Profile[] profiles, Trial[] trials,
        MovementFit? fit=null,PlayerSample? observed=null,int excluded=0)
    {
        var weights = profiles.ToDictionary(p => p.Key,p => p.Weight);
        var core = trials.Where(t => weights[t.Profile] > 0).ToArray();
        var rows = trials.GroupBy(t => t.Profile).Select(Summarize).ToArray();
        var scored = rows.Where(r => weights[r.Key] > 0).ToArray();
        int needed=profiles.Count(p=>p.Weight>0);
        bool missing = scored.Length!=needed || core.GroupBy(t=>(t.Seed,t.Repeat)).Any(g=>
            g.Count()!=needed || g.Select(t=>t.Profile).Distinct().Count()!=needed ||
            g.Select(t=>(t.StartX,t.StartY)).Distinct().Count()!=1);
        double? score = missing || scored.Any(r => r.Limits > 0) ? null :
            Round(scored.Sum(r => weights[r.Key]*(100-r.RatePct!.Value)));
        string grade = score switch { null => "未定", <15 => "入门", <30 => "简单", <45 => "适中",
            <60 => "较难", <75 => "困难", <90 => "极难", _ => "极限挑战" };
        var risk = Curve(core);
        var peak = risk.Where(r => r.Hits > 0 && r.Entered >= Math.Max(4,core.Length*.1))
            .MaxBy(r => r.Lower);
        double seconds = core.Sum(t => (double)t.Frame)/60;
        double? Loss(string key) => rows.Single(r => r.Key == "skilled").RatePct -
            rows.SingleOrDefault(r => r.Key == key)?.RatePct is double value ? Round(value) : null;
        var metrics = new Diagnostics(Mean(core.Where(t => t.NearGap != null).Select(t => t.NearGap!.Value)),
            Round(100.0*core.Sum(t => (double)t.Close)/core.Sum(t => (double)t.Samples)),
            Round(core.Sum(t => (double)t.Turns)/seconds),Round(core.Sum(t => (double)t.FocusSwitches)/seconds),
            Loss("late"),Loss("short"),SeedSpread(core,weights));
        var notes = new List<string>();
        var axes=Difficulty.Describe(trials,card.Survival,score);
        if (card.BoardSurvival)
            notes.Add("棋盘结束时会自动收取，射击无法缩短战斗。主档默认已理解机制，采用侧面避弹。初见时的摸索成本未计入总分。");
        if (missing) notes.Add("主档未完整配对，本卡不评分。");
        if (fit?.Runs==0) notes.Add("缺少可用的其他符卡练习，使用固定按键样本。");
        if (excluded>0) notes.Add($"有 {excluded} 局实测未通过复现，已从训练与对照排除。");
        if (axes.ClearCount<10) notes.Add($"熟练档仅收取 {axes.ClearCount} 局，依赖成功路线的指标证据不足。");
        if (axes.TimingLimits>0) notes.Add("按键偏移试验有截断，暂不报告时机敏感度。");
        if (axes.WonWithoutGuide>axes.LostWithoutGuide)
            notes.Add("局部预判档收取更多，需检查路线策略或抽样波动。");
        if (axes.ClearCount==0 && axes.WonWithoutGuide==0 && axes.Pairs>0)
            notes.Add("熟练档和局部预判档均未收取，无法区分路线依赖。");
        if (core.Any(t => t.Result == Outcome.Limit)) notes.Add("达到仿真帧上限，暂不评分。增大 --max-frames 后复测。");
        if (core.Select(t => t.Seed).Distinct().Count() < 30) notes.Add("种子不足 30 个，结果只作初筛。");
        if (rows.Single(r => r.Key == "probe").Captures == 0)
            notes.Add(scored.Any(r=>r.Captures>0) ? "主档已有收取，探针未收取。探针未启用真人路线引导。" :
                "全部主档与探针均未收取。需检查机关和路线，不能据此判定无解。");
        if (scored.Zip(scored.Skip(1)).Any(pair => pair.First.RatePct-pair.Second.RatePct >= 15))
            notes.Add("相邻档收取率倒挂至少 15 个百分点，建议检查路线偏好和抽样误差。");
        if (core.Any(t => t.Result == Outcome.Timeout)) notes.Add("出现普通符超时，建议核对对位、输出和机关完成度。");
        if (metrics.DelayLoss >= 15) notes.Add("熟练档增加 8 帧延迟后收取率明显下降，建议检查预警长度。");
        if (metrics.HorizonLoss >= 15) notes.Add("缩短预判后收取率明显下降，建议检查提前选路的提示。");
        if (card.Info.StageNum >= 5) notes.Add("特殊机关采用简化策略，视觉提示与玩家解谜能力未完整建模。");
        return new(card.Id,card.Info.StageNum,card.Info.BossName,card.Info.CardName,card.Info.Last,card.Survival,
            score,grade,rows,risk,peak,metrics,notes.ToArray(),trials)
        { Axes=axes, TrainingRuns=fit?.Runs??0,StyleId=fit==null?null:Difficulty.Signature(fit),
          Observed=observed,Excluded=excluded };
    }
}
