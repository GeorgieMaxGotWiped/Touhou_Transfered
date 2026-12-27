using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

public enum ItemSortMode
{
    RarityDesc,
    NameAsc,
    CountDesc,
}

/// <summary>
/// Hypixel SkyBlock Wiki 风格 Tooltip 文本构建器（严格遵循 MC 颜色代码：
/// §7 浅灰描述 / §6 金色技能 / §e 黄色点击提示 / §8 深灰辅助说明 / 末尾大写稀有度）
/// 及纯 UI 层分类过滤、排序辅助。
/// </summary>
public static class SkyblockLore
{
    public static readonly (string Key, string Label)[] Categories =
    {
        ("all", "全部"),
        ("weapon", "武器"),
        ("armor", "护甲"),
        ("accessory", "护符"),
        ("reforge_stone", "重铸石"),
        ("material", "材料"),
    };

    public static string SortLabel(ItemSortMode mode) => mode switch
    {
        ItemSortMode.RarityDesc => "稀有度",
        ItemSortMode.NameAsc => "名称",
        ItemSortMode.CountDesc => "数量",
        _ => "默认",
    };

    public static ItemSortMode NextSort(ItemSortMode mode) => mode switch
    {
        ItemSortMode.RarityDesc => ItemSortMode.NameAsc,
        ItemSortMode.NameAsc => ItemSortMode.CountDesc,
        _ => ItemSortMode.RarityDesc,
    };

    public static int RarityRank(string rarity) => rarity switch
    {
        "VERY_SPECIAL" => 8,
        "SPECIAL" => 7,
        "DIVINE" => 6,
        "MYTHIC" => 5,
        "LEGENDARY" => 4,
        "EPIC" => 3,
        "RARE" => 2,
        "UNCOMMON" => 1,
        _ => 0,
    };

    public static bool MatchesCategory(ItemDef item, string category) => category switch
    {
        "all" or "" => true,
        "material" => item.ItemType is "material" or "consumable",
        _ => item.ItemType == category,
    };

    public static List<ItemStackEntry> FilterAndSort(
        IReadOnlyList<ItemStackEntry> raw, string category, ItemSortMode sort)
    {
        IEnumerable<ItemStackEntry> q = raw.Where(e => MatchesCategory(e.Item, category));
        return sort switch
        {
            ItemSortMode.NameAsc => q
                .OrderBy(e => e.DisplayName, StringComparer.Ordinal)
                .ThenByDescending(e => e.Count)
                .ToList(),
            ItemSortMode.CountDesc => q
                .OrderByDescending(e => e.Count)
                .ThenByDescending(e => RarityRank(e.Item.Rarity))
                .ThenBy(e => e.DisplayName, StringComparer.Ordinal)
                .ToList(),
            _ => q
                .OrderByDescending(e => RarityRank(e.Item.Rarity))
                .ThenBy(e => e.DisplayName, StringComparer.Ordinal)
                .ToList(),
        };
    }

    public static (string Text, Color Color) FormatStatLine(string key, double value)
    {
        string sign = value >= 0 ? "+" : string.Empty;
        return key switch
        {
            "health" => ($"❤ 生命: {sign}{value:0.###}", SkyblockUi.StatHealth),
            "defense" => ($"❈ 防御: {sign}{value:0.###}", SkyblockUi.StatDefense),
            "intelligence" => ($"✎ 智力: {sign}{value:0.###}", SkyblockUi.StatIntel),
            "speed" => ($"✦ 速度: {sign}{value:0.###}", SkyblockUi.StatSpeed),
            "health_regen" => ($"❣ 生命回复: {sign}{value:0.###}", SkyblockUi.StatHealth),
            "crit_damage" => ($"☠ 暴击伤害: {sign}{value:0.###}%", SkyblockUi.StatCrit),
            _ => ($"{key}: {sign}{value:0.###}", SkyblockUi.McTextGray),
        };
    }

    /// <summary>构建 Hypixel SkyBlock Wiki 风格菜单按钮（非物品）Tooltip。</summary>
    public static List<(string Text, Color Color)> BuildMenuButtonTooltip(
        string title,
        Color titleColor,
        IReadOnlyList<(string Text, Color Color)> descLines,
        string? prompt = null,
        string? secondaryHint = null)
    {
        var lines = new List<(string, Color)> { (title, titleColor) };
        foreach ((string text, Color col) in descLines)
            lines.Add((text, col));
        if (!string.IsNullOrEmpty(secondaryHint))
        {
            lines.Add((string.Empty, Colors.White));
            lines.Add((secondaryHint, SkyblockUi.McTextDarkGray));
        }
        if (!string.IsNullOrEmpty(prompt))
        {
            if (string.IsNullOrEmpty(secondaryHint))
                lines.Add((string.Empty, Colors.White));
            lines.Add((prompt, SkyblockUi.McTextYellow));
        }
        return lines;
    }

