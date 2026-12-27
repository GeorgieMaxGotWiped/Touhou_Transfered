using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouhouTransfered.Core.Items;

/// <summary>锻造页的一颗重铸石（源版 `get_forge_entries` 的 stones 项）。</summary>
public sealed class ForgeStoneEntry
{
    public string Id = string.Empty;
    public ItemDef Item = null!;
    public int Count;
    /// <summary>这颗石头对应的前缀 id（源版 REFORGE_STONES）。</summary>
    public string? Prefix;
}

/// <summary>锻造页的一件可重铸物品（源版 `get_forge_entries` 的 items 项）。</summary>
public sealed class ForgeItemEntry
{
    public string Id = string.Empty;
    public ItemDef Item = null!;
    public int Count;
    public string? Prefix;
    public int Cost;
    public bool Equipped;
    public string DisplayName = string.Empty;
}

/// <summary>背包 / 商店列表的一条（按栈拆分）。</summary>
public sealed class ItemStackEntry
{
    public string Id = string.Empty;
    public ItemDef Item = null!;
    public int Count;
    public string? Prefix;
    /// <summary>已装备时所在的槽位；null = 未装备。</summary>
    public string? EquippedSlot;
    public string DisplayName = string.Empty;
    public int SellPrice;
}

/// <summary>商店库存的一条（源版 `get_shop_stock`）。</summary>
public sealed class ShopEntry
{
    public ItemDef Item = null!;
    public int BuyPrice;
}

/// <summary>
/// 跨关卡背包与装备槽，逐方法对齐源版 `item_system.ItemInventory`：
/// 同一物品按重铸前缀分栈（`(item_id, prefix)` → 数量），重铸只影响其中一份；
/// 装备槽记录 `(item_id, prefix)`，换装不消耗物品。
///
/// `ToData` / `FromData` 的 JSON 结构与源版 `to_data` / `from_global_data` 完全一致
/// （`inventory` / `equipment` / `coins` / `reforges`），所以 `warehouse.json`
/// 可以在源版与迁移版之间直接互换（S-06 的前提）。
/// </summary>
public sealed class ItemInventory
{
    public Dictionary<(string Id, string? Prefix), int> Stacks = new();
    public Dictionary<string, string?> Equipment = new();
    public Dictionary<string, string?> EquipmentPrefix = new();
    public int Coins;

    private readonly ItemCatalog _catalog;

    public ItemCatalog Catalog => _catalog;

    public ItemInventory(ItemCatalog catalog)
    {
        _catalog = catalog;
        foreach (string slot in ItemCatalog.EquipmentSlots)
        {
            Equipment[slot] = null;
            EquipmentPrefix[slot] = null;
        }
    }

    // ---- 构造 / 序列化 ----

    /// <summary>源版 `ItemInventory.__init__(inventory=..., equipment=..., coins=..., reforges=...)`。</summary>
    public static ItemInventory FromData(ItemCatalog catalog, JsonElement data)
    {
        var inv = new ItemInventory(catalog);

        if (data.TryGetProperty("inventory", out JsonElement stacks) &&
            stacks.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement entry in stacks.EnumerateArray())
            {
                string id = entry.ValueKind == JsonValueKind.String
                    ? entry.GetString() ?? string.Empty
                    : (entry.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() ?? string.Empty : string.Empty);
                int count = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("count", out JsonElement c)
                    ? c.GetInt32()
                    : 1;
                string? prefix = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("prefix", out JsonElement p) &&
                                 p.ValueKind == JsonValueKind.String
                    ? p.GetString()
                    : null;
                if (catalog.Items.ContainsKey(id))
                    inv.AddItem(id, count, prefix);
            }
        }

        if (data.TryGetProperty("equipment", out JsonElement equipment) &&
            equipment.ValueKind == JsonValueKind.Object)
        {
            foreach (string slot in ItemCatalog.EquipmentSlots)
            {
                if (!equipment.TryGetProperty(slot, out JsonElement val))
                    continue;
                string? id = null;
                string? prefix = null;
                if (val.ValueKind == JsonValueKind.Object)
                {
                    id = val.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() : null;
                    prefix = val.TryGetProperty("prefix", out JsonElement p) && p.ValueKind == JsonValueKind.String
                        ? p.GetString()
                        : null;
                }
                else if (val.ValueKind == JsonValueKind.Array)
                {
                    JsonElement[] parts = val.EnumerateArray().ToArray();
                    if (parts.Length > 0)
                        id = parts[0].GetString();
                    if (parts.Length > 1 && parts[1].ValueKind == JsonValueKind.String)
                        prefix = parts[1].GetString();
                }
                else if (val.ValueKind == JsonValueKind.String)
                {
                    id = val.GetString();
                }

                ItemDef? item = catalog.Get(id);
                if (item != null && item.Slot == slot)
                {
                    inv.Equipment[slot] = item.Id;
                    inv.EquipmentPrefix[slot] = prefix != null && catalog.Reforges.ContainsKey(prefix) ? prefix : null;
                }
            }
        }

