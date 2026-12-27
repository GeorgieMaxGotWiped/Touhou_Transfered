#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""用源项目的多层滚动背景渲一张参考图，供 Godot 版做对拍。

用法：
    python tools/reference_layered.py <输出.png> <elapsed 秒>

第 1 面是 4 层（bg1..bg4），速度 14/34/66/22 px/s，横移 2/4/6/3，
相位 0/1.4/3.0/4.6，第四层 alpha=84；overscan 36。
"""

from __future__ import annotations

import os
import sys

SOURCE = r"D:\pyz\my thingses\Touhou"
WIDTH, HEIGHT = 576, 670
OVERSCAN = 36


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/ref-layered.png"
    elapsed = float(sys.argv[2]) if len(sys.argv) > 2 else 0.0

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    sys.path.insert(0, SOURCE)

    import pygame

    pygame.init()
    pygame.display.set_mode((960, 720))

    from src.engine import settings as cfg
    from src.engine.layered2d import Layered2DBackground
    from src.engine.painter import Painter

    stage1_bg = os.path.join(cfg.BACKGROUNDS_DIR, "stage1")
    background = Layered2DBackground(
        [
            {"path": os.path.join(stage1_bg, "bg1.png"), "speed": 14.0, "sway": 2.0, "sway_rate": 0.08},
            {"path": os.path.join(stage1_bg, "bg2.png"), "speed": 34.0, "sway": 4.0, "sway_rate": 0.11, "phase": 1.4},
            {"path": os.path.join(stage1_bg, "bg3.png"), "speed": 66.0, "sway": 6.0, "sway_rate": 0.13, "phase": 3.0},
            {"path": os.path.join(stage1_bg, "bg4.png"), "speed": 22.0, "sway": 3.0, "sway_rate": 0.07, "phase": 4.6, "alpha": 84},
        ],
        WIDTH, HEIGHT, bg_color=(8, 11, 12),
    )
    background.set_scale(1)

    # 直接把时间摆到指定时刻：源版逐帧累加 speed*dt，固定步长下等于 speed*elapsed
    background._elapsed = elapsed
    background._scrolls = [layer["speed"] * elapsed for layer in background._layers]

    screen = Painter.create((960, 720))
    screen.hires_factor = 1
    background.draw(screen, 50, 25)

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)
    frame = screen.subsurface((50, 25, WIDTH, HEIGHT)).copy()
    pygame.image.save(frame, out)
    print(f"参考图 {out}  {WIDTH}x{HEIGHT}  elapsed={elapsed:g}s  层数={len(background._layers)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