    /// <summary>构建原版 Hypixel SkyBlock 物品悬浮提示框文本。</summary>
    public static List<(string Text, Color Color)> BuildTooltipLines(
        ItemInventory inv,
        ItemDef item,
        string? prefix,
        int? count = null,
        int carried = 0,
        string? equippedSlot = null,
        int? buyPrice = null,
        int? sellPrice = null,
        int? reforgeCost = null,
        string? actionHint = null,
        int? coinsAvailable = null)
    {
        Color rarityCol = SkyblockUi.RarityBg(item.Rarity);
        string title = inv.GetDisplayName(item.Id, prefix);
        var lines = new List<(string, Color)> { (title, rarityCol) };

        ReforgeDef? reforge = prefix != null && ItemData.Catalog.Reforges.TryGetValue(prefix, out ReforgeDef? rf)
            ? rf : null;

        bool hasStats = false;
        foreach (var kv in item.Stats)
        {
            (string text, Color col) = FormatStatLine(kv.Key, kv.Value);
            lines.Add((text, col));
            hasStats = true;
        }
        if (reforge != null)
        {
            foreach (var kv in reforge.Stats)
            {
                (string text, Color col) = FormatStatLine(kv.Key, kv.Value);
                lines.Add(($"{text} ({reforge.Name})", SkyblockUi.C(85, 85, 255)));
                hasStats = true;
            }
        }

        if (hasStats)
            lines.Add((string.Empty, Colors.White));

        if (reforge != null)
        {
            foreach (string rl in reforge.Lore)
                lines.Add(($"§{reforge.Name}：{rl}", SkyblockUi.C(170, 130, 255)));
        }

        foreach (string lore in item.Lore)
            lines.Add((lore, SkyblockUi.McTextGray));

        if (ItemData.Catalog.CSkills.TryGetValue(item.Id, out CSkillDef? skill))
        {
            lines.Add((string.Empty, Colors.White));
            lines.Add(($"物品技能 · {skill.Name}  [C键]", SkyblockUi.Orange));
            if (!string.IsNullOrEmpty(skill.Desc))
                lines.Add((skill.Desc, SkyblockUi.McTextGray));
            lines.Add(($"每面可用次数：{skill.PerStage}", SkyblockUi.McTextDarkGray));
        }

        if (item.ItemType == "reforge_stone" &&
            ItemData.Catalog.ReforgeStones.TryGetValue(item.Id, out string? stonePrefix) &&
            ItemData.Catalog.Reforges.TryGetValue(stonePrefix, out ReforgeDef? stoneReforge))
        {
            lines.Add((string.Empty, Colors.White));
            lines.Add(($"可应用前缀：{stoneReforge.Name}", SkyblockUi.McTextAqua));
            foreach (var kv in stoneReforge.Stats)
            {
                (string stText, Color stCol) = FormatStatLine(kv.Key, kv.Value);
                lines.Add(($"  {stText}", stCol));
            }
            foreach (string rl in stoneReforge.Lore)
                lines.Add(($"  {rl}", SkyblockUi.McTextGray));
        }

        bool hasMeta = count != null || carried > 0 || equippedSlot != null ||
                       buyPrice != null || sellPrice != null || reforgeCost != null;
        if (hasMeta)
            lines.Add((string.Empty, Colors.White));

        if (equippedSlot != null)
        {
            string slotLabel = ItemData.Catalog.SlotLabels.GetValueOrDefault(equippedSlot, equippedSlot);
            lines.Add(($"✔ 当前已装备 [{slotLabel}]", SkyblockUi.McTextGreen));
        }
        if (count != null)
            lines.Add(($"持有数量：{count}", SkyblockUi.McTextGray));
        if (carried > 0)
            lines.Add(($"本次携带：{carried}", SkyblockUi.McTextGreen));
        if (buyPrice != null)
        {
            bool afford = coinsAvailable == null || coinsAvailable.Value >= buyPrice.Value;
            lines.Add(($"购买价格：{buyPrice.Value:N0} Coins",
                       afford ? SkyblockUi.Orange : SkyblockUi.McTextRed));
        }
        if (sellPrice != null)
            lines.Add(($"出售价格：+{sellPrice.Value:N0} Coins", SkyblockUi.McTextGreen));
        if (reforgeCost != null)
        {
            bool afford = coinsAvailable == null || coinsAvailable.Value >= reforgeCost.Value;
            lines.Add(($"重铸费用：{reforgeCost.Value:N0} Coins",
                       afford ? SkyblockUi.Orange : SkyblockUi.McTextRed));
        }

        lines.Add((string.Empty, Colors.White));
        string typeLabel = ItemData.Catalog.ItemTypeLabels.GetValueOrDefault(item.ItemType, item.ItemType);
        string slotTag = item.Slot != null
            ? $" ({ItemData.Catalog.SlotLabels.GetValueOrDefault(item.Slot, item.Slot)})"
            : string.Empty;
        lines.Add(($"{item.Rarity} {typeLabel}{slotTag}", rarityCol));

        if (!string.IsNullOrEmpty(actionHint))
            lines.Add((actionHint, SkyblockUi.McTextYellow));

        return lines;
    }
}
