using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Session;

namespace SpellEvaluator;

internal sealed class Options
{
    public const string Help = """
    符卡难度评估  ·  在项目根目录运行 dotnet run -c Release --project tools/SpellEvaluator --
      --interactive                           交互选择符卡、测试规模和机体，完成后打开报告
      --calibrate                             读取本地练习记录，逐张留出复测操作习惯
      --list                                  列出练习目录，可用 --stage / --boss 过滤
      --stage 3 --card 2                      第三面关底第 2 张，卡号从 1 开始
      --stage 1 --mid --card 1                第一面道中第 1 张
      --boss Barry --card 4                   按 Boss 选择，多 Boss 面建议用 ID
      --id 1-02-01,3-06-02                    指定一个或多个目录 ID
      --stage 3 | --all                       全面或全部符卡
      --runs 20 --seed 20261107 --repeats 1    每档种子数、起始种子、每种子的输入重复数
      --character mage                        mage / archer / tank / frozen_blaze
      --art 5th                               5th / another / new，默认读取 config.json
      --core-mask                             使用 Core 几何判定，跳过 Godot 贴图读取
      --diagnose                              追加延迟、短预判两档对照
      --jobs 8 --max-frames 7200               并发数、仿真上限，截断的主档不评分
      --out <目录> --no-replay                 指定输出目录、关闭示例回放
    """;

    public bool List, All, Mid, Diagnose, NoReplay, CoreMask, Calibrate;
    public int? Stage, Index;
    public int Runs = 20, Repeats = 1, Seed = 20261107, Limit = 7200, Jobs = Math.Min(8,Environment.ProcessorCount);
    public string? Id, Boss, Output;
    public string Character = "mage", Art = ConfigStore.Load(Path.Combine(Assets.Root(),"config.json"),out _).BossArt;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        var keys = new HashSet<string>();
        for (int i = 0; i < args.Length; i++)
        {
            string key = args[i];
            string Value() => ++i < args.Length && !args[i].StartsWith("--") && args[i].Trim().Length > 0
                ? args[i] : throw new ArgumentException($"缺少 {key} 的参数");
            int Number(int min,int max) => int.TryParse(Value(),out int v) && v >= min && v <= max
                ? v : throw new ArgumentException($"{key} 需要 {min}–{max} 的整数");
            if (!keys.Add(key)) throw new ArgumentException($"重复选项 {key}");
            switch (key)
            {
                case "--list": o.List = true; break;
                case "--calibrate": o.Calibrate = true; break;
                case "--all": o.All = true; break;
                case "--mid": o.Mid = true; break;
                case "--diagnose": o.Diagnose = true; break;
                case "--no-replay": o.NoReplay = true; break;
                case "--core-mask": o.CoreMask = true; break;
                case "--id": o.Id = Value(); break;
                case "--stage": o.Stage = Number(1,7); break;
                case "--card": o.Index = Number(1,100); break;
                case "--boss": o.Boss = Value(); break;
                case "--runs": o.Runs = Number(1,10000); break;
                case "--repeats": o.Repeats = Number(1,100); break;
                case "--seed": o.Seed = Number(0,int.MaxValue); break;
                case "--max-frames": o.Limit = Number(1,100000); break;
                case "--jobs": o.Jobs = Number(1,64); break;
                case "--character": o.Character = Value(); break;
                case "--art": o.Art = Value(); break;
                case "--out": o.Output = Value(); break;
                default: throw new ArgumentException("未知选项 " + key);
            }
        }
        if (!PlayerCharacters.Keys.Contains(o.Character) || !GameConfig.BossArtSets.Contains(o.Art))
            throw new ArgumentException("机体或立绘套装无效");
        if ((long)o.Seed+o.Runs-1 > int.MaxValue) throw new ArgumentException("种子越界");
        if (o.Runs*o.Repeats > 50000) throw new ArgumentException("每档最多 50000 次");
        return o;
    }

    public Card[] Select()
    {
        var cards = Card.All().ToArray();
        bool filter = Stage != null || Index != null || Mid || Boss != null;
        if ((All && (filter || Id != null)) || (Id != null && filter))
            throw new ArgumentException("--all、--id、关卡筛选不能混用");
        if (Id != null)
        {
            var ids = Id.Split(',',StringSplitOptions.TrimEntries).Distinct().ToArray();
            return ids.Select(id => cards.SingleOrDefault(c => c.Id == id) ??
                throw new ArgumentException("未知 ID " + id)).ToArray();
        }
        if (!List && !All && Stage == null && Boss == null)
            throw new ArgumentException("请用 --id、--stage、--boss 或 --all 指定符卡");
        var selected = cards.Where(c => (Stage == null || Stage == c.Info.StageNum) &&
            (Boss == null || c.Info.BossName.Equals(Boss,StringComparison.OrdinalIgnoreCase)) &&
            (!Mid || c.Info.MidBoss) && (Index == null || (c.Info.CardIndex+1 == Index &&
            (Mid || Boss != null || !c.Info.MidBoss)))).ToArray();
        if (selected.Length == 0) throw new ArgumentException("未找到对应符卡，请用 --list 查看");
        if (Index != null && selected.Length > 1)
            throw new ArgumentException("该卡号匹配多个 Boss，请指定 --boss 或 --id");
        return selected;
    }
}

