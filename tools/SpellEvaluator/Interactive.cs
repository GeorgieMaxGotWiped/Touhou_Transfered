using TouhouTransfered.Core.Session;

namespace SpellEvaluator;

internal static class Interactive
{
    public static string[] Choose()
    {
        if (Directory.Exists(Path.Combine(Assets.Root(),"practice-records")))
        {
            Console.Write("  Enter 进入符卡评估，输入 P 读取本地练习并校准当前机体 > ");
            if (Console.ReadLine()?.Trim().Equals("p",StringComparison.OrdinalIgnoreCase) == true)
            {
                var config = TouhouTransfered.Core.Config.ConfigStore.Load(
                    Path.Combine(Assets.Root(),"config.json"),out _);
                return ["--calibrate","--runs","100","--character",config.PlayerCharacter];
            }
        }
        var cards = Card.All().ToArray();
        Console.WriteLine("\n  符卡难度评估　·　选择练习目录中的符卡\n");
        for (int i = 0; i < cards.Length; i++)
        {
            var c = cards[i];
            if (i == 0 || c.Info.StageNum != cards[i-1].Info.StageNum)
                Console.WriteLine($"\n  ─── {c.Info.StageLabel} ───");
            Console.WriteLine($"  {i+1,2}    {c.Info.BossName}  ·  {c.Info.CardLabel}");
        }
        Console.WriteLine("\n  可输入多个序号，用逗号分隔。输入 all 可批量评估，耗时较长。");
        string Read(string prompt)
        {
            Console.Write(prompt);
            return Console.ReadLine()?.Trim() ?? throw new OperationCanceledException("已退出");
        }
        var args = new List<string>();
        while (true)
        {
            string value = Read("  符卡序号 > ");
            if (value.Equals("all",StringComparison.OrdinalIgnoreCase)) { args.Add("--all"); break; }
            var indexes = value.Replace('，',',').Split(',').Select(x => int.TryParse(x,out int n) ? n-1 : -1).ToArray();
            if (indexes.All(n => n >= 0 && n < cards.Length))
            {
                args.AddRange(["--id",string.Join(",",indexes.Select(n => cards[n].Id))]);
                break;
            }
            Console.WriteLine($"  请输入 1 至 {cards.Length} 的序号。");
        }
        Console.WriteLine("  1  快速初筛    每档 12 局，含路线与按键对照\n  2  标准评估    每档 50 局，增加反应和预判对照\n  3  深度评估    每档 200 局，含对照和种子波动");
        string mode;
        while (true)
        {
            mode = Read("  评估模式 [2] > ");
            if (mode is "" or "1" or "2" or "3") break;
            Console.WriteLine("  请输入 1、2 或 3。");
        }
        args.AddRange(["--runs", mode switch { "1" => "12", "3" => "100", _ => "50" }]);
        if (mode != "1") args.Add("--diagnose");
        if (mode == "3") args.AddRange(["--repeats","2"]);
        for (int i = 0; i < PlayerCharacters.Keys.Length; i++)
            Console.WriteLine($"  {i+1}  {PlayerCharacters.Get(PlayerCharacters.Keys[i]).Label}");
        while (true)
        {
            string input = Read("  自机 [1] > ");
            if (input == "") break;
            if (int.TryParse(input,out int hero) && hero >= 1 && hero <= PlayerCharacters.Keys.Length)
            {
                args.AddRange(["--character",PlayerCharacters.Keys[hero-1]]);
                break;
            }
            Console.WriteLine($"  请输入 1 至 {PlayerCharacters.Keys.Length} 的序号。");
        }
        return args.ToArray();
    }
}
