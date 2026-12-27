using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// Skyblock 物品总表，直接读 `assets/data/items.json` —— 那张表由
/// `tools/export_items.py` 从源版 `systems/item_system.py` 原样导出，
/// 所以物品名 / 稀有度 / 效果 / 价格 / 掉落概率与源版同源，不靠手抄。
///
/// 这一层只做「查表 + 掉落表」，背包行为在 <see cref="ItemInventory"/>，
/// 效果聚合在 <see cref="ItemEffects"/>，与源版三个模块一一对应。
/// </summary>
public sealed class ItemCatalog
{
    /// <summary>源版 `EQUIPMENT_SLOTS`（六个装备槽，顺序即界面顺序）。</summary>
    public static readonly string[] EquipmentSlots =
        { "helmet", "chestplate", "leggings", "boots", "weapon", "accessory" };

    /// <summary>源版 `item_effects.ARMOR_SETS`：套装 → 成员物品 id（四件齐才生效）。</summary>
    public static readonly (string SetId, string[] Members)[] ArmorSets =
    {
        ("lapis", new[]
        {
            "lapis_armor_helmet", "lapis_armor_chestplate",
            "lapis_armor_leggings", "lapis_armor_boots",
        }),
        ("heavy", new[]
        {
            "heavy_armor_helmet", "heavy_armor_chestplate",
            "heavy_armor_leggings", "heavy_armor_boots",
        }),
    };

    public Dictionary<string, ItemDef> Items { get; } = new();
    public Dictionary<string, string> SlotLabels { get; } = new();
    public Dictionary<string, string> SlotToItemType { get; } = new();
    public Dictionary<string, string> ItemTypeLabels { get; } = new();
    public List<string> ShopCategoryOrder { get; } = new();

    /// <summary>源版 `cfg.DROP_RATES`：稀有度 → 概率，按表中顺序累加。</summary>
    public List<(string Rarity, double Chance)> DropRates { get; } = new();

    public Dictionary<string, CSkillDef> CSkills { get; } = new();
    public Dictionary<string, string> ReforgeStones { get; } = new();
    public Dictionary<string, ReforgeDef> Reforges { get; } = new();
    public Dictionary<string, int> ReforgeCosts { get; } = new();
    public Dictionary<int, List<string>> BossRewardPools { get; } = new();
    public Dictionary<string, List<DropEntry>> DropTable { get; } = new();

    public ItemDef? Get(string? itemId) =>
        itemId != null && Items.TryGetValue(itemId, out ItemDef? item) ? item : null;