        if (data.TryGetProperty("coins", out JsonElement coins))
            inv.Coins = Math.Max(0, coins.GetInt32());

        // 旧存档兼容：reforges 按 item_id 记单前缀；只要背包条目自带 prefix 就不走这条
        bool legacy = !data.TryGetProperty("inventory", out JsonElement invEl) ||
                      invEl.ValueKind != JsonValueKind.Array ||
                      !invEl.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("prefix", out _));
        if (legacy && data.TryGetProperty("reforges", out JsonElement reforges) &&
            reforges.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in reforges.EnumerateObject())
            {
                string? prefixId = p.Value.GetString();
                if (catalog.Items.ContainsKey(p.Name) && prefixId != null && catalog.Reforges.ContainsKey(prefixId))
                    inv.ApplyLegacyPrefix(p.Name, prefixId);
            }
        }

        return inv;
    }

    /// <summary>源版 `_apply_legacy_prefix`：把该物品所有副本合并为带该前缀的一个分栈。</summary>
    private void ApplyLegacyPrefix(string itemId, string prefixId)
    {
        int total = TotalCount(itemId);
        if (total <= 0)
            return;

        foreach ((string Id, string? Prefix) key in Stacks.Keys.ToList())
        {
            if (key.Id == itemId)
                Stacks.Remove(key);
        }
        RebuildStacks();   // 先收拾空洞，新键才会像 Python 一样落到末尾

        Stacks[(itemId, prefixId)] = total;

        foreach (string slot in Equipment.Keys.ToList())
        {
            if (Equipment[slot] == itemId)
                EquipmentPrefix[slot] = prefixId;
        }
    }

    /// <summary>源版 `to_data()`：写进仓库 / 全局数据的结构。</summary>
    public Dictionary<string, object?> ToData()
    {
        var inventory = new List<object?>();
        foreach (KeyValuePair<(string Id, string? Prefix), int> kv in Stacks)
        {
            if (kv.Value > 0)
                inventory.Add(new Dictionary<string, object?>
                {
                    ["id"] = kv.Key.Id,
                    ["count"] = kv.Value,
                    ["prefix"] = kv.Key.Prefix,
                });
        }

        // 兼容旧读取：前缀唯一的物品仍写一份 reforges
        var reforges = new Dictionary<string, object?>();
        var byId = new Dictionary<string, HashSet<string>>();
        foreach (KeyValuePair<(string Id, string? Prefix), int> kv in Stacks)
        {
            if (kv.Value <= 0 || kv.Key.Prefix == null)
                continue;
            if (!byId.TryGetValue(kv.Key.Id, out HashSet<string>? set))
                byId[kv.Key.Id] = set = new HashSet<string>();
            set.Add(kv.Key.Prefix);
        }
        foreach (KeyValuePair<string, HashSet<string>> kv in byId)
        {
            if (kv.Value.Count == 1)
                reforges[kv.Key] = kv.Value.First();
        }

        var equipment = new Dictionary<string, object?>();
        foreach (KeyValuePair<string, string?> kv in Equipment)
        {
            if (kv.Value != null)
                equipment[kv.Key] = new Dictionary<string, object?>
                {
                    ["id"] = kv.Value,
                    ["prefix"] = EquipmentPrefix.TryGetValue(kv.Key, out string? p) ? p : null,
                };
        }

        return new Dictionary<string, object?>
        {
            ["inventory"] = inventory,
            ["equipment"] = equipment,
            ["coins"] = Coins,
            ["reforges"] = reforges,
        };
    }

    // ---- 分栈与数量 ----

    public int TotalCount(string itemId) =>
        Stacks.Where(kv => kv.Key.Id == itemId).Sum(kv => kv.Value);

    public int CountItem(string itemId) => TotalCount(itemId);

    public bool HasItem(string itemId) => TotalCount(itemId) > 0;

    /// <summary>源版 `iter_stacks`：按分栈迭代 `(id, prefix, count)`，只出正数栈。</summary>
    public IEnumerable<(string Id, string? Prefix, int Count)> IterStacks()
    {
        foreach (KeyValuePair<(string Id, string? Prefix), int> kv in Stacks.ToList())
        {
            if (kv.Value > 0)
                yield return (kv.Key.Id, kv.Key.Prefix, kv.Value);
        }
    }

    public void AddItem(string itemId, int count = 1, string? prefix = null)
    {
        if (!_catalog.Items.ContainsKey(itemId) || count <= 0)
            return;
        if (prefix == null || !_catalog.Reforges.ContainsKey(prefix))
            prefix = null;
        (string, string?) key = (itemId, prefix);
        Stacks[key] = Stacks.GetValueOrDefault(key) + count;
    }

    public bool RemoveItem(string itemId, int count = 1, string? prefix = null)
    {
        if (prefix != null && !_catalog.Reforges.ContainsKey(prefix))
            prefix = null;
        if (TotalCount(itemId) < count)
            return false;

        int remaining = count;
        List<(string, string?)> order = new();
        if (prefix == null)
        {
            order.Add((itemId, null));
            foreach (string p in _catalog.Reforges.Keys)
            {
                if (Stacks.ContainsKey((itemId, p)))
                    order.Add((itemId, p));
            }
        }
        else if (Stacks.ContainsKey((itemId, prefix)))
        {
            order.Add((itemId, prefix));
        }

        foreach ((string, string?) key in order)
        {
            if (remaining <= 0)
                break;
            int cur = Stacks.GetValueOrDefault(key);
            if (cur <= 0)
                continue;
            int take = Math.Min(cur, remaining);
            Stacks[key] = cur - take;
            remaining -= take;
            if (Stacks[key] <= 0)
                Stacks.Remove(key);
        }

        // 不管成功与否都收拾一遍空洞：失败分支也可能已经动过部分分栈
        RebuildStacks();
        if (remaining > 0)
            return false;

        ClearMissingEquipment();
        return true;
    }

    /// <summary>
    /// 按「当前顺序」重建分栈字典。.NET 的 Dictionary 删除会留下空洞，之后插入
    /// 新键会**复用那个空洞**（新键跑到中间）；Python 的 dict 删掉再插入必然落到
    /// 末尾。落盘要逐字节一致（S-06 互通），所以每次删完都重建一遍，顺序才和
    /// `ItemInventory.stacks` 完全相同。
    /// </summary>
    private void RebuildStacks()
    {
        var kept = new List<KeyValuePair<(string Id, string? Prefix), int>>(Stacks);
        Stacks.Clear();
        foreach (KeyValuePair<(string, string?), int> kv in kept)
            Stacks[kv.Key] = kv.Value;
    }

    /// <summary>源版 `_clear_missing_equipment`：装备的那份没了就卸下。</summary>
    private void ClearMissingEquipment()
    {
        foreach (string slot in Equipment.Keys.ToList())
        {
            string? itemId = Equipment[slot];
            if (itemId != null && !HasItem(itemId))
            {
                Equipment[slot] = null;
                EquipmentPrefix[slot] = null;
            }
        }
    }

    public void AddCoins(int amount) => Coins = Math.Max(0, Coins + amount);

    public bool SpendCoins(int amount)
    {
        if (amount < 0 || Coins < amount)
            return false;
        Coins -= amount;
        return true;
    }

    // ---- 装备 ----

    public bool CanEquip(string itemId)
    {
        ItemDef? item = _catalog.Get(itemId);
        return item != null && item.IsEquippable && HasItem(itemId);
    }

    /// <summary>源版 `equip`：返回 (成功, 错误信息)，错误信息给界面直接显示。</summary>
    public (bool Ok, string? Error) Equip(string itemId, string? prefix = null)
    {
        ItemDef? item = _catalog.Get(itemId);
        if (item == null || !item.IsEquippable)
            return (false, "该物品无法装备");
        if (TotalCount(itemId) <= 0)
            return (false, "背包中没有该物品");
        if (prefix != null && !_catalog.Reforges.ContainsKey(prefix))
            prefix = null;
        if (Stacks.GetValueOrDefault((itemId, prefix)) <= 0)
            return (false, "背包中没有该物品");

        if (_catalog.CSkills.ContainsKey(itemId))
        {
            // 同一时间只能装 1 件 C 技能物品：其它部位已装备时禁止并装
            foreach (KeyValuePair<string, string?> kv in Equipment)
            {
                if (kv.Value != null && _catalog.CSkills.ContainsKey(kv.Value) &&
                    kv.Value != itemId && kv.Key != item.Slot)
                    return (false, "已装备其他部位的C技能物品，无法同时装备");
            }
        }

        Equipment[item.Slot!] = itemId;
        EquipmentPrefix[item.Slot!] = prefix;
        return (true, null);
    }

    public bool UnequipSlot(string slot)
    {
        if (!Equipment.TryGetValue(slot, out string? id) || id == null)
            return false;
        Equipment[slot] = null;
        EquipmentPrefix[slot] = null;
        return true;
    }

    public bool UnequipItem(string itemId)
    {
        foreach (string slot in Equipment.Keys.ToList())
        {
            if (Equipment[slot] == itemId)
            {
                Equipment[slot] = null;
                EquipmentPrefix[slot] = null;
                return true;
            }
        }
        return false;
    }

    public bool ToggleEquip(string itemId, string? prefix = null)
    {
        if (IsEquipped(itemId, prefix))
            return UnequipItem(itemId);
        return Equip(itemId, prefix).Ok;
    }

    /// <summary>是否装备了该物品（任意前缀）。</summary>
    public bool IsEquipped(string itemId) =>
        Equipment.Values.Any(id => id == itemId);

    /// <summary>是否装备了该物品的这一份（前缀精确匹配，null = 无前缀那份）。</summary>
    public bool IsEquipped(string itemId, string? prefix)
    {
        foreach (KeyValuePair<string, string?> kv in Equipment)
        {
            if (kv.Value != itemId)
                continue;
            string? equippedPrefix = EquipmentPrefix.TryGetValue(kv.Key, out string? p) ? p : null;
            if (equippedPrefix == prefix)
                return true;
        }
        return false;
    }

    public string? GetEquippedSlot(string itemId)
    {
        foreach (KeyValuePair<string, string?> kv in Equipment)
        {
            if (kv.Value == itemId)
                return kv.Key;
        }
        return null;
    }

    public string? GetEquippedSlot(string itemId, string? prefix)
    {
        foreach (KeyValuePair<string, string?> kv in Equipment)
        {
            if (kv.Value != itemId)
                continue;
            string? equippedPrefix = EquipmentPrefix.TryGetValue(kv.Key, out string? p) ? p : null;
            if (equippedPrefix == prefix)
                return kv.Key;
        }
        return null;
    }

    public ItemDef? GetEquippedItem(string slot) =>
        _catalog.Get(Equipment.TryGetValue(slot, out string? id) ? id : null);

    public List<string> GetEquippedIds() =>
        Equipment.Values.Where(id => id != null).Select(id => id!).ToList();

    public string? GetEquippedPrefix(string slot) =>
        EquipmentPrefix.TryGetValue(slot, out string? p) ? p : null;

    /// <summary>源版 `get_equipped_stats`：装备属性 + 前缀属性，同类相加。</summary>
    public Dictionary<string, double> GetEquippedStats()
    {
        var stats = new Dictionary<string, double>();
        foreach (KeyValuePair<string, string?> kv in Equipment)
        {
            if (kv.Value == null)
                continue;
            ItemDef? item = _catalog.Get(kv.Value);
            if (item == null)
                continue;
            foreach (KeyValuePair<string, double> st in item.Stats)
                stats[st.Key] = stats.GetValueOrDefault(st.Key) + st.Value;

            string? prefixId = EquipmentPrefix.TryGetValue(kv.Key, out string? p) ? p : null;
            if (prefixId != null && _catalog.Reforges.TryGetValue(prefixId, out ReforgeDef? reforge))
            {
                foreach (KeyValuePair<string, double> st in reforge.Stats)
                    stats[st.Key] = stats.GetValueOrDefault(st.Key) + st.Value;
            }
        }
        return stats;
    }

    // ---- 重铸（锻造） ----

    /// <summary>源版 `get_item_prefix`：该物品唯一前缀；多个不同前缀栈时为 null。</summary>
    public string? GetItemPrefix(string itemId)
    {
        HashSet<string> prefixes = Stacks
            .Where(kv => kv.Key.Id == itemId && kv.Value > 0 && kv.Key.Prefix != null)
            .Select(kv => kv.Key.Prefix!)
            .ToHashSet();
        return prefixes.Count == 1 ? prefixes.First() : null;
    }

    public string GetDisplayName(string itemId, string? prefix = null)
    {
        ItemDef? item = _catalog.Get(itemId);
        if (item == null)
            return string.Empty;
        if (prefix != null && !_catalog.Reforges.ContainsKey(prefix))
            prefix = null;
        if (prefix != null && _catalog.Reforges.TryGetValue(prefix, out ReforgeDef? reforge))
            return $"{reforge.Name} {item.Name}";
        return item.Name;
    }

    public int GetReForgeCost(string itemId)
    {
        ItemDef? item = _catalog.Get(itemId);
        if (item == null)
            return 0;
        return _catalog.ReforgeCosts.TryGetValue(item.Rarity, out int cost) ? cost : 1000;
    }

    public bool CanReForge(string itemId)
    {
        ItemDef? item = _catalog.Get(itemId);
        return item != null && item.CanReForge && HasItem(itemId);
    }

    /// <summary>源版 `apply_reforge`：消耗 1 颗重铸石 + 金币，把该栈的 1 份换成新前缀。</summary>
    public (bool Ok, string? Error) ApplyReForge(string itemId, string stoneId, string? prefix = null)
    {
        ItemDef? stone = _catalog.Get(stoneId);
        ItemDef? item = _catalog.Get(itemId);
        if (stone == null || stone.ItemType != "reforge_stone")
            return (false, "这不能作为重铸石");
        if (item == null || !item.CanReForge)
            return (false, "该物品无法重铸");
        if (prefix != null && !_catalog.Reforges.ContainsKey(prefix))
            prefix = null;

        (string, string?) key = (itemId, prefix);
        if (Stacks.GetValueOrDefault(key) <= 0)
            return (false, "背包中没有该物品");
        if (!HasItem(stoneId))
            return (false, "背包中没有该重铸石");

        int cost = GetReForgeCost(itemId);
        if (!SpendCoins(cost))
            return (false, $"钱不够（需要 {cost} 金币）");

        RemoveItem(stoneId, 1);
        string? newPrefix = _catalog.ReforgeStones.GetValueOrDefault(stoneId);
        if (newPrefix != null && !_catalog.Reforges.ContainsKey(newPrefix))
            newPrefix = null;

        // 从原栈精确移除 1 份，再新增到新前缀栈（避免卸下装备）
        int cur = Stacks.GetValueOrDefault(key);
        Stacks[key] = cur - 1;
        if (Stacks[key] <= 0)
            Stacks.Remove(key);
        AddItem(itemId, 1, newPrefix);

        // 被重铸的正是已装备那份时，同步装备前缀
        foreach (string slot in Equipment.Keys.ToList())
        {
            if (Equipment[slot] == itemId &&
                (EquipmentPrefix.TryGetValue(slot, out string? p) ? p : null) == prefix)
            {
                EquipmentPrefix[slot] = newPrefix;
                break;
            }
        }

        return (true, null);
    }

    /// <summary>源版 `get_forge_entries`：`(重铸石列表, 可重铸物品列表)`，各按显示名排序。</summary>
    public (List<ForgeStoneEntry> Stones, List<ForgeItemEntry> Items) GetForgeEntries()
    {
        var stones = new List<ForgeStoneEntry>();
        var items = new List<ForgeItemEntry>();

        foreach ((string id, string? prefix, int count) in IterStacks())
        {
            ItemDef? item = _catalog.Get(id);
            if (item == null || count <= 0)
                continue;

            if (item.ItemType == "reforge_stone")
            {
                stones.Add(new ForgeStoneEntry
                {
                    Id = id,
                    Item = item,
                    Count = count,
                    Prefix = _catalog.ReforgeStones.GetValueOrDefault(id),
                });
            }

            if (item.CanReForge)
            {
                items.Add(new ForgeItemEntry
                {
                    Id = id,
                    Item = item,
                    Count = count,
                    Prefix = prefix,
                    Cost = GetReForgeCost(id),
                    Equipped = IsEquipped(id, prefix),
                    DisplayName = GetDisplayName(id, prefix),
                });
            }
        }

        stones.Sort((a, b) => string.CompareOrdinal(a.Item.Name, b.Item.Name));
        items.Sort((a, b) =>
        {
            int byName = string.CompareOrdinal(a.DisplayName, b.DisplayName);
            return byName != 0 ? byName : string.CompareOrdinal(a.Item.Name, b.Item.Name);
        });

        return (stones, items);
    }

    /// <summary>源版 `get_inventory_entries`：数量 1 且正是已装备那份时隐藏。</summary>
    public List<ItemStackEntry> GetInventoryEntries()
    {
        var entries = new List<ItemStackEntry>();
        foreach ((string id, string? prefix, int count) in IterStacks())
        {
            ItemDef? item = _catalog.Get(id);
            if (item == null || count <= 0)
                continue;
            if (count <= 1 && IsEquipped(id, prefix))
                continue;

            entries.Add(new ItemStackEntry
            {
                Id = id,
                Item = item,
                Count = count,
                Prefix = prefix,
                EquippedSlot = GetEquippedSlot(id, prefix),
                DisplayName = GetDisplayName(id, prefix),
            });
        }

        SortEntries(entries);
        return entries;
    }

    /// <summary>源版 `get_equippable_entries_for_slot`。</summary>
    public List<ItemStackEntry> GetEquippableEntriesForSlot(string slot)
    {
        var entries = new List<ItemStackEntry>();
        foreach ((string id, string? prefix, int count) in IterStacks())
        {
            ItemDef? item = _catalog.Get(id);
            if (item == null || item.Slot != slot || count <= 0)
                continue;

            bool equipped = (Equipment.TryGetValue(slot, out string? eqId) ? eqId : null) == id &&
                            (EquipmentPrefix.TryGetValue(slot, out string? eqPrefix) ? eqPrefix : null) == prefix;
            entries.Add(new ItemStackEntry
            {
                Id = id,
                Item = item,
                Count = count,
                Prefix = prefix,
                EquippedSlot = equipped ? slot : null,
                DisplayName = GetDisplayName(id, prefix),
            });
        }

        SortEntries(entries);
        return entries;
    }

    /// <summary>源版 `get_sellable_entries`：可卖（sell_price &gt; 0）的栈。</summary>
    public List<ItemStackEntry> GetSellableEntries()
    {
        var entries = new List<ItemStackEntry>();
        foreach ((string id, string? prefix, int count) in IterStacks())
        {
            ItemDef? item = _catalog.Get(id);
            if (item == null || item.SellPrice <= 0 || count <= 0)
                continue;

            entries.Add(new ItemStackEntry
            {
                Id = id,
                Item = item,
                Count = count,
                Prefix = prefix,
                EquippedSlot = GetEquippedSlot(id, prefix),
                DisplayName = GetDisplayName(id, prefix),
                SellPrice = item.SellPrice,
            });
        }

        SortEntries(entries);
        return entries;
    }

    private static void SortEntries(List<ItemStackEntry> entries)
    {
        entries.Sort((a, b) =>
        {
            int byName = string.CompareOrdinal(a.DisplayName, b.DisplayName);
            return byName != 0 ? byName : string.CompareOrdinal(a.Item.Name, b.Item.Name);
        });
    }

    /// <summary>源版 `get_shop_stock`：有购买价格的物品，按名排序。</summary>
    public List<ShopEntry> GetShopStock()
    {
        var stock = _catalog.Items.Values
            .Where(item => item.BuyPrice > 0)
            .Select(item => new ShopEntry { Item = item, BuyPrice = item.BuyPrice })
            .ToList();
        stock.Sort((a, b) => string.CompareOrdinal(a.Item.Name, b.Item.Name));
        return stock;
    }

    /// <summary>源版 `get_shop_stock_grouped`：按物品类型分组（组顺序取商店分类表）。</summary>
    public List<(string ItemType, List<ShopEntry> Entries)> GetShopStockGrouped()
    {
        var groups = new Dictionary<string, List<ShopEntry>>();
        foreach (ShopEntry entry in GetShopStock())
        {
            if (!groups.TryGetValue(entry.Item.ItemType, out List<ShopEntry>? list))
                groups[entry.Item.ItemType] = list = new List<ShopEntry>();
            list.Add(entry);
        }

        var result = new List<(string, List<ShopEntry>)>();
        foreach (string type in _catalog.ShopCategoryOrder)
        {
            if (groups.TryGetValue(type, out List<ShopEntry>? list))
                result.Add((type, list));
        }
        return result;
    }

    /// <summary>源版 `get_c_skill_equipped_id`：当前装备里带 C 技能的那件。</summary>
    public string? GetCSkillEquippedId() =>
        GetEquippedIds().FirstOrDefault(id => _catalog.CSkills.ContainsKey(id));

    /// <summary>源版 `merge_from`：把另一份背包并入本背包（撤离入库用）。</summary>
    public void MergeFrom(ItemInventory other)
    {
        foreach (KeyValuePair<(string Id, string? Prefix), int> kv in other.Stacks)
            AddItem(kv.Key.Id, kv.Value, kv.Key.Prefix);
        AddCoins(other.Coins);
        ClearMissingEquipment();
    }
}
