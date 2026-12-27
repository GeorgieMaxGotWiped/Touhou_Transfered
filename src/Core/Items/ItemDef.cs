using System;
using System.Collections.Generic;
using System.Linq;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// 物品效果里的一个值：源版 effects 字典同时放数值与布尔（`terminator` /
/// `reforge_ancient_stage_pct` 等），`_merge` 靠 `isinstance(value, bool)` 分流。
/// C# 里用一个显式区分「布尔 / 数值」的小结构，搬运时不用给每个键记类型。
/// </summary>
public readonly struct EffectValue
{
    public readonly double Number;
    public readonly bool Flag;
    public readonly bool IsBool;

    private EffectValue(double number, bool flag, bool isBool)
    {
        Number = number;
        Flag = flag;
        IsBool = isBool;
    }

    public static EffectValue Of(double value) => new(value, value != 0.0, false);
    public static EffectValue Of(bool value) => new(value ? 1.0 : 0.0, value, true);

    public static implicit operator EffectValue(double value) => Of(value);
    public static implicit operator EffectValue(bool value) => Of(value);

    public override string ToString() => IsBool ? Flag.ToString() : Number.ToString("0.###");
}

/// <summary>
/// 一件 Skyblock 物品，逐字段对齐源版 `item_system.SkyblockItem`。
///
/// `Lore` 在源版里是「没写就按 effects 自动生成」（`build_lore`），导出 JSON 时已经
/// 是生成后的结果，所以这里只保存最终文本 —— 界面看到什么就是什么。
/// </summary>
public sealed class ItemDef
{
    public string Id = string.Empty;
    public string Name = string.Empty;

    /// <summary>COMMON / UNCOMMON / RARE / EPIC / LEGENDARY / MYTHIC / DIVINE / SPECIAL。</summary>
    public string Rarity = "COMMON";

    /// <summary>weapon / armor / accessory / consumable / material / reforge_stone。</summary>
    public string ItemType = "material";

    /// <summary>装备槽；null = 不可装备。</summary>
    public string? Slot;

    public Dictionary<string, double> Stats = new();
    public Dictionary<string, EffectValue> Effects = new();
    public List<string> Lore = new();

    public int BuyPrice;
    public int SellPrice;

    public bool IsEquippable => Slot is not null && ItemCatalog.EquipmentSlots.Contains(Slot);

    /// <summary>源版 `can_reforge`：武器 / 护甲可以打重铸前缀。</summary>
    public bool CanReForge => ItemType is "weapon" or "armor";

    /// <summary>源版 `rarity_display` = `rarity.capitalize()`。</summary>
    public string RarityDisplay =>
        Rarity.Length == 0 ? Rarity : char.ToUpperInvariant(Rarity[0]) + Rarity[1..].ToLowerInvariant();

    /// <summary>源版 `stat_text`：`"k: v  k: v"`（两个空格分隔）。</summary>
    public string StatText =>
        Stats.Count == 0 ? string.Empty : string.Join("  ", Stats.Select(kv => $"{kv.Key}: {kv.Value:0.###}"));

    public override string ToString() => $"[{Rarity}] {Name}";
}

/// <summary>源版 `C_SKILLS` 的一项：C 技能名与每面可用的次数。</summary>
public sealed class CSkillDef
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public int PerStage = 1;
    public string Desc = string.Empty;
}

/// <summary>源版 `REFORGES` 的一项：前缀英文名 / 中文标签 / 效果 / 说明。</summary>
public sealed class ReforgeDef
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Label = string.Empty;
    public Dictionary<string, EffectValue> Effects = new();
    public Dictionary<string, double> Stats = new();
    public List<string> Lore = new();
}

/// <summary>掉落表的一条：源版 `ItemDropManager.register_drop` 的一次调用。</summary>
public sealed class DropEntry
{
    public string ItemId = string.Empty;
    public double Chance;
    public Dictionary<string, double> Conditions = new();
}