    public static ItemCatalog Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"物品表缺失：{path}（跑 tools/export_items.py）", path);
        return Parse(File.ReadAllText(path));
    }

    public static ItemCatalog Parse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        var catalog = new ItemCatalog();

        foreach (JsonProperty p in root.GetProperty("items").EnumerateObject())
        {
            ItemDef item = ParseItem(p.Value);
            item.Id = p.Name;      // 源版物品 id 是字典键，导出时没写进值里
            catalog.Items[item.Id] = item;
        }

        ReadStringMap(root, "slot_labels", catalog.SlotLabels);
        ReadStringMap(root, "slot_to_item_type", catalog.SlotToItemType);
        ReadStringMap(root, "item_type_labels", catalog.ItemTypeLabels);

        if (root.TryGetProperty("shop_category_order", out JsonElement order))
            foreach (JsonElement el in order.EnumerateArray())
                catalog.ShopCategoryOrder.Add(el.GetString() ?? string.Empty);

        if (root.TryGetProperty("drop_rates", out JsonElement rates))
            foreach (JsonProperty p in rates.EnumerateObject())
                catalog.DropRates.Add((p.Name, p.Value.GetDouble()));

        if (root.TryGetProperty("c_skills", out JsonElement skills))
        {
            foreach (JsonProperty p in skills.EnumerateObject())
            {
                JsonElement v = p.Value;
                catalog.CSkills[p.Name] = new CSkillDef
                {
                    Id = p.Name,
                    Name = Str(v, "name"),
                    PerStage = v.TryGetProperty("per_stage", out JsonElement ps) ? ps.GetInt32() : 1,
                    Desc = Str(v, "desc"),
                };
            }
        }

        ReadStringMap(root, "reforge_stones", catalog.ReforgeStones);

        if (root.TryGetProperty("reforges", out JsonElement reforges))
        {
            foreach (JsonProperty p in reforges.EnumerateObject())
            {
                JsonElement v = p.Value;
                var def = new ReforgeDef
                {
                    Id = p.Name,
                    Name = Str(v, "name"),
                    Label = Str(v, "label"),
                };
                if (v.TryGetProperty("effects", out JsonElement eff))
                    def.Effects = ParseEffects(eff);
                if (v.TryGetProperty("stats", out JsonElement st))
                    foreach (JsonProperty sp in st.EnumerateObject())
                        def.Stats[sp.Name] = sp.Value.GetDouble();
                if (v.TryGetProperty("lore", out JsonElement lore))
                    foreach (JsonElement line in lore.EnumerateArray())
                        def.Lore.Add(line.GetString() ?? string.Empty);
                catalog.Reforges[p.Name] = def;
            }
        }

        if (root.TryGetProperty("reforge_costs", out JsonElement costs))
            foreach (JsonProperty p in costs.EnumerateObject())
                catalog.ReforgeCosts[p.Name] = p.Value.GetInt32();

        if (root.TryGetProperty("boss_reward_pools", out JsonElement pools))
        {
            foreach (JsonProperty p in pools.EnumerateObject())
            {
                var list = new List<string>();
                foreach (JsonElement el in p.Value.EnumerateArray())
                    list.Add(el.GetString() ?? string.Empty);
                catalog.BossRewardPools[int.Parse(p.Name)] = list;
            }
        }

        if (root.TryGetProperty("drop_table", out JsonElement table))
        {
            foreach (JsonProperty p in table.EnumerateObject())
            {
                var entries = new List<DropEntry>();
                foreach (JsonElement el in p.Value.EnumerateArray())
                {
                    var entry = new DropEntry { ItemId = Str(el, "item_id") };
                    if (el.TryGetProperty("chance", out JsonElement c))
                        entry.Chance = c.GetDouble();
                    if (el.TryGetProperty("conditions", out JsonElement cond))
                        foreach (JsonProperty cp in cond.EnumerateObject())
                            entry.Conditions[cp.Name] = cp.Value.GetDouble();
                    entries.Add(entry);
                }
                catalog.DropTable[p.Name] = entries;
            }
        }

        return catalog;
    }

    private static ItemDef ParseItem(JsonElement el)
    {
        var item = new ItemDef
        {
            // 源版物品 id 就是表里的键，导出时没有写进值里 —— 由调用方补
            Name = Str(el, "name"),
            Rarity = Str(el, "rarity"),
            ItemType = Str(el, "type"),
            Slot = el.TryGetProperty("slot", out JsonElement slot) && slot.ValueKind == JsonValueKind.String
                ? slot.GetString()
                : null,
            BuyPrice = el.TryGetProperty("buy_price", out JsonElement bp) ? bp.GetInt32() : 0,
            SellPrice = el.TryGetProperty("sell_price", out JsonElement sp) ? sp.GetInt32() : 0,
        };

        if (el.TryGetProperty("stats", out JsonElement stats))
            foreach (JsonProperty p in stats.EnumerateObject())
                item.Stats[p.Name] = p.Value.GetDouble();

        if (el.TryGetProperty("effects", out JsonElement effects))
            item.Effects = ParseEffects(effects);

        if (el.TryGetProperty("lore", out JsonElement lore))
            foreach (JsonElement line in lore.EnumerateArray())
                item.Lore.Add(line.GetString() ?? string.Empty);

        return item;
    }

    private static Dictionary<string, EffectValue> ParseEffects(JsonElement effects)
    {
        var map = new Dictionary<string, EffectValue>();
        foreach (JsonProperty p in effects.EnumerateObject())
        {
            map[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.True => EffectValue.Of(true),
                JsonValueKind.False => EffectValue.Of(false),
                JsonValueKind.Number => EffectValue.Of(p.Value.GetDouble()),
                _ => EffectValue.Of(0.0),
            };
        }
        return map;
    }

    private static void ReadStringMap(JsonElement root, string name, Dictionary<string, string> target)
    {
        if (!root.TryGetProperty(name, out JsonElement el))
            return;
        foreach (JsonProperty p in el.EnumerateObject())
            target[p.Name] = p.Value.GetString() ?? string.Empty;
    }

    private static string Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? string.Empty
            : string.Empty;
}
