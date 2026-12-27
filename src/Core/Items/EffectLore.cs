using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// 效果 → 中文说明行，逐条对齐源版 `item_system.py` 的 `_EFFECT_LORE` 表与
/// `build_lore(effects)`：
///   · 布尔项直接出整句（不带占位符）
///   · `fixed_bullet_add` 等数值项用 `str(float)` 风格格式化（5 → "5.0"）
///   · `hitbox_scale` 出「缩小 (1-v)×100%」、`*_drop_rate_mult` 出「(v-1)×100%」
/// </summary>
public static class EffectLore
{
    /// <summary>
    /// 源版 _EFFECT_LORE。数值占位 {0}；个别键的格式在 Build 里特判
    /// （与源版的 `fmt.format(...)` 分支一一对应）。
    /// </summary>
    private static readonly Dictionary<string, string> Map = new()
    {
        ["damage_pct"] = "伤害+{0}%",
        ["minion_damage_pct"] = "对小怪伤害+{0}%",
        ["bomb_damage_pct"] = "BOMB伤害+{0}%",
        ["coin_drop_pct"] = "Coin掉落+{0}%",
        ["drop_rate_mult"] = "所有掉落概率+{0}%（乘算）",
        ["epic_drop_rate_mult"] = "EPIC及以上物品获取概率+{0}%（乘算）",
        ["speed_pct"] = "移动速度{0}%",
        ["high_speed_pct"] = "高速状态移动速度+{0}%",
        ["graze_speed_pct"] = "有敌弹在擦弹范围内时移速+{0}%",
        ["hit_cancel_chance"] = "{0}%概率被弹时将其抵消",
        ["hitbox_scale"] = "判定点缩小{0}%",
        ["tracking_damage_pct"] = "追踪弹伤害+{0}%",
        ["non_tracking_damage_pct"] = "非追踪弹伤害+{0}%",
        ["tracking_high_speed_damage_pct"] = "高速状态追踪弹伤害+{0}%",
        ["fixed_double_damage_chance"] = "低速状态固定弹有{0}%概率造成双倍伤害",
        ["graze_slow_pct"] = "低速状态擦弹范围内敌弹速度-{0}%",
        ["fixed_bullet_add"] = "固定弹道{0}条",
        ["tracking_bullet_add"] = "追踪弹道+{0}条",
        ["start_bombs"] = "关卡开始时+1BOMB",
        ["start_lives"] = "关卡开始时+1残机",
        ["end_no_hit_lives"] = "关卡结束时未失去残机则+1残机",
        ["end_no_hit_bombs"] = "关卡结束时未失去残机则+1BOMB",
        ["end_lost_over1_bombs"] = "关卡结束时若失去残机>1则+1BOMB",
        ["kill50_bombs"] = "每消灭50只怪物获得1BOMB",
        ["kill50_lives"] = "每消灭50只怪物获得1残机",
        ["kill_small_coins"] = "击杀1个小怪获得80K Coin",
        ["kill_boss_coins"] = "击杀1个关底BOSS获得10M Coin",
        ["kill_midboss_coins"] = "击杀1个道中BOSS获得5M Coin",
        ["kill_small_damage_pct"] = "每击杀1个小怪本关伤害+0.3%",
        ["kill_boss_damage_pct"] = "每击杀1个BOSS本关伤害+3%",
        ["midboss_damage_pct"] = "对道中BOSS伤害+{0}%",
        ["wither_damage_pct"] = "对凋零伤害+{0}%",
        ["terminator"] = "高速状态散射夹角9°/条，低速状态1°/条",
        ["reforge_ancient_stage_pct"] = "伤害+X%（X=当前面数）",
        ["arack_pct"] = "失去1残机后的10秒内伤害+35%",
        ["spider_artifact"] = "失去1残机后的10秒内再次失去残机时，改为失去1B并放出决死Bomb",
        ["deathbomb_refund"] = "使用决死Bomb消耗2B时回复1B",
        ["first_hit_invincible"] = "每关首次被弹时，改为获得3秒无敌时间",
        ["graze_shield"] = "（预留键，源版同样无文案）",
    };

    /// <summary>Python `str(float)` 风格：整数也带 ".0"，其余取最短表示。</summary>
    private static string PyFloat(double v)
    {
        string s = v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        if (!s.Contains('.'))
            s += ".0";
        return s;
    }

    /// <summary>
    /// 源版 `build_lore(effects)`：过滤假值 / 0 值，按表生成说明行。
    /// 顺序沿用输入字典的迭代顺序（C# Dictionary 保持插入序）。
    /// </summary>
    public static List<string> Build(IReadOnlyDictionary<string, EffectValue> effects)
    {
        var lines = new List<string>();
        if (effects == null || effects.Count == 0)
            return lines;

        foreach (KeyValuePair<string, EffectValue> kv in effects)
        {
            EffectValue v = kv.Value;
            // 源版：`if value is False or value is None or value == 0: continue`
            if (v.IsBool)
            {
                if (!v.Flag)
                    continue;
            }
            else if (v.Number == 0.0)
            {
                continue;
            }

            if (!Map.TryGetValue(kv.Key, out string? fmt))
                continue;

            if (v.IsBool)
            {
                lines.Add(fmt.Replace("{0}", v.Flag ? "1" : "0"));
            }
            else if (kv.Key == "hitbox_scale")
            {
                lines.Add(fmt.Replace("{0}", ((int)Math.Round((1.0 - v.Number) * 100)).ToString()));
            }
            else if (kv.Key is "drop_rate_mult" or "epic_drop_rate_mult")
            {
                int pct = (int)Math.Round((v.Number - 1.0) * 100);
                lines.Add(fmt.Replace("{0}", pct.ToString()));
            }
            else if (kv.Key == "speed_pct")
            {
                // 源版 "{:+}"：带符号（正数也带 +）
                string s = PyFloat(v.Number);
                if (v.Number > 0)
                    s = "+" + s;
                lines.Add(fmt.Replace("{0}", s));
            }
            else
            {
                lines.Add(fmt.Replace("{0}", PyFloat(v.Number)));
            }
        }

        return lines;
    }

    /// <summary>单键文案（无占位）——给调试 / 对拍核对用。</summary>
    public static string? FormatOf(string key) => Map.GetValueOrDefault(key);
}
