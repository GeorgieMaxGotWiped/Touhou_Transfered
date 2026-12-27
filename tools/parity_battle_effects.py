#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""S2 战斗内装备效果对拍：源版算一遍，Godot 侧 `BattleEffects` 算一遍。

S1（parity_items.py）验的是「背包 / 装备 / 效果聚合」这层数据；这里是聚合之下的
**消费口径**：判定点缩放、伤害百分比、移速倍率、Bomb 倍率、掉落与金币倍率、
目标类型倍率、关卡开始/结束加成、击杀累积（shadow_damage / 每 50 杀 / 击杀金币）。

公式全部取源版 `menu.py` 里的实际代码（行号见各处注释），不是另写一套：

    hitbox          menu.py:1272   cfg.PLAYER_HITBOX_RADIUS * eff["hitbox_scale"]
    damage_pct      menu.py:2474   eff["damage_pct"] + shadow_damage + (arack/badhealth)
    speed_mult      menu.py:3381   1 + speed_pct + (高速时 high_speed_pct) + (擦弹时 graze_speed_pct)
    bomb_mult       menu.py:2876   1 + bomb_damage_pct / 100
    coin_mult       menu.py:2462   1 + coin_drop_pct / 100
    target_mult     menu.py:3623   小怪 minion / 道中 Boss midboss / 凋零 Boss wither
    stage_start     menu.py:3346   start_lives / start_bombs
    stage_end       menu.py:2120   未失残机 / 失残机 >1 的两条
    kill            menu.py:2535   每 50 杀、击杀金币、shadow_damage 累积

每个 case 都是「一组装备 + 一段击杀序列 + 几个开关（高速/擦弹/失残机次数）」，
输出一组纯数值；两边逐字段比，容差 1e-6。

用法：
    python tools/parity_battle_effects.py previews/checks/battlefx.jsonl
