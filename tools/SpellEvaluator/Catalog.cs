using System.Diagnostics;
using System.Text.Json;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;

namespace SpellEvaluator;

internal sealed record Card(string Id, PracticeInfo Info, StageTimeline Timeline, bool Survival)
{
    internal readonly Dictionary<int, BossPixelMask> Masks = new();
    // This pattern has a damageable HP bar, but a script holds the last part
    // until the board finishes and then clears it, even with no shots fired.
    public bool BoardSurvival { get; init; }

    public static IEnumerable<Card> All()
    {
        var entries = PracticeCatalog.Entries;
        for (int e = 0; e < entries.Count; e++)
        for (int i = 0; i < entries[e].Cards.Count; i++)
        {
            var info = PracticeCatalog.MakeInfo(entries[e], i, e);
            StageTimeline timeline = info.StageNum switch
            {
                1 => StageCatalog.Stage1(), 2 => StageCatalog2.Stage2(), 3 => StageCatalog3.Stage3(),
                4 => StageCatalog4.Stage4(), 5 => StageCatalog5.Stage5(), 6 => StageCatalog6.Stage6(),
                StageCatalogEx.Number => StageCatalogEx.Extra(), _ => throw new NotSupportedException()
            };
            StageCatalog.ConfigurePractice(timeline, info);
            var spell = timeline.CreateBoss!().CurrentSpell;
            if (spell == null || spell.Name != info.CardName)
                throw new InvalidDataException($"练习目录不匹配 {info.BossName} {info.CardName}");
            bool board = spell.Pattern == ExtraSpells.QuadLink;
            yield return new Card($"{info.StageNum}-{e+1:D2}-{i+1:D2}", info, timeline, spell.TimeSpell || board)
                { BoardSurvival=board };
        }
    }

    public void SetMask(BossEntity boss)
    {
        if (Masks.Count == 0) return;
        int key = boss switch
        {
            { Stage4Pattern.Giants.Roster.Length: 0 } => 1,
            { Stage5Pattern: Stage5Spells.LividState or Stage5Spells.TerminalState } => 2,
            { ExtraPattern: ExtraSpells.QuadState } => 3,
            _ => 0
        };
        boss.Mask = Masks[key];
    }
}

internal static class Assets
{
    public static string Resource(string name)
    {
        using var stream = typeof(Assets).Assembly.GetManifestResourceStream("SpellEvaluator." + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Root()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "TouhouTransfered.csproj"))) return d.FullName;
        return Environment.CurrentDirectory;
    }

    // A single isolated, renderless import per batch. Never starts the game or reads its saves.
    public static void LoadMasks(Card[] cards, string art)
    {
        string root = Root();
        string pathFile = Path.Combine(root, "godot_path.txt");
        string exe = Environment.GetEnvironmentVariable("TOUHOU_GODOT")
            ?? Environment.GetEnvironmentVariable("GODOT_PATH")
            ?? (File.Exists(pathFile) ? File.ReadAllText(pathFile).Trim() : "godot");
        string temp = Directory.CreateTempSubdirectory("stg-masks-").FullName;
        try
        {
            string Asset(string path) => Path.Combine(root, "assets", path);
            var jobs = new Dictionary<(string Path, int Height), List<(Card Card, int Key)>>();
            foreach (var card in cards)
            {
                string path = BossPixelMask.ResolvePath(card.Timeline.BossSprite, art, p => File.Exists(Asset(p)));
                double height = card.Timeline.BossSpriteHeight;
                void Add(int key, string sprite, double h)
                {
                    var id = (Asset(sprite), (int)Math.Round(h));
                    if (!jobs.TryGetValue(id, out var items)) jobs[id] = items = [];
                    items.Add((card,key));
                }
                Add(0, path, height);
                if (card.Info.StageNum == 4 && !card.Info.MidBoss)
                    Add(1, Stage4Spells.GiantOneSprite, Stage4Spells.GiantOneHeight);
                if (card.Info.BossName is "Livid" or "Goldor")
                    Add(2, path, card.Info.BossName == "Livid" ? 58 : 64);
                if (card.Info.StageNum == StageCatalogEx.Number)
                    Add(3, path, Math.Max(64, Math.Truncate(height * .72)));
            }
            string script = Path.Combine(temp, "Masks.gd"), manifest = Path.Combine(temp, "jobs.json");
            File.WriteAllText(script, Resource("Masks.gd"));
            File.WriteAllText(Path.Combine(temp,"project.godot"), "config_version=5\n");
            var batch = jobs.Keys.Select((j,i) => new { path = j.Path, height = j.Height, output = Path.Combine(temp,$"{i}.bin") }).ToArray();
            File.WriteAllText(manifest, JsonSerializer.Serialize(batch));
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = temp,
                ArgumentList = { "--headless", "--quiet", "--path", temp, "--script", script, "--", manifest }
            };
            using var process = Process.Start(start)!;
            if (!process.WaitForExit(60000))
            {
                process.Kill(true);
                process.WaitForExit();
                throw new TimeoutException("Godot 读取判定贴图超时");
            }
            if (process.ExitCode != 0) throw new IOException("Godot 未能读取 Boss 贴图");
            foreach (var job in batch)
            {
                using var reader = new BinaryReader(File.OpenRead(job.output));
                int w = reader.ReadInt32(), h = reader.ReadInt32();
                var bits = reader.ReadBytes(w*h).Select(v => v != 0).ToArray();
                if (bits.Length != w*h || !bits.Contains(true)) throw new IOException("无效蒙板 " + job.path);
                var mask = new BossPixelMask(w,h,bits);
                foreach (var (card,key) in jobs[(job.path,job.height)]) card.Masks.Add(key,mask);
            }
        }
        finally { Directory.Delete(temp, true); }
    }
}
