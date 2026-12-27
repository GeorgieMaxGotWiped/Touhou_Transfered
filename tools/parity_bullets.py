#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从源版采一份弹幕运动对拍数据（C2 验收用）。

不跑关卡，直接构造一批覆盖各种行为的子弹（直线 / 加速 / 转向 / 螺旋 /
减速 / 延迟减速 / 朝玩家横移 / 蛇形 / 寿命 / 射线），逐帧记录状态。
Godot 侧 --parity-bullets 用同一份初速与同一串玩家坐标回放并比对。

用法：
    python tools/parity_bullets.py <输出.jsonl> [帧数]
"""

from __future__ import annotations

import json
import math
import os
import sys

from parity_common import use_source


# 每颗：id + 初始参数。刻意覆盖 update() 里每一条分支。
SPECS = [
    {"id": 0, "x": 288, "y": 300, "vx": 2.0, "vy": 0.0},
    {"id": 1, "x": 200, "y": 200, "vx": 0.0, "vy": 2.5},
    {"id": 2, "x": 300, "y": 260, "vx": 1.6, "vy": 1.6},
    {"id": 3, "x": 100, "y": 400, "vx": 1.0, "vy": -0.5, "accel": 0.15},
    {"id": 4, "x": 400, "y": 350, "vx": 0.8, "vy": 0.8, "ax": 1.0, "ay": -0.5},
    {"id": 5, "x": 150, "y": 500, "vx": 2.0, "vy": 0.0, "steer_speed": 0.08},
    {"id": 6, "x": 450, "y": 450, "vx": 1.5, "vy": 0.0, "turn_rate": 0.05},
    {"id": 7, "x": 260, "y": 420, "vx": 2.2, "vy": 0.6, "brake": 0.05, "brake_floor": 0.4},
    {"id": 8, "x": 320, "y": 380, "vx": 2.0, "vy": -0.4, "brake": 0.1, "brake_delay": 30},
    {"id": 9, "x": 220, "y": 330, "vx": 0.0, "vy": 1.8, "aim_x": 3.0, "aim_range": 50.0},
    {"id": 10, "x": 260, "y": 200, "vx": 0.0, "vy": 2.0, "wobble_amp": 3.0,
     "wobble_freq": 0.15, "wobble_phase": 0.5},
    {"id": 11, "x": 350, "y": 250, "vx": 0.0, "vy": 1.0, "lifetime": 40},
    {"id": 12, "x": 180, "y": 280, "vx": 2.4, "vy": 0.0, "turn_rate": -0.08, "accel": 0.05},
    {"id": 13, "x": 380, "y": 300, "vx": 1.2, "vy": 1.2, "steer_speed": 0.04, "accel": 0.08},
    {"id": 14, "x": 240, "y": 460, "vx": 2.0, "vy": 0.0, "brake": 0.2, "brake_floor": 1.0},
    {"id": 15, "x": 300, "y": 420, "vx": 0.0, "vy": 0.0, "ray_length": 100.0, "lifetime": 6},
]


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-bullets.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 300

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.entities.bullet import Bullet

    class Manager:
        """update() 里只用到玩家坐标（追踪 / 朝 x 横移）。"""

        def __init__(self):
            self.player_x = 288.0
            self.player_y = 560.0
            self.enemy_bullets = []

    manager = Manager()

    bullets = []
    for spec in SPECS:
        bullet = Bullet(spec["x"], spec["y"], spec["vx"], spec["vy"], radius=4.0)
        bullet.manager = manager
        for key, value in spec.items():
            if key in ("id", "x", "y", "vx", "vy"):
                continue
            setattr(bullet, key, value)
        bullets.append(bullet)

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "bullet_motion",
            "frames": frames,
            "bullets": SPECS,
            "dt": 1.0 / 60.0,
        }, ensure_ascii=False) + "\n")

        for frame in range(frames):
            # 玩家左右摆动：逼出追踪与朝 x 横移的差异
            manager.player_x = 288.0 + 70.0 * math.sin(frame * 0.02)
            manager.player_y = 560.0

            for bullet in bullets:
                if bullet.alive:
                    bullet.update(1.0 / 60.0)

            alive = [[b_id, round(b.x, 6), round(b.y, 6), round(b.vx, 6), round(b.vy, 6), round(b.angle, 6)]
                     for b_id, b in zip([s["id"] for s in SPECS], bullets) if b.alive]
            f.write(json.dumps({
                "f": frame,
                "px": round(manager.player_x, 6),
                "py": round(manager.player_y, 6),
                "b": alive,
            }) + "\n")

    print(f"已写出 {out}  {frames} 帧  {len(bullets)} 颗弹")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
