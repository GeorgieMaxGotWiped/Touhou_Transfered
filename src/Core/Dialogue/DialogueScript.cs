using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Session;

namespace TouhouTransfered.Core.Dialogue;

/// <summary>一条台词：说话人名字 + 正文（源版 `(speaker, text)` 元组）。</summary>
public sealed class DialogueLine
{
    public DialogueLine(string speaker, string text, DialogueExpression? expression = null)
    {
        Speaker = speaker;
        Text = text;
        Expression = expression;
    }

    public string Speaker { get; }
    public string Text { get; }
    public DialogueExpression? Expression { get; }

    /// <summary>
    /// 对话框里显示的名字：只保留英文名，去掉中文前缀（「魔法使 Mage」→「Mage」）。
    /// 对齐源版 `_CJK_LEAD` 正则：开头的汉字 / 全角标点 / 全角空格一律剥掉。
    /// </summary>
    public string DisplayName => StripCjkPrefix(Speaker);

    public static string StripCjkPrefix(string name)
    {
        int i = 0;
        while (i < name.Length)
        {
            char c = name[i];
            bool cjk = (c >= '\u4e00' && c <= '\u9fff')
                       || (c >= '\uff00' && c <= '\uffef')
                       || (c >= '\u3000' && c <= '\u303f')
                       || c == ' ';
            if (!cjk)
                break;
            i++;
        }

        return i >= name.Length ? name : name[i..];
    }
}

/// <summary>
/// 一段对话：台词 + 立绘配置 + 涉及到的 Boss 头衔卡。
///
/// 对齐源版 `DialogueBox(game, lines, portraits, portrait_sides, ...)`：
/// 立绘按「角色名 → 贴图路径」登记，站位显式指定（自机在左、其余默认在右）。
/// </summary>
public sealed class DialogueScript
{
    public string Event = string.Empty;
    public List<DialogueLine> Lines { get; } = new();

    /// <summary>角色名 → 立绘贴图（相对 assets 的路径）。</summary>
    public Dictionary<string, string> Portraits { get; } = new();

    /// <summary>角色名 → 站位：left / right（未登记时按「自机在左、其余在右」）。</summary>
    public Dictionary<string, string> Sides { get; } = new();

    /// <summary>本段对话涉及的 Boss 英文名（用于右上角头衔卡）；null = 不显示。</summary>
    public string? BossCard;

    public string? BossTitle;

    public string? DefeatedSpeaker { get; init; }

    public bool IsEmpty => Lines.Count == 0;

    public DialogueExpression ExpressionAt(string speaker, int page)
    {
        DialogueExpression initial = speaker == DefeatedSpeaker ? DialogueExpression.Defeated : DialogueExpression.Normal;
        for (int index = Math.Min(page, Lines.Count - 1); index >= 0; index--)
        {
            DialogueLine line = Lines[index];
            if (line.Speaker == speaker)
                return line.Expression ?? initial;
        }
        return initial;
    }
}

/// <summary>Boss 头衔（源版 settings.BOSS_TITLES），对话右上角的头衔卡用。</summary>
public static class BossTitles
{
    private static readonly Dictionary<string, string> Table = new()
    {
        ["Arachne"] = "巢穴中的妖怪蜘蛛",
        ["Ender Dragon"] = "栖息于末地的龙",
        ["Bonzo"] = "地下城小丑",
        ["Sadan"] = "守卫墓穴的巨人王",
        ["The Watcher"] = "注视深渊之人",
        ["Maxor"] = "爆炸凋零",
        ["Necron"] = "王座之前的死灵",
        ["Kaeman"] = "追逐死亡尽头的大魔法使",
        ["Wizardman"] = "自称多元宇宙的救世主",
        ["Barry"] = "落选之后仍在竞选的前市长",
    };

    public static string? TitleOf(string name) =>
        Table.TryGetValue(name, out string? title) ? title : null;

    /// <summary>从一段台词里找出头衔表登记的 Boss（源版 _find_boss_card）。</summary>
    public static string? FindIn(IEnumerable<DialogueLine> lines)
    {
        foreach (DialogueLine line in lines)
        {
            string display = line.DisplayName;
            if (Table.ContainsKey(display))
                return display;
        }

        return null;
    }
}