"""

from __future__ import annotations

import json
import os
import sys

from parity_common import use_source


# ---------------------------------------------------------------- 用例定义

# (名字, 装备[(item_id, prefix|None)], 击杀序列, 高速?, 擦弹?, 本关失残机数)
CASES = [
    ("bare", [], [], False, False, 0),
    (
        "heavy_full_set",
        [
            ("heavy_armor_helmet", None),
            ("heavy_armor_chestplate", None),
            ("heavy_armor_leggings", None),
            ("heavy_armor_boots", None),
        ],
        [],
        False,
        False,
        0,
    ),
    (
        "maxor_terminator_ancient",
        [
            ("maxors_boots", None),
            ("terminator", "ancient"),
            ("dark_claymore", "loving"),
        ],
        [("minion", 3)],
        True,
        False,
        1,
    ),
    (
        "lapis_full_set",
        [
            ("lapis_armor_helmet", None),
            ("lapis_armor_chestplate", None),
            ("lapis_armor_leggings", None),
            ("lapis_armor_boots", None),
        ],
        [("minion", 12), ("boss", 1)],
        False,
        False,
        0,
    ),
    (
        "kill_chain_50",
        [
            ("maddox_batphone", None),
            ("shadow_assassin_boots", None),
            ("lapis_armor_chestplate", None),
            ("lapis_armor_leggings", None),
        ],
        [("minion", 49), ("minion", 1), ("minion", 1), ("midboss", 1)],
        False,
        False,
        2,
    ),
    (
        "stage_end_and_50kill",
        [
            ("tarantula_helmet", None),
            ("baby_yeti_pet", None),
            ("necromancer_lord_leggings", None),
            ("maddox_batphone", None),
        ],
        [("minion", 50)],
        False,
        False,
        2,
    ),
    (
        "defense_and_bomb",
        [
            ("bonzos_mask", None),
            ("spider_artifact", None),
            ("hyperion", "necrotic"),
            ("scarfs_studies", None),
            ("tarantula_pet", None),
            ("goldors_helmet", None),
            ("necromancer_lord_leggings", None),
        ],
        [("boss", 1)],
        False,
        True,
        0,
    ),
]


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/checks/battlefx.jsonl"

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.engine import settings as cfg
    from src.systems import item_effects as fx
    from src.systems import item_system as its

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)

    def r6(value):
        if isinstance(value, bool):
            return 1 if value else 0
        return round(float(value), 6)

    rows = [{"kind": "meta", "stage": 1, "cases": len(CASES)}]

    for name, equipped, kills, fast, near_graze, lives_lost in CASES:
        inv = its.ItemInventory()
        for item_id, prefix in equipped:
            inv.add_item(item_id, 1, prefix)
            inv.equip(item_id, prefix)

        eff = fx.aggregate_effects(inv, 1)

        # 源版 menu.py:1272
        hitbox = cfg.PLAYER_HITBOX_RADIUS * eff["hitbox_scale"]

        # 源版 menu.py:3381 _apply_speed_effects：低速不吃 high_speed_pct
        speed_mult = 1.0 + eff["speed_pct"] / 100.0
        # 源版 menu.py:3384 —— 只有**高速**（没按 Shift）时才吃 high_speed_pct
        if fast:
            speed_mult += eff["high_speed_pct"] / 100.0
        if eff["graze_speed_pct"] > 0 and near_graze:
            speed_mult += eff["graze_speed_pct"] / 100.0

        # 源版 menu.py:3623 _target_damage_mult
        target_minion = 1.0 + eff["minion_damage_pct"] / 100.0
        target_midboss = (1.0 + eff["midboss_damage_pct"] / 100.0)
        target_wither = target_midboss * (1.0 + eff["wither_damage_pct"] / 100.0)

        # 源版 menu.py:3346 _apply_stage_start_bonuses
        start_lives = int(eff["start_lives"])
        start_bombs = int(eff["start_bombs"])

        # 源版 menu.py:2120 关卡结束的两条
        end_lives = int(eff["end_no_hit_lives"]) if lives_lost <= 0 else 0
        end_bombs = int(eff["end_no_hit_bombs"]) if lives_lost <= 0 else 0
        if lives_lost > 1:
            end_bombs += int(eff["end_lost_over1_bombs"])

        # 源版 menu.py:2535 _reward_enemy_kill 的数值部分
        shadow = 0.0
        coins = 0
        reward_lives = 0
        reward_bombs = 0
        kill_counter = 0
        for kind, count in kills:
            for _ in range(count):
                kill_counter += 1
                if kill_counter % 50 == 0:
                    if eff["kill50_bombs"]:
                        reward_bombs += 1
                    if eff["kill50_lives"]:
                        reward_lives += 1
                if kind == "boss":
                    shadow += eff["kill_boss_damage_pct"]
                    coins += int(eff["kill_boss_coins"])
                elif kind == "midboss":
                    shadow += eff["kill_boss_damage_pct"]
                    coins += int(eff["kill_midboss_coins"])
                else:
                    shadow += eff["kill_small_damage_pct"]
                    coins += int(eff["kill_small_coins"])

        damage_pct = eff["damage_pct"] + shadow

        rows.append(
            {
                "kind": "case",
                "name": name,
                "equipped": [[item_id, prefix or ""] for item_id, prefix in equipped],
                "kills": [{"kind": kind, "count": count} for kind, count in kills],
                "expect": {
                    "hitbox": r6(hitbox),
                    "damage_pct": r6(damage_pct),
                    "speed_mult": r6(speed_mult),
                    "bomb_mult": r6(1.0 + eff["bomb_damage_pct"] / 100.0),
                    "coin_mult": r6(1.0 + eff["coin_drop_pct"] / 100.0),
                    "drop_mult": r6(eff["drop_rate_mult"]),
                    "epic_mult": r6(eff["epic_drop_rate_mult"]),
                    "target_minion": r6(target_minion),
                    "target_midboss": r6(target_midboss),
                    "target_wither": r6(target_wither),
                    "start_lives": start_lives,
                    "start_bombs": start_bombs,
                    "end_lives": end_lives,
                    "end_bombs": end_bombs,
                    "shadow": r6(shadow),
                    "coins": coins,
                    "reward_lives": reward_lives,
                    "reward_bombs": reward_bombs,
                    "kill_counter": kill_counter,
                    "lives_lost": lives_lost,
                    "fast": 1 if fast else 0,
                    "near_graze": 1 if near_graze else 0,
                },
            }
        )

    with open(out, "w", encoding="utf-8", newline="\n") as fp:
        for row in rows:
            fp.write(json.dumps(row, ensure_ascii=False) + "\n")

    print(f"写出 {len(rows) - 1} 个用例 → {out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
