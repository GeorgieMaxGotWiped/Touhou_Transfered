#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""仓库 / 背包 / 效果聚合的源版对拍数据（S-03 数据层验收）。

不跑关卡：按一条固定的操作序列（加物品、扣物品、装备、换装、重铸、合并），
每步之后记录一份完整状态快照；Godot 侧 --parity-items 用 `ItemInventory` 重放
同一条序列并逐行比对 —— 指令与期望都在这份 JSONL 里，两边不会各写一套顺序。

快照包含（全部确定性，不含随机）：
    stacks      按 (id, prefix) 排序的分栈
    equipment   六个槽位的 (id, prefix)
    coins
    last        上一步的返回值（True / False / [ok, error]）
    entries     背包条目视图（id / prefix / count / display / equipped）
    forge       锻造页视图（石头与可重铸物品）
    sellable    可卖条目视图
    stats       已装备属性合计
    effects     聚合效果（阶段 1 与阶段 3 各一份）
    data        to_data() 的 JSON（结构与 warehouse.json 一致）

物品定义本身（名字 / 稀有度 / 效果 / 价格 / 掉落表）由 tools/export_items.py 从源版
整表导出，这里只验「背包行为」，避免测试把定义再抄一遍。

用法：
    python tools/parity_items.py <输出.jsonl>
