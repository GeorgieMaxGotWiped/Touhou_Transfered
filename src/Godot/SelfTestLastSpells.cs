using System.Linq;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Game.Battle;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestLastSpellRules(GameRoot root)
    {
        PracticeEntry[] challenges = PracticeCatalog.Entries
            .Where(entry => entry.Cards.Any(card => card.Last)).ToArray();
        Check("四张移植 Last Spell 与 Barry 终符的正式关和练习入口完整",
            challenges.Select(entry => entry.StageNum).SequenceEqual(new[] { 2, 3, 4, 6, StageCatalogEx.Number }));

        foreach (PracticeEntry entry in challenges)
        {
            int cardIndex = entry.Cards.FindIndex(card => card.Last);
            PracticeInfo info = PracticeCatalog.MakeInfo(entry, cardIndex);
            var run = RunState.Create("mage", Difficulties.DefaultKey);
            var stage = new StageState(root, run, StagePlan.BossOnly(entry.StageNum));
            root.Machine.Push(stage);
            try
            {
                StepBattle(root, stage);
                SkipBattleDialogue(root, stage);
                BossEntity boss = stage.Boss!;
                boss.Entering = false;
                boss.ArmCombat(0);
                boss.CurrentSpellIndex = boss.SpellCards.Count;
                boss.StartSpell(boss.LastSpell!);

                int lives = run.Lives;
                int bombs = run.Bombs;
                StepBattle(root, stage, Key.X);
                bool blocked = stage.ShowLastSpellBombWarning && run.Bombs == bombs &&
                    !stage.Player.SpellInvincible && boss.IsLastSpellActive();
                HitPlayer(root, stage);
                bool ended = !boss.Alive && boss.Phase == BossPhase.Defeated &&
                    stage.Player.Invincible > 0 && run.Lives == lives && run.Bombs == bombs;
                StepBattle(root, stage);
                SkipBattleDialogue(root, stage);
                Check($"{info.CardName} 正式关按 X 无消耗，触弹结符并保留残机和 Bomb",
                    blocked && ended && stage.Cleared && run.Score == 0,
                    $"禁用={blocked} 结符={ended} 通关={stage.Cleared}");
            }
            finally
            {
                root.Machine.Pop();
            }

            run = RunState.Create("mage", Difficulties.DefaultKey);
            stage = new StageState(root, run, practice: info);
            root.Machine.Push(stage);
            try
            {
                StepBattle(root, stage);
                BossEntity boss = stage.Boss!;
                int lives = run.Lives;
                int bombs = run.Bombs;
                StepBattle(root, stage, Key.X);
                bool blocked = stage.ShowLastSpellBombWarning && run.Bombs == bombs &&
                    !stage.Player.SpellInvincible && boss.IsLastSpellActive();
                HitPlayer(root, stage);
                Check($"{info.CardName} 练习按 X 无消耗，触弹重载当前符卡",
                    blocked && boss.Alive && !stage.PracticeDone && run.Lives == lives && run.Bombs == bombs &&
                    root.Machine.Current is StageLoadingState);
            }
            finally
            {
                root.Machine.Pop();
            }
        }

        foreach (string name in new[] { "Necron", "Barry" })
        {
            PracticeEntry entry = PracticeCatalog.Entries.Single(item => item.BossName == name);
            PracticeInfo info = PracticeCatalog.MakeInfo(entry, entry.Cards.FindLastIndex(card => !card.Last));
            var run = RunState.Create("mage", Difficulties.DefaultKey, extra: entry.StageNum == StageCatalogEx.Number);
            var stage = new StageState(root, run, practice: info);
            root.Machine.Push(stage);
            try
            {
                StepBattle(root, stage);
                int bombs = run.Bombs;
                StepBattle(root, stage, Key.X);
                Check($"{info.CardName} 可正常使用 Bomb",
                    !stage.ShowLastSpellBombWarning && stage.Player.SpellInvincible && run.Bombs == bombs - 1);
            }
            finally
            {
                root.Machine.Pop();
            }
        }
    }

    private static void StepBattle(GameRoot root, StageState stage, Key? key = null)
    {
        using var input = key is { } pressed ? new InputEventKey { Keycode = pressed, Pressed = true } : null;
        if (input != null)
            root.Input.HandleEvent(input);
        stage.Update(1.0 / 60);
        root.Input.EndFrame();
    }

    private static void HitPlayer(GameRoot root, StageState stage)
    {
        stage.Bullets.AddEnemyBullet(BulletEntity.CreateAngle(stage.Player.X, stage.Player.Y,
            0, 0, BulletKind.Circle, 4, BulletColor.White));
        StepBattle(root, stage);
    }

    private static void SkipBattleDialogue(GameRoot root, StageState stage)
    {
        if (!stage.DialogueActive)
            return;

        // 等对话按键缓冲结束，再走正式的跳过与衔接流程。
        for (int i = 0; i < 20; i++)
            StepBattle(root, stage);
        if (stage.DialogueActive)
            StepBattle(root, stage, Key.Escape);
    }
}