internal static class Program
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args.Contains("--help")) { Console.WriteLine(Options.Help); return 0; }
        try
        {
            bool interactive = args is ["--interactive"];
            var o = Options.Parse(interactive ? Interactive.Choose() : args);
            if (o.Calibrate) return Calibration.Run(o, Json, interactive);
            var cards = o.Select();
            if (o.List)
            {
                foreach (var c in cards) Console.WriteLine($"{c.Id}  {c.Info.BossName}  {c.Info.CardLabel}  {(c.Survival ? "存活/机关" : "击破")}");
                return 0;
            }
            string output = Path.GetFullPath(o.Output ?? Path.Combine(Assets.Root(),"previews","checks","spells",
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
            Directory.CreateDirectory(output);
            var common = Profile.Benchmark(o.Diagnose);
            var board = Profile.Benchmark(o.Diagnose,true);
            Profile[] ForCard(Card card) => card.BoardSurvival ? board : common;
            var batch = new Batch("2.3",o.Character,o.CoreMask ? "core" : o.Art,o.Seed,o.Runs,o.Repeats,o.Limit,
                cards.Any(c=>c.BoardSurvival) ? board : common,[]);
            var watch = Stopwatch.StartNew();
            int total = cards.Sum(c=>ForCard(c).Length*o.Runs*o.Repeats);
            Console.WriteLine($"{cards.Length} 张，共 {total} 局   {o.Character} / {batch.Art}   输出 {output}");
            var pool = Calibration.Load(o,Json,cards);
            Console.WriteLine($"通过练习复现 {pool.Routes.Count} 局，评估每张卡时排除该卡记录。");
            foreach (var c in cards)
            {
                var profiles = ForCard(c);
                int count = profiles.Length*o.Runs*o.Repeats;
                var trials = new Trial[count];
                var fit = MovementFit.Train(pool.Routes,c.Id) ?? Difficulty.Reference;
                var human = pool.Routes.Where(r=>r.Id==c.Id).ToArray();
                var observed = human.Length==0 ? null : new PlayerSample(human.Length,
                    human.Count(r=>r.Result=="Capture"),human.Count(r=>r.StrictReplay));
                int progress = 0;
                Console.WriteLine($"[{batch.Cards.Count+1}/{cards.Length}] {c.Info.BossName}  {c.Info.CardName}");
                Parallel.For(0,count,new ParallelOptions { MaxDegreeOfParallelism=o.Jobs }, i =>
                {
                    var model = profiles[i%profiles.Length];
                    int index = i/profiles.Length;
                    trials[i] = Difficulty.Run(c,model,o,fit,o.Seed+index/o.Repeats,index%o.Repeats);
                    int n = Interlocked.Increment(ref progress);
                    if (count >= 100 && n%(count/5) == 0) Console.WriteLine($"  {n}/{count}");
                });
                var report = Analysis.Build(c,profiles,trials,fit,observed,pool.Excluded.GetValueOrDefault(c.Id));
                if (!o.NoReplay)
                {
                    var sample = trials.Where(t => profiles.Any(p => p.Key == t.Profile && p.Weight > 0))
                        .OrderByDescending(t => t.Result == Outcome.Hit)
                        .ThenByDescending(t => (t.Frame-1)/60 == report.Peak?.Second)
                        .ThenByDescending(t => t.Profile == "skilled").First();
                    var tape = new List<Snapshot>();
                    var check = Simulation.Run(c,profiles.Single(p => p.Key == sample.Profile),o.Character,
                        sample.Seed,sample.Repeat,o.Limit,tape,Math.Max(1,sample.Frame-239),fit);
                    if (check != (sample with {Timing=null})) throw new InvalidOperationException($"复现校验失败 {c.Id} {sample.Seed} {sample.Profile}");
                    report = report with { Replay = new(sample,tape) };
                }
                batch.Cards.Add(report);
                Console.WriteLine($"  {report.Score?.ToString("F2") ?? "—"}  {report.Grade}   " +
                    string.Join("  ",report.Rates.Select(r => $"{r.Key} {r.Captures}/{r.Total}")) +
                    $"   累计 {watch.Elapsed.TotalSeconds:F1} s");
                File.WriteAllText(Path.Combine(output,c.Id+".json"),JsonSerializer.Serialize(report,Json));
            }
            Save(batch,output);
            string html = Path.Combine(output,"index.html");
            Console.WriteLine(html);
            if (interactive && !Console.IsInputRedirected) Process.Start(new ProcessStartInfo(html) { UseShellExecute = true });
            return batch.Cards.Any(c => c.Score == null) ? 2 : 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetBaseException().Message);
            return 1;
        }
    }

    static void Save(Batch batch,string output)
    {
        string data = JsonSerializer.Serialize(batch,Json);
        File.WriteAllText(Path.Combine(output,"report.json"),data);
        File.WriteAllText(Path.Combine(output,"index.html"),Assets.Resource("Report.html").Replace("/*DATA*/",data));
        using var csv = new StreamWriter(Path.Combine(output,"trials.csv"),false,new UTF8Encoding(true));
        using var summary = new StreamWriter(Path.Combine(output,"difficulty.csv"),false,new UTF8Encoding(true));
        summary.WriteLine("id,boss,card,score,low,high,seeds,trainingRuns,styleId,playerCaptures,playerAttempts,strictReplays,skilledPct,evasionPct,precisionPct,timedRoutes,planningPP,outputPct,clearSeconds,closeSeconds,earlyHitPct,hitSeconds,hitCount,notes");
        csv.WriteLine("id,boss,card,score,character,art,profile,seed,repeat,startX,startY,result,frame,spellFrame,x,y,cause,turns,focusSwitches,samples,close,nearGap,activeFrames,activeSamples,activeClose,vulnerableFrames,dryFrames,shiftStart,early2,late2");
        static string Cell(string s) => "\"" + s.Replace("\"","\"\"") + "\"";
        foreach (var c in batch.Cards)
        {
            var a=c.Axes!;
            double? skilled=c.Rates.Single(r=>r.Key=="skilled").RatePct;
            summary.WriteLine($"{c.Id},{Cell(c.Boss)},{Cell(c.Name)},{c.Score},{a.Low},{a.High},{a.Seeds},{c.TrainingRuns},{c.StyleId},{c.Observed?.Captures},{c.Observed?.Attempts},{c.Observed?.StrictReplays},{skilled:F2},{a.Evasion},{a.Precision},{a.TimedRoutes},{a.Planning},{a.Output},{a.ClearSeconds},{a.PressureSeconds},{a.EarlyHitPct},{a.HitSeconds},{a.HitCount},{Cell(string.Join(" ",c.Notes))}");
            foreach (var t in c.Trials)
            {
                var f=t.Combat;
                csv.WriteLine($"{c.Id},{Cell(c.Boss)},{Cell(c.Name)},{c.Score},{batch.Character},{batch.Art},{t.Profile},{t.Seed},{t.Repeat},{t.StartX},{t.StartY},{t.Result},{t.Frame},{t.SpellFrame},{t.X:F2},{t.Y:F2},{t.Cause},{t.Turns},{t.FocusSwitches},{t.Samples},{t.Close},{t.NearGap:F2},{f.Active},{f.Samples},{f.Close},{f.Vulnerable},{f.Dry},{t.Timing?.Start},{t.Timing?.Early},{t.Timing?.Late}");
            }
        }
    }
}
