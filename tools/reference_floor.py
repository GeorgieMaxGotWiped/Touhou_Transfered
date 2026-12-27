#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""用源项目的伪 3D 背景实现渲一张参考图，供 Godot shader 做像素对拍。

用法：
    python tools/reference_floor.py <输出.png> [scroll]

原理：直接 import 源项目的 src.engine.pseudo3d，用同一个 Pseudo3DFloor
在离屏 Surface 上画战斗区（576×670），固定 scroll，存 PNG。
之后拿 Godot 版同 scroll 的截图做 diff，判断迁移是否等价。
"""

from __future__ import annotations

import os
import sys

SOURCE = r"D:\pyz\my thingses\Touhou"
WIDTH, HEIGHT = 576, 670


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m1/ref-floor.png"
    scroll = float(sys.argv[2]) if len(sys.argv) > 2 else 0.0

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    sys.path.insert(0, SOURCE)

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.engine import pseudo3d, settings as cfg

    floor = pseudo3d.Pseudo3DFloor(
        cfg.STAGE1_FLOOR, WIDTH, HEIGHT,
        bg_color=(8, 8, 24),
        wall_texture_path=cfg.STAGE1_WALL,
        scale=1,
    )
    floor.scroll = scroll % floor._scroll_period

    surface = pygame.Surface((WIDTH, HEIGHT)).convert()
    surface.fill((8, 8, 24))
    floor.draw(surface, 0, 0)

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)
    pygame.image.save(surface, out)

    if "--dump-tiles" in sys.argv:
        tile_dir = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                                "assets", "_generated", "tiles")
        os.makedirs(tile_dir, exist_ok=True)
        pygame.image.save(floor.tile, os.path.join(tile_dir, "stage1_floor.png"))
        pygame.image.save(floor.wall_tile, os.path.join(tile_dir, "stage1_wall.png"))
        print(f"接缝修复后的 tile 已导出：{tile_dir}")

    print(f"参考图 {out}  {WIDTH}x{HEIGHT}  scroll={floor.scroll:g}  "
          f"period={floor._scroll_period}  tile={floor.tile_w}x{floor.tile_h}  wall={floor.wall_w}x{floor.wall_h}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