"""

from __future__ import annotations

import json
import os
import sys

from parity_common import use_source


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/checks/items.jsonl"

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.systems import item_effects as fx
    from src.systems import item_system as its

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)

    inv = its.ItemInventory()
    last = None

    def num(value):
        if isinstance(value, bool):
            return 1 if value else 0
        return round(float(value), 6)

    def snap():
        stacks = sorted([[iid, pfx or "", cnt]
                         for (iid, pfx), cnt in inv.stacks.items() if cnt > 0])
        equipment = {}
        for slot in its.EQUIPMENT_SLOTS:
            iid = inv.equipment.get(slot)
            equipment[slot] = [iid or "", (inv.equipment_prefix.get(slot) or "")] if iid else ["", ""]

        entries = [[e["id"], e["prefix"] or "", e["count"],
                    e["display_name"], e["equipped"] or ""]
                   for e in inv.get_inventory_entries()]

        stones, forge_items = inv.get_forge_entries()
        forge = {
            "stones": [[s["id"], s["prefix"] or "", s["count"]] for s in stones],
            "items": [[e["id"], e["prefix"] or "", e["count"], e["cost"],
                       e["display_name"], 1 if e["equipped"] else 0] for e in forge_items],
        }

        sellable = [[e["id"], e["prefix"] or "", e["count"], e["sell_price"]]
                    for e in inv.get_sellable_entries()]

        stats = {k: round(float(v), 6) for k, v in sorted(inv.get_equipped_stats().items())}

        def effects(stage):
            eff = fx.aggregate_effects(inv, stage)
            return {k: num(eff[k]) for k in sorted(eff)}

        result = last
        if isinstance(result, tuple):
            result = [1 if result[0] else 0, result[1] or ""]

        # to_data() 的 inventory 数组在 Python 与 C# 里「删除后重插」的顺序可能不同，
        # 比对前统一按 (id, prefix, count) 排序 —— 只影响比较口径，落盘结构不变
        data = inv.to_data()
        data["inventory"] = sorted(
            [[r["id"], r["prefix"] or "", r["count"]] for r in data["inventory"]],
            key=lambda r: (r[0], r[1], r[2]))

        return {
            "stacks": stacks,
            "equipment": equipment,
            "coins": inv.coins,
            "last": result,
            "entries": entries,
            "forge": forge,
            "sellable": sellable,
            "stats": stats,
            "effects1": effects(1),
            "effects3": effects(3),
            "data": data,
            "c_skill": inv.get_c_skill_equipped_id() or "",
        }

    rows = []

    def dispatch(name, argv):
        """执行一条指令，返回值就是快照里的 last。"""
        if name == "add":
            return inv.add_item(argv[0], argv[1], argv[2] if len(argv) > 2 else None)
        if name == "remove":
            return inv.remove_item(argv[0], argv[1], argv[2] if len(argv) > 2 else None)
        if name == "add_coins":
            return inv.add_coins(argv[0])
        if name == "spend_coins":
            return inv.spend_coins(argv[0])
        if name == "equip":
            ok, err = inv.equip(argv[0], argv[1] if len(argv) > 1 else None)
            return (ok, err)
        if name == "unequip_slot":
            return inv.unequip_slot(argv[0])
        if name == "unequip_item":
            return inv.unequip_item(argv[0])
        if name == "toggle":
            return inv.toggle_equip(argv[0], argv[1] if len(argv) > 1 else None)
        if name == "reforge":
            ok, err = inv.apply_reforge(argv[0], argv[1],
                                        argv[2] if len(argv) > 2 else None)
            return (ok, err)
        if name == "merge":
            other = its.ItemInventory.from_global_data(argv[0])
            inv.merge_from(other)
            return True
        raise SystemExit(f"未知指令：{name}")

    def op(name, *args):
        nonlocal last
        rows.append({"op": name, "args": list(args)})
        last = dispatch(name, list(args))

    def mark(label):
        rows.append({"op": "state", "label": label, "d": snap()})

    mark("空背包")

    # ---- 加物品：无效 id / 数量 0 / 无效前缀都要被吞掉 ----
    op("add", "not_an_item", 3)
    op("add", "aspect_of_the_jerry", 0)
    op("add", "aspect_of_the_jerry", 2, "bogus_prefix")
    mark("无效 id / 数量 0 / 无效前缀")

    op("add", "hyperion", 1)
    op("add", "hyperion", 3, "fabled")
    op("add", "hyperion", 2, "loving")
    op("add", "dragons_claw", 4)
    op("add", "necromancers_brooch", 2)
    op("add", "red_scarf", 3)
    op("add", "precursor_gear", 2)
    op("add", "lapis_armor_helmet", 1)
    op("add", "lapis_armor_chestplate", 1)
    op("add", "lapis_armor_leggings", 1)
    op("add", "lapis_armor_boots", 1)
    op("add", "spirit_bow", 2)
    op("add", "wither_cloak_sword", 1)
    op("add", "skyblock_coin", 5)
    op("add_coins", 5000)
    mark("加物品与金币")

    # ---- 装备：无前缀那份 / 换前缀 / 无槽位物品 / 背包没有的那份 ----
    op("equip", "hyperion", None)
    mark("装备无前缀 hyperion")
    op("equip", "hyperion", "fabled")
    mark("换装成 fabled 那份")
    op("equip", "hyperion", "withered")
    mark("装备一个背包里没有的前缀")
    op("equip", "skyblock_coin", None)
    mark("装备无槽位物品")

    # ---- C 技能互斥：武器槽一件，再装另一部位的 C 技能物品 ----
    op("equip", "spirit_bow", None)
    mark("同槽换装 C 技能武器")
    op("equip", "lapis_armor_helmet", None)
    mark("装普通护甲")
    op("equip", "lapis_armor_chestplate", None)
    op("equip", "lapis_armor_leggings", None)
    op("equip", "lapis_armor_boots", None)
    mark("Lapis 全套（套装效果）")

    # ---- 重铸：钱不够 / 石头不对 / 正常重铸 ----
    op("spend_coins", 999999)
    mark("钱不够的扣款尝试")
    op("reforge", "hyperion", "skyblock_coin", "loving")
    mark("拿非重铸石重铸")
    op("add_coins", 100000)
    op("reforge", "hyperion", "red_scarf", "loving")
    mark("重铸 fabled 那份为 loving")
    op("reforge", "hyperion", "dragons_claw", "fabled")
    mark("重铸已装备的 fabled 那份为 loving")

    # ---- 扣物品：先扣无前缀，再按前缀顺序扣 ----
    op("remove", "hyperion", 1, None)
    mark("扣 1 份 hyperion")
    op("remove", "hyperion", 99, None)
    mark("扣超过持有量")
    op("remove", "dragons_claw", 2, None)
    mark("扣重铸石")

    # ---- 卸下 ----
    op("toggle", "spirit_bow", None)
    mark("toggle 卸下 spirit_bow")
    op("unequip_slot", "boots")
    mark("卸下 boots 槽")
    op("unequip_item", "hyperion")
    mark("按物品卸下 hyperion")

    # ---- 合并另一份背包（撤离入库） ----
    other = its.ItemInventory()
    other.add_item("heavy_armor_helmet", 1)
    other.add_item("heavy_armor_chestplate", 1)
    other.add_item("heavy_armor_leggings", 1)
    other.add_item("heavy_armor_boots", 1)
    other.add_item("terminator", 2, "ancient")
    other.add_coins(700)
    op("merge", other.to_data())
    mark("并入另一份背包")

    op("equip", "heavy_armor_helmet", None)
    op("equip", "heavy_armor_chestplate", None)
    op("equip", "heavy_armor_leggings", None)
    op("equip", "heavy_armor_boots", None)
    op("equip", "terminator", "ancient")
    mark("Heavy 全套 + Ancient 词条（阶段加成）")

    op("unequip_item", "terminator")
    op("equip", "hyperion", "fabled")
    mark("换回武器后再次聚合")

    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "items",
            "operations": len(rows),
            "catalog": "assets/data/items.json",
        }, ensure_ascii=False) + "\n")
        for row in rows:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")

    states = sum(1 for r in rows if r["op"] == "state")
    print(f"已写出 {out}  {len(rows)} 条指令 / {states} 个状态快照")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
