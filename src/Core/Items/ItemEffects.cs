using System;
using System.Collections.Generic;
using System.Linq;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// 装备被动效果聚合，逐键对齐源版 `systems/item_effects.py`：
///
///   · 大多数 `+xx%` 是加算；`drop_rate_mult` / `epic_drop_rate_mult` /
///     `hitbox_scale` 是乘算；布尔项取「或」
///   · 套装（Lapis 全套 +20% EPIC 掉落、Heavy 全套 +20% 高速移速）
///   · `ancient` 前缀：+当前面数% 伤害（所以要传 stage_num）
///
/// 键集合与源版 `_empty_effects()` 一模一样 —— 源版的 `_merge` 会忽略表里没有的键，
/// 这里同样只认这张表里的键，多出来的效果项（新物品自带的新键）不会静默污染结果。
/// </summary>
public sealed class ItemEffects
{
    private readonly Dictionary<string, EffectValue> _values;

    private ItemEffects(Dictionary<string, EffectValue> values) => _values = values;

    public IReadOnlyDictionary<string, EffectValue> Values => _values;

    /// <summary>源版 `_empty_effects()`。</summary>
    public static ItemEffects Empty() => new(new Dictionary<string, EffectValue>
    {
        ["damage_pct"] = 0.0,
        ["minion_damage_pct"] = 0.0,
        ["bomb_damage_pct"] = 0.0,
        ["coin_drop_pct"] = 0.0,
        ["drop_rate_mult"] = 1.0,
        ["epic_drop_rate_mult"] = 1.0,
        ["speed_pct"] = 0.0,
        ["high_speed_pct"] = 0.0,
        ["graze_speed_pct"] = 0.0,
        ["hit_cancel_chance"] = 0.0,
        ["hitbox_scale"] = 1.0,
        ["tracking_damage_pct"] = 0.0,
        ["non_tracking_damage_pct"] = 0.0,
        ["tracking_high_speed_damage_pct"] = 0.0,
        ["fixed_double_damage_chance"] = 0.0,
        ["graze_slow_pct"] = 0.0,
        ["fixed_bullet_add"] = 0.0,
        ["tracking_bullet_add"] = 0.0,
        ["start_bombs"] = 0.0,
        ["start_lives"] = 0.0,
        ["end_no_hit_lives"] = 0.0,
        ["end_no_hit_bombs"] = 0.0,
        ["end_lost_over1_bombs"] = 0.0,
        ["kill50_bombs"] = 0.0,
        ["kill50_lives"] = 0.0,
        ["kill_small_coins"] = 0.0,
        ["kill_boss_coins"] = 0.0,
        ["kill_midboss_coins"] = 0.0,
        ["kill_small_damage_pct"] = 0.0,
        ["kill_boss_damage_pct"] = 0.0,
        ["midboss_damage_pct"] = 0.0,
        ["wither_damage_pct"] = 0.0,
        ["terminator"] = false,
        ["reforge_ancient_stage_pct"] = false,
        ["arack_pct"] = 0.0,
        ["spider_artifact"] = false,
        ["deathbomb_refund"] = 0.0,
        ["graze_shield"] = false,
        ["first_hit_invincible"] = false,
    });

    /// <summary>源版 `_merge`：数值加算、乘算项相乘、布尔取或，表里没有的键忽略。</summary>
    public void Merge(IReadOnlyDictionary<string, EffectValue>? effects)
    {
        if (effects == null)
            return;

        foreach (KeyValuePair<string, EffectValue> kv in effects)
        {
            if (!_values.TryGetValue(kv.Key, out EffectValue current))
                continue;
            EffectValue incoming = kv.Value;

            if (kv.Key is "drop_rate_mult" or "epic_drop_rate_mult" or "hitbox_scale")
            {
                _values[kv.Key] = current.Number * (incoming.IsBool ? incoming.Number : incoming.Number);
                continue;
            }

            if (incoming.IsBool)
            {
                _values[kv.Key] = EffectValue.Of(current.Flag || incoming.Flag);
                continue;
            }

            _values[kv.Key] = current.Number + incoming.Number;
        }
    }

    public double Number(string key) =>
        _values.TryGetValue(key, out EffectValue v) ? (v.IsBool ? (v.Flag ? 1.0 : 0.0) : v.Number) : 0.0;

    public int Int(string key) => (int)Number(key);

    public bool Flag(string key) => _values.TryGetValue(key, out EffectValue v) && v.Flag;

    // 常用项，给战斗层直接读（名字与源版 effects 字典的键一致）
    public double DamagePct => Number("damage_pct");
    public double FixedBulletAdd => Number("fixed_bullet_add");
    public double TrackingBulletAdd => Number("tracking_bullet_add");
    public double HitboxScale => Number("hitbox_scale");
    public bool Terminator => Flag("terminator");

    /// <summary>
    /// 源版 `aggregate_effects(inventory, stage_num)`：已装备物品 + 前缀 + 套装 + Ancient。
    /// </summary>
    public static ItemEffects Aggregate(ItemInventory inventory, int stageNum = 1)
    {
        ItemCatalog catalog = inventory.Catalog;
        ItemEffects eff = Empty();
        List<string> equipped = inventory.GetEquippedIds();
        var equippedSet = equipped.ToHashSet();

        foreach (string itemId in equipped)
        {
            ItemDef? item = catalog.Get(itemId);
            if (item == null)
                continue;

            eff.Merge(item.Effects);

            string? slot = inventory.GetEquippedSlot(itemId);
            string? prefixId = slot != null ? inventory.GetEquippedPrefix(slot) : null;
            if (prefixId != null && catalog.Reforges.TryGetValue(prefixId, out ReforgeDef? reforge))
                eff.Merge(reforge.Effects);
        }

        // 套装加成
        foreach ((string SetId, string[] Members) set in ItemCatalog.ArmorSets)
        {
            if (!set.Members.All(equippedSet.Contains))
                continue;
            if (set.SetId == "lapis")
                eff._values["epic_drop_rate_mult"] = eff.Number("epic_drop_rate_mult") * 1.2;
            else if (set.SetId == "heavy")
                eff._values["high_speed_pct"] = eff.Number("high_speed_pct") + 20.0;
        }

        // Ancient：+当前面数% 伤害
        if (eff.Flag("reforge_ancient_stage_pct"))
            eff._values["damage_pct"] = eff.Number("damage_pct") + stageNum;

        return eff;
    }

    /// <summary>源版 `has_c_skill`。</summary>
    public static bool HasCSkill(ItemCatalog catalog, string itemId) =>
        catalog.CSkills.ContainsKey(itemId);
}
