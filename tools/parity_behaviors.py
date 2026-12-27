#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从源版采一份「特殊行为弹」对拍数据（C2 后半段验收用）。

覆盖 Bullet.update 里那些不靠初速就能验的分支：
  分裂（扇形 / 整圈）· 分裂转持续发射核心 · 常驻发射器（含向下扫）
  · 公转脱离（含"只在战斗区内脱离"）· 飞行激光离场 · 寿命到期自爆

与 parity_bullets.py 的区别：这份走真正的 BulletManager.update（含列表压缩、
视觉预算、_update_bullet_batch 的快慢分流），所以连"新生成的弹这一帧不动"
这种时序细节也一起验。

用法：
    python tools/parity_behaviors.py <输出.jsonl> [帧数]
"""

from __future__ import annotations

import json
import math
import os
import sys

from parity_common import use_source


# 每条种子只写「与默认不同」的字段；两侧共用同一份构造口径。
SEEDS = [
    # 0 扇形分裂：自机狙，5 发
    {"id": 0, "x": 250.0, "y": 300.0, "vx": 0.0, "vy": 1.2,
     "split": {"timer": 30, "aimed": True, "count": 5, "spread": 0.35,
               "speed": 2.4, "type": "rice", "radius": 2.5}},
    # 1 整圈分裂：固定基准角
    {"id": 1, "x": 300.0, "y": 250.0, "vx": 0.0, "vy": 0.8,
     "split": {"timer": 20, "aimed": False, "base_angle": 0.3, "ring": True,
               "count": 8, "speed": 1.9, "type": "circle", "radius": 3.0}},
    # 2 分裂但基准角缺省 → 用当前飞行方向
    {"id": 2, "x": 200.0, "y": 220.0, "vx": 1.4, "vy": 0.9,
     "split": {"timer": 15, "aimed": False, "count": 3, "spread": 0.5,
               "speed": 1.6, "type": "arrow", "radius": 3.0}},
    # 3 分裂成持续发射核心（不给 emit 参数 → 验源版 stream 的默认值）
    {"id": 3, "x": 288.0, "y": 180.0, "vx": 0.0, "vy": 0.6,
     "split": {"timer": 12, "stream": True, "duration": 40,
               "core_radius": 6.0}},
    # 4 常驻发射器：四臂螺旋
    {"id": 4, "x": 288.0, "y": 120.0, "vx": 0.0, "vy": 0.0,
     "emit": {"duration": 30, "interval": 3, "count": 2, "angle_step": 0.2,
              "group_count": 3, "group_spread": 0.45, "base_angle": 0.0,
              "speed": 1.2, "type": "knife", "radius": 2.3,
              "child_accel": 0.024, "child_lifetime": 200}},
    # 5 常驻发射器：向下扫（弹只从下半圈出发）
    {"id": 5, "x": 380.0, "y": 150.0, "vx": 0.0, "vy": 0.0,
     "emit": {"duration": 24, "interval": 2, "downward": True,
              "sweep_amp": 0.58, "sweep_speed": 0.055, "group_count": 2,
              "group_spread": 0.3, "speed": 1.5, "type": "rice", "radius": 2.5}},
    # 6 公转脱离：不留场（半径到 60 就切线飞出）
    {"id": 6, "x": 288.0, "y": 400.0, "vx": 0.0, "vy": 0.0,
     "orbit": {"center": [288.0, 400.0], "radius": 20.0, "angle": 0.0,
               "speed": 0.05, "grow": 0.8, "break": 60.0, "break_speed": 1.8}},
    # 7 公转脱离：只在战斗区内脱离（上方那圈先留在环上绕回来）
    {"id": 7, "x": 288.0, "y": 300.0, "vx": 0.0, "vy": 0.0,
     "orbit": {"center": [288.0, 300.0], "radius": 20.0,
               "angle": -math.pi / 2, "speed": 0.04, "grow": 1.2,
               "break": 50.0, "break_speed": 2.0, "in_field": True}},
    # 8 飞行激光：从屏外入场穿到另一侧
    {"id": 8, "laser": {"x": 288.0, "y": 560.0, "angle": -math.pi / 2,
                        "speed": 6.0, "radius": 3.0}},
    # 9 飞行激光：斜穿
    {"id": 9, "laser": {"x": 120.0, "y": 600.0, "angle": -1.1,
                        "speed": 4.5, "radius": 3.0}},
    # 10 寿命到期自爆（进消弹动画而不是立刻消失）
    {"id": 10, "x": 340.0, "y": 320.0, "vx": 0.6, "vy": 0.6,
     "lifetime": 20, "explode_on_expire": True},
    # 11 普通弹做对照：同屏被消弹预算影响时仍按原速度走
    {"id": 11, "x": 150.0, "y": 350.0, "vx": 1.0, "vy": 1.0},
]


def _apply_kind(bullet, kind_name, radius):
    """按名字设弹种与半径（源版构造时就决定判定半径）。"""
    from src.entities import bullet as bm

    kinds = {
        "circle": bm.Bullet.TYPE_CIRCLE,
        "rice": bm.Bullet.TYPE_RICE,
        "arrow": bm.Bullet.TYPE_ARROW,
        "big": bm.Bullet.TYPE_BIG,
        "big_orb": bm.Bullet.TYPE_BIG_ORB,
        "knife": bm.Bullet.TYPE_KNIFE,
        "beam": bm.Bullet.TYPE_BEAM,
        "laser": bm.Bullet.TYPE_LASER,
    }
    bullet.bullet_type = kinds[kind_name]
    bullet.radius = radius * 1.5   # 源版敌弹半径进构造后乘 TH08_SCALE


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-behaviors.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 120

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.entities import bullet as bm

    manager = bm.BulletManager()
    manager.player_x = 288.0
    manager.player_y = 560.0

    for seed in SEEDS:
        if "laser" in seed:
            laser = seed["laser"]
            b = bm.create_traveling_laser(
                laser["x"], laser["y"], laser["angle"],
                speed=laser.get("speed", 6.0), radius=laser.get("radius", 3.0))
            manager.add_enemy_bullet(b)
            continue

        b = bm.Bullet(seed["x"], seed["y"], seed["vx"], seed["vy"], radius=3.0)
        b.manager = manager
        if "lifetime" in seed:
            b.lifetime = int(seed["lifetime"])
        if seed.get("explode_on_expire"):
            b.explode_on_expire = True

        if "split" in seed:
            spec = seed["split"]
            if "type" in spec:
                _apply_kind(b, spec["type"], float(spec.get("radius", 3.0)))
            b.split_spec = dict(spec)
        if "emit" in seed:
            spec = seed["emit"]
            if "type" in spec:
                _apply_kind(b, spec["type"], float(spec.get("radius", 3.0)))
            b.emit_spec = dict(spec)
        if "orbit" in seed:
            spec = seed["orbit"]
            b.orbit_center = (spec["center"][0], spec["center"][1])
            b.orbit_radius = spec["radius"]
            b.orbit_angle = spec["angle"]
            b.orbit_speed = spec["speed"]
            b.orbit_grow = spec["grow"]
            b.orbit_break = spec["break"]
            b.orbit_break_speed = spec["break_speed"]
            b.orbit_break_in_field = bool(spec.get("in_field", False))

        manager.add_enemy_bullet(b)

    dt = 1.0 / 60.0
    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "bullet_behaviors",
            "frames": frames,
            "dt": dt,
            "seeds": SEEDS,
        }, ensure_ascii=False) + "\n")

        for frame in range(frames):
            manager.player_x = 288.0 + 64.0 * math.sin(frame * 0.03)
            manager.player_y = 560.0

            manager.update(dt, manager.player_x, manager.player_y)

            rows = [[round(b.x, 6), round(b.y, 6), round(b.vx, 6), round(b.vy, 6),
                     round(b.angle, 6), int(b.cancel_timer)]
                    for b in manager.enemy_bullets if b.alive]
            f.write(json.dumps({
                "f": frame,
                "px": round(manager.player_x, 6),
                "py": round(manager.player_y, 6),
                "n": len(rows),
                "b": rows,
            }) + "\n")

    print(f"已写出 {out}  {frames} 帧  {len(SEEDS)} 条种子")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
