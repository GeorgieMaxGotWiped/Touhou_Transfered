using System;

namespace TouhouTransfered.Core.Session;

/// <summary>一档难度（源版 src/ui/difficulty.py 的 DIFFICULTIES 表）。</summary>
public sealed class DifficultyInfo
{
    public string Key = "EASY";
    public string Label = "Easy";
    public bool Available = true;
}

/// <summary>难度表；当前只有 Easy 开放，其余显示为锁定（与源版一致）。</summary>
public static class Difficulties
{
    public static readonly DifficultyInfo[] All =
    {
        new() { Key = "EASY", Label = "Easy", Available = true },
        new() { Key = "NORMAL", Label = "Normal", Available = false },
        new() { Key = "HARD", Label = "Hard", Available = false },
        new() { Key = "LUNATIC", Label = "Lunatic", Available = false },
    };

    public const string DefaultKey = "EASY";

    public static DifficultyInfo Get(string? key)
    {
        foreach (DifficultyInfo info in All)
        {
            if (string.Equals(info.Key, key, StringComparison.OrdinalIgnoreCase))
                return info;
        }

        return All[0];
    }

    /// <summary>可落光标的难度下标（源版 _available_indexes）。</summary>
    public static int[] AvailableIndexes()
    {
        int count = 0;
        foreach (DifficultyInfo info in All)
        {
            if (info.Available)
                count++;
        }

        var result = new int[count];
        int k = 0;
        for (int i = 0; i < All.Length; i++)
        {
            if (All[i].Available)
                result[k++] = i;
        }

        return result;
    }
}

/// <summary>
/// 一局的运行时数据，对应源版的 game.global_data：
///   score / lives / bombs / power / graze / difficulty / player_character。
///
/// 出征（选人 → 难度 → 战斗）写这里，关卡内读它；中途退出回主菜单就丢掉。
/// 源版的装备与仓库属于 M3，这里只留数值槽位。
/// </summary>
public sealed class RunState
{
    /// <summary>
    /// 满火力（Ex 面与调试用）。正式出征从 <see cref="StartPower"/> (1.00) 起步。
    /// </summary>
    public const int FullPower = 400;

    /// <summary>正式出征起步火力（1.00）。</summary>
    public const int StartPower = 100;

    /// <summary>Miss 扣除火力（0.80），最低保底 <see cref="MissPowerFloor"/>。</summary>
    public const int MissPowerPenalty = 80;

    /// <summary>Miss 扣火下限（1.00）。</summary>
    public const int MissPowerFloor = 100;

    public PlayerCharacterInfo Character { get; private set; } = PlayerCharacters.Get(null);
    public DifficultyInfo Difficulty { get; private set; } = Difficulties.Get(null);

    internal void SwitchCharacter(string key) => Character = PlayerCharacters.Get(key);

    /// <summary>Extra 面：不经仓库出征（源版 CharacterSelectState(extra=True)）。</summary>
    public bool Extra { get; private set; }

    public int Lives { get; set; }
    public int Bombs { get; set; }
    public int Power { get; set; }
    public int Graze { get; set; }
    public long Score { get; set; }

    /// <summary>本局携带的物品（源版 global_data 的 inventory / equipment / coins）。</summary>
    public TouhouTransfered.Core.Items.ItemInventory? Inventory { get; private set; }

    /// <summary>由携带物品聚合出的被动效果（源版 item_effects.aggregate_effects）。</summary>
    public TouhouTransfered.Core.Items.ItemEffects? Effects { get; private set; }

    /// <summary>出征时装入本局背包，并按第 1 面聚合效果（Ancient 前缀吃面数）。</summary>
    public void SetInventory(TouhouTransfered.Core.Items.ItemInventory inventory, int stageNum = 1)
    {
        Inventory = inventory;
        Effects = TouhouTransfered.Core.Items.ItemEffects.Aggregate(inventory, stageNum);
    }

    private RunState() { }

    /// <summary>
    /// 出发：读机体与难度，把残机 / 符卡 / 火力置成开局值。
    /// `power` 为空时：正式出征从 1.00（100）起步、Ex 面满火力（400）。
    /// </summary>
    public static RunState Create(string? characterKey, string? difficultyKey, bool extra = false,
                                  int? power = null)
    {
        var run = new RunState
        {
            Character = PlayerCharacters.Get(characterKey),
            Difficulty = Difficulties.Get(difficultyKey),
            Extra = extra,
        };
        run.Lives = run.Character.StartLives;
        run.Bombs = run.Character.StartBombs;
        run.Power = power ?? (extra ? FullPower : StartPower);
        run.Graze = 0;
        run.Score = 0;
        return run;
    }

    /// <summary>Miss 之后：残机 -1，符卡复位到机体开局数，火力扣除 0.80（保底 1.00）。</summary>
    public void OnMiss()
    {
        Lives--;
        Bombs = Character.StartBombs;
        if (Power > MissPowerFloor)
            Power = Math.Max(MissPowerFloor, Power - MissPowerPenalty);
    }

    /// <summary>
    /// 是否还能继续（还有残机）。
    /// 源版 menu.py:3214 是 `lives -= 1; if lives <= 0: game_over` —— 即残机归零当帧就结束，
    /// 没有「0 残机还能再打一次」的宽限。早先这里写 `Lives >= 0`，等于白送一条命。
    /// </summary>
    public bool CanContinue => Lives > 0;
}
