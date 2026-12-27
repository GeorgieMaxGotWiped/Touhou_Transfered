#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""把源版的 Skyblock 物品数据整表导出成 JSON（资产层，不是手抄）。

源版 `systems/item_system.py` 里有约 360 件物品定义、14 个 C 技能、5 种重铸前缀、
8 档重铸费、6 面 Boss 奖励池与整套掉落表。手抄进 C# 既容易漏字段，源版改了也对
不上，所以这里直接 import 源模块、按源对象的属性序列化 —— 导出结果与源版同源，
`ItemCatalog` 只管读这张表。

用法：
    python tools/export_items.py                 # 写到 assets/data/items.json
    python tools/export_items.py --check         # 只比对，不写（CI 用）

产物结构（assets/data/items.json）：
    {
      "equipment_slots": [...], "slot_labels": {...}, "slot_to_item_type": {...},
      "item_type_labels": {...}, "shop_category_order": [...], "drop_rates": {...},
      "items": { id: {name, rarity, type, slot, stats, effects, lore,
                      buy_price, sell_price} },
      "c_skills": {...}, "reforge_stones": {...}, "reforges": {...},
      "reforge_costs": {...}, "boss_reward_pools": {...},
      "drop_table": { enemy_type: [ {item_id, chance, conditions} ] }
    }
"""

from __future__ import annotations

import argparse
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "assets", "data", "items.json")
SOURCE = r"D:\pyz\my thingses\Touhou"


def build() -> dict:
    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    if SOURCE not in sys.path:
        sys.path.insert(0, SOURCE)

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.engine import settings as cfg
    from src.systems import item_system as its

    items = {}
    for item_id, item in its.SKYBLOCK_ITEMS.items():
        items[item_id] = {
            "name": item.name,
            "rarity": item.rarity,
            "type": item.item_type,
            "slot": item.slot,
            "stats": dict(item.stats or {}),
            "effects": dict(item.effects or {}),
            "lore": list(item.lore or []),
            "buy_price": int(item.buy_price),
            "sell_price": int(item.sell_price),
        }

    manager = its.ItemDropManager()
    its.init_default_drop_table(manager)
    for stage in range(1, 7):
        its.init_stage_drop_table(manager, stage)

    return {
        "equipment_slots": list(its.EQUIPMENT_SLOTS),
        "slot_labels": dict(its.SLOT_LABELS),
        "slot_to_item_type": dict(its.SLOT_TO_ITEM_TYPE),
        "item_type_labels": dict(its.ITEM_TYPE_LABELS),
        "shop_category_order": list(its.SHOP_CATEGORY_ORDER),
        "drop_rates": dict(cfg.DROP_RATES),
        "items": items,
        "c_skills": dict(its.C_SKILLS),
        "reforge_stones": dict(its.REFORGE_STONES),
        "reforges": dict(its.REFORGES),
        "reforge_costs": dict(its.REFORGE_COSTS),
        "boss_reward_pools": {str(k): list(v)
                              for k, v in its.BOSS_REWARD_POOLS.items()},
        "drop_table": manager.drop_table,
    }


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true",
                        help="只比对现有 items.json 是否与源版一致")
    args = parser.parse_args()

    data = build()
    text = json.dumps(data, ensure_ascii=False, indent=2, sort_keys=True) + "\n"

    if args.check:
        if not os.path.exists(OUT):
            print("缺少 assets/data/items.json，请先不带 --check 跑一次")
            return 1
        with open(OUT, "r", encoding="utf-8") as f:
            current = f.read()
        if current != text:
            print("assets/data/items.json 与源版不一致，请重新导出")
            return 1
        print(f"一致：{len(data['items'])} 件物品 / "
              f"{sum(len(v) for v in data['drop_table'].values())} 条掉落")
        return 0

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"已写出 {OUT}：{len(data['items'])} 件物品 / "
          f"{len(data['drop_table'])} 类敌人 / "
          f"{sum(len(v) for v in data['drop_table'].values())} 条掉落")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
