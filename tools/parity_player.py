#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从源版采一份自机移动的对拍数据（C1 验收用）。

用法：
    python tools/parity_player.py <输出.jsonl> [帧数]

每帧写一行：输入（方向位 + 低速）、源版跑出来的自机状态。
Godot 侧用 --parity-player <jsonl> 回放同样的输入并逐帧比对。

脚本化输入按 60 帧一段轮转，覆盖：八方向、斜向 0.707、低速、边界夹紧、松键停住。
"""

from __future__ import annotations

import json
import os
import sys

from parity_common import use_source


# (方向位, 是否低速)：每 60 帧一段
SEGMENTS = [
    ("R", False),   # 0
    ("RD", False),  # 1 斜向
    ("D", True),    # 2 低速
    ("LU", True),   # 3 低速斜向
    ("L", False),   # 4 一路向左撞左边界
    ("U", False),   # 5 一路向上撞上边界
    ("RU", False),  # 6
    ("D", False),   # 7
    ("LD", True),   # 8
    ("", False),    # 9 松键：每帧速度归零
]


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-player.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 600

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.engine import settings as cfg
    from src.entities.player import Player

    cfg.set_player_character("mage")
    player = Player(288.0, 560.0)

    key_map = {"L": pygame.K_LEFT, "R": pygame.K_RIGHT, "U": pygame.K_UP, "D": pygame.K_DOWN}

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "player_move",
            "frames": frames,
            "start": [player.x, player.y],
            "character": "mage",
            "speed_normal": cfg.player_speed_normal(),
            "speed_focused": cfg.player_speed_focused(),
            "play_area": [cfg.PLAY_AREA_LEFT, cfg.PLAY_AREA_TOP,
                          cfg.PLAY_AREA_RIGHT, cfg.PLAY_AREA_BOTTOM],
            "hitbox": cfg.PLAYER_HITBOX_RADIUS,
            "graze": cfg.PLAYER_GRAZE_RADIUS,
            "shoot_cooldown": cfg.PLAYER_SHOOT_COOLDOWN,
        }, ensure_ascii=False) + "\n")

        for frame in range(frames):
            keys, focused = SEGMENTS[(frame // 60) % len(SEGMENTS)]
            held = {}
            for ch in keys:
                held[key_map[ch]] = True
            if focused:
                held[pygame.K_LSHIFT] = True

            player.handle_input({}, held, {})
            player.update(1.0 / 60.0)

            f.write(json.dumps({
                "f": frame,
                "k": keys,
                "s": focused,
                "x": round(player.x, 6),
                "y": round(player.y, 6),
                "vx": round(player.vx, 6),
                "vy": round(player.vy, 6),
                "cd": player.shoot_cooldown,
                "inv": player.invincible,
            }) + "\n")

    print(f"已写出 {out}  {frames} 帧  起始 ({player.x:.2f}, {player.y:.2f})  "
          f"高速 {cfg.player_speed_normal()} 低速 {cfg.player_speed_focused()}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
