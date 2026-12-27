using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Battle;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestPracticeRecording(GameRoot root)
    {
        var original = root.PracticeLog;
        var temp = Directory.CreateTempSubdirectory("spell-record-test-");
        var log = new PracticeRecorder(temp.FullName);
        root.PracticeLog = log;
        int index = PracticeCatalog.Entries.FindIndex(e => e.BossName == "Bonzo");
        StageState Start(int card)
        {
            var info = PracticeCatalog.MakeInfo(PracticeCatalog.Entries[index], card, index);
            var stage = new StageState(root, RunState.Create("mage", Difficulties.DefaultKey), practice: info);
            root.Machine.Push(stage);
            StepBattle(root, stage);
            return stage;
        }

        try
        {
            var disabled = Start(1);
            disabled.Boss!.EndSpell();
            StepBattle(root, disabled);
            root.Machine.Pop();
            Check("普通启动不记录练习", !temp.EnumerateFiles().Any());

            var menu = new PracticeSelectState(root);
            root.Machine.Push(menu);
            using var toggle = new InputEventKey { Keycode = Key.F6, Pressed = true };
            root.Input.HandleEvent(toggle);
            menu.Update(1d / 60);
            root.Input.EndFrame();
            root.Machine.Pop();
            Check("选择页 F6 启用本地记录", log.Enabled);

            var regular = Start(1);
            StepBattle(root, regular, Key.Escape);
            StepBattle(root, regular);
            StepBattle(root, regular, Key.Escape);
            HitPlayer(root, regular);
            for (int i = 0; i < 30 && root.Machine.Current == regular; ++i)
                StepBattle(root, regular);
            Check("中弹重试已保存练习", root.Machine.Current is StageLoadingState && log.Saved == 1);
            root.Machine.Pop();

            var clean = Start(2);
            clean.Boss!.EndSpell();
            StepBattle(root, clean);
            StepBattle(root, clean);
            root.Machine.Pop();

            var bomb = Start(3);
            StepBattle(root, bomb, Key.X);
            bomb.Boss!.EndSpell();
            StepBattle(root, bomb);
            root.Machine.Pop();

            var last = Start(4);
            StepBattle(root, last, Key.X);
            HitPlayer(root, last);
            root.Machine.Pop();

            var deathBomb = Start(1);
            HitPlayer(root, deathBomb);
            StepBattle(root, deathBomb, Key.X);
            deathBomb.Boss!.EndSpell();
            StepBattle(root, deathBomb);
            root.Machine.Pop();

            Start(3);
            root.Machine.Pop();

            var runs = temp.GetFiles("*.json")
                .Select(f => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(f.FullName))).ToArray();
            JsonElement Run(string id, bool usedBomb = false) => runs.Single(r =>
                r.GetProperty("id").GetString() == id && r.GetProperty("usedBomb").GetBoolean() == usedBomb);
            Check("自动重试、结算后退出和空局返回不重记", runs.Length == 5 && log.Saved == 5);
            var first = Run("3-06-02");
            Check("暂停和决死冻结不计帧，中弹位置与末帧一致",
                first.GetProperty("frames").GetArrayLength() == 2 &&
                first.GetProperty("hits")[0].GetProperty("frame").GetInt32() == 2 &&
                first.GetProperty("hits")[0].GetProperty("cause").GetString() == "Circle" &&
                first.GetProperty("hits")[0].GetProperty("x").GetDouble() ==
                first.GetProperty("frames")[1].GetProperty("x").GetDouble());
            Check("无伤、Bomb、决死与 Last Spell 分开记录",
                Run("3-06-03").GetProperty("result").GetString() == "Capture" &&
                Run("3-06-04", true).GetProperty("result").GetString() == "Bomb" &&
                Run("3-06-02", true).GetProperty("result").GetString() == "Hit" &&
                Run("3-06-05").GetProperty("result").GetString() == "Hit");
        }
        finally
        {
            root.PracticeLog = original;
            temp.Delete(true);
        }
    }
}
