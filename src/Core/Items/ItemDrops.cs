using System;
using System.Collections.Generic;
using System.Linq;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// 物品掉落掷骰，逐行对齐源版 `item_system.ItemDropManager`：
///
///   · 每条掉落独立掷一次 `random() &lt; chance × 倍率`，可以同时掉多件
///   · `chance_mult` 乘所有掉落；`epic_chance_mult` 只乘 EPIC 及以上
///   · 掉落表本身由 `tools/export_items.py` 从源版的 `register_drop` 调用序列导出，
///     所以「哪只怪掉什么、概率多少」不是重新写的
/// </summary>
public sealed class ItemDropTable
{
    /// <summary>源版 `HIGH_RARITIES`：EPIC 及以上。</summary>
    public static readonly string[] HighRarities = { "EPIC", "LEGENDARY", "MYTHIC", "DIVINE" };

    private readonly ItemCatalog _catalog;

    public ItemDropTable(ItemCatalog catalog) => _catalog = catalog;

    public bool HasTable(string enemyType) => _catalog.DropTable.ContainsKey(enemyType);

    /// <summary>源版 `roll_drops`：返回这一轮掉落的物品（可能为空）。</summary>
    public List<ItemDef> RollDrops(string enemyType, Random rng,
                                   double chanceMult = 1.0, double epicChanceMult = 1.0)
    {
        var drops = new List<ItemDef>();
        if (!_catalog.DropTable.TryGetValue(enemyType, out List<DropEntry>? entries))
            return drops;

        foreach (DropEntry entry in entries)
        {
            ItemDef? item = _catalog.Get(entry.ItemId);
            if (item == null)
                continue;

            double mult = chanceMult;
            if (HighRarities.Contains(item.Rarity))
                mult *= epicChanceMult;

            if (rng.NextDouble() < entry.Chance * mult)
                drops.Add(item);
        }

        return drops;
    }

    /// <summary>源版 `roll_rarity_drop()`：按 `DROP_RATES` 累加概率抽一个稀有度。</summary>
    public string RollRarityDrop(Random rng)
    {
        double roll = rng.NextDouble();
        double cumulative = 0.0;
        foreach ((string rarity, double chance) in _catalog.DropRates)
        {
            cumulative += chance;
            if (roll <= cumulative)
                return rarity;
        }
        return "COMMON";
    }
}