/// <summary>对话目录：按「自机 × 事件」取一段对话，并把 `P` 标记解析成自机名。</summary>
public static class DialogueCatalog
{
    /// <summary>
    /// 取一段对话。characterKey 是自机键（mage / archer / tank / frozen_blaze），
    /// eventName 形如 `stage2_boss_pre` / `stage1_mid_post`。
    ///
    /// 台词表来自 `tools/export_dialogues.py` 导出的 <see cref="RouteDialogues"/>（四条路线全量），
    /// 说话人别名按源版 `route_dialogue_lines` 解析：P → 自机、WC → The Watcher、
    /// EP → End Stone Protector、ED → Ender Dragon；`？？` 按事件补全。
    /// </summary>
    public static DialogueScript? Get(string characterKey, string eventName, string? bossName = null,
                                      string artSet = GameConfig.BossArtDefault, string? defeatedSpeaker = null)
    {
        string route = PlayerCharacters.Normalize(characterKey);
        if (!RouteDialogues.Table.TryGetValue(route, out var events))
            return null;
        if (!events.TryGetValue(eventName, out (string Speaker, string Text)[]? raw) || raw.Length == 0)
            return null;

        PlayerCharacterInfo character = PlayerCharacters.Get(route);
        var script = new DialogueScript { Event = eventName, DefeatedSpeaker = defeatedSpeaker };
        script.Portraits[character.Label] = character.GetPortraitPath(artSet);
        script.Sides[character.Label] = "left";

        string unknownSpeaker = eventName switch
        {
            "stage5_storm_pre" => "Storm",
            "stage5_goldor_pre" => "Goldor",
            _ => "？？",
        };

        foreach ((string speaker, string text) in raw)
        {
            string name = speaker.TrimStart('◇').Trim() switch
            {
                "P" => character.Label,
                "WC" => "The Watcher",
                "EP" => "End Stone Protector",
                "ED" => "Ender Dragon",
                "？？" => unknownSpeaker,
                var other => other,
            };
            if (name != character.Label && !script.Portraits.ContainsKey(name))
            {
                string? path = PortraitOf(name);
                if (path != null)
                    script.Portraits[name] = path;
            }
            DialogueExpression? expression = name != character.Label && script.Portraits.ContainsKey(name)
                ? DialogueExpressions.ForLine(name, text) : null;
            script.Lines.Add(new DialogueLine(name, text, expression));
        }

        script.BossCard = BossTitles.FindIn(script.Lines);
        if (script.BossCard != null)
            script.BossTitle = BossTitles.TitleOf(script.BossCard);

        // 源版对话不论谁说话，都把「自机 + 当前 Boss」两张立绘一起摆出来；
        // 战后对话常常只有自机一句台词（连头衔卡都没有），Boss 立绘仍要在场
        string? bossCardName = script.BossCard ?? bossName;
        if (!eventName.StartsWith("stage5_", StringComparison.Ordinal)
            && bossCardName != null && !script.Portraits.ContainsKey(bossCardName))
        {
            string? bossPath = PortraitOf(bossCardName);
            if (bossPath != null)
                script.Portraits[bossCardName] = bossPath;
        }

        return script;
    }

    /// <summary>说话人 → 立绘（源版 dialogue_portraits 只登记了自机与当前 Boss）。</summary>
    private static string? PortraitOf(string speaker) => speaker switch
    {
        "Arachne" => "sprites/bosses/new/Arachne.png",
        "Ender Dragon" => "sprites/bosses/new/Ender_Dragon.png",
        "End Stone Protector" => "sprites/bosses/new/End_Stone_Protector.png",
        "The Watcher" => "sprites/bosses/new/The_Watcher.png",
        "The Professor" => "sprites/bosses/new/The_Professor.png",
        "Bonzo" => "sprites/bosses/new/Bonzo.png",
        "Scarf" => "sprites/bosses/new/Scarf.png",
        "Sadan" => "sprites/bosses/new/Sadan.png",
        "Thorn" => "sprites/bosses/new/Thorn.png",
        "Livid" => "sprites/bosses/new/Livid.png",
        "Maxor" => "sprites/bosses/new/Maxor.png",
        "Storm" => "sprites/bosses/new/Storm.png",
        "Goldor" => "sprites/bosses/new/Goldor.png",
        "Necron" => "sprites/bosses/new/Necron.png",
        "Kaeman" => "sprites/bosses/new/Wither_King.png",
        "Wizardman" => "sprites/bosses/new/Wizardman.png",
        "Barry" => "sprites/bosses/new/barry.png",
        _ => null,
    };
}
