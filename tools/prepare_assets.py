#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""把源项目里的 GIF 动画素材转成 PNG 帧序列。

Godot 不能直接播放 GIF，而本作的 Bat / explosion / firework / 关卡龙与 Boss 贴图
都是 GIF 动画，所以离线转成「帧目录 + index.json」。转换是幂等的：目标帧已存在且
比源文件新就跳过。

用法：
    python tools/prepare_assets.py                # 转换 assets/ 下所有 GIF
    python tools/prepare_assets.py --force        # 强制重转

产物：
    assets/_generated/gif/<相对路径>/frame_000.png ...
    assets/_generated/gif/<相对路径>/index.json
        { "source": "...", "width": w, "height": h, "loop": 0,
          "frames": [ { "file": "frame_000.png", "duration_ms": 50 }, ... ] }
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "assets")
OUT_ROOT = os.path.join(ASSETS, "_generated", "gif")


def find_gifs(base: str) -> list[str]:
    found = []
    for dirpath, _dirnames, filenames in os.walk(base):
        # 跳过转换产物目录，避免把生成物里的图再处理一遍
        if os.path.abspath(dirpath).startswith(os.path.abspath(OUT_ROOT)):
            continue
        for name in filenames:
            if name.lower().endswith(".gif"):
                found.append(os.path.join(dirpath, name))
    return sorted(found)


def safe_name(rel: str) -> str:
    """相对路径 → 输出目录名（保留层级，去掉扩展名，非法字符替换为下划线）"""
    stem = os.path.splitext(rel)[0]
    parts = [re.sub(r"[^0-9A-Za-z_.\-]+", "_", p) for p in stem.split(os.sep)]
    return os.path.join(OUT_ROOT, *parts)


def convert(path: str, force: bool) -> tuple[int, str]:
    from PIL import Image  # 延迟导入：没装 Pillow 时给出更清楚的报错

    rel = os.path.relpath(path, ASSETS)
    out_dir = safe_name(rel)
    index_path = os.path.join(out_dir, "index.json")

    if not force and os.path.exists(index_path) and os.path.getmtime(index_path) >= os.path.getmtime(path):
        return 0, rel

    os.makedirs(out_dir, exist_ok=True)
    for stale in os.listdir(out_dir):
        if stale.startswith("frame_") or stale == "index.json":
            os.remove(os.path.join(out_dir, stale))

    frames = []
    with Image.open(path) as gif:
        width, height = gif.size
        loop = int(gif.info.get("loop", 0) or 0)
        count = getattr(gif, "n_frames", 1)

        for i in range(count):
            gif.seek(i)
            duration = int(gif.info.get("duration", 100) or 100)
            # P 模式要按调色板 + 透明色转成 RGBA，否则会出现整块黑底
            frame = gif.convert("RGBA")
            name = f"frame_{i:03d}.png"
            frame.save(os.path.join(out_dir, name), "PNG", optimize=True)
            frames.append({"file": name, "duration_ms": duration})

    meta = {"source": rel.replace(os.sep, "/"), "width": width, "height": height,
            "loop": loop, "frames": frames}
    with open(index_path, "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)

    return count, rel


ITEMS_DIR = os.path.join(ASSETS, "items")
OUT_ITEMS = os.path.join(ASSETS, "_generated", "items")


def flatten_apng_icons(force: bool = False) -> int:
    """把 `assets/items` 里「扩展名是 png、内容却不是标准 PNG」的图标重写成真 PNG。

    实测源版图标混了两类冒名文件：
      · 文件头是 RIFF/WebP（VP8L / VP8X）—— Godot 按扩展名走 PNG 驱动，直接
        报 ERR_FILE_CORRUPT；
      · 带 acTL 的 APNG（哪怕只有 1 帧）—— 同样读不了。
    源版 pygame.image.load 只看内容、取首帧，所以这些图在源版里就是静态的；
    这里统一转成 RGBA 首帧写到 assets/_generated/items/<同名>.png，界面优先读这份。
    """
    from PIL import Image

    if not os.path.isdir(ITEMS_DIR):
        return 0

    os.makedirs(OUT_ITEMS, exist_ok=True)
    made = 0
    for name in sorted(os.listdir(ITEMS_DIR)):
        if not name.lower().endswith(".png"):
            continue
        src = os.path.join(ITEMS_DIR, name)
        dst = os.path.join(OUT_ITEMS, name)
        if not force and os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
            continue
        try:
            # 只看内容：不是标准 PNG（WebP 冒名）或带 acTL（APNG）都要重写
            with open(src, "rb") as f:
                data = f.read()
            if data[:8] == b"\x89PNG\r\n\x1a\n" and b"acTL" not in data:
                continue
            with Image.open(src) as img:
                img.seek(0)
                img.convert("RGBA").save(dst, "PNG", optimize=True)
                made += 1
                print(f"  [图标] {os.path.relpath(dst, ROOT)}")
        except Exception as exc:
            print(f"  [失败] {name}: {exc}", file=sys.stderr)
    return made


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--force", action="store_true", help="已转换过的也重转")
    args = parser.parse_args()

    if not os.path.isdir(ASSETS):
        print(f"找不到素材目录：{ASSETS}", file=sys.stderr)
        return 1

    gifs = find_gifs(ASSETS)
    total = 0
    if gifs:
        print(f"共 {len(gifs)} 个 GIF → {os.path.relpath(OUT_ROOT, ROOT)}")
        for path in gifs:
            try:
                count, rel = convert(path, args.force)
            except Exception as exc:  # 单个文件失败不该中断整批
                print(f"  [失败] {rel if 'rel' in dir() else path}: {exc}", file=sys.stderr)
                continue
            total += count
            print(f"  [{'跳过' if count == 0 else '转换'}] {rel}" + ("" if count == 0 else f"  {count} 帧"))
    else:
        print("没有找到 GIF")

    total += make_gif_png_twins()

    print("物品图标：非标准 PNG（WebP / APNG）→ 静态首帧")
    total += flatten_apng_icons(args.force)

    print(f"完成，共写出 {total} 帧")
    return 0


def make_gif_png_twins() -> int:
    """给每个 GIF 生成同名的「第一帧 PNG」副本。

    Godot 的 Image 解不了 GIF，而子弹贴图（Bat.gif / firework.gif）只需要静态
    一帧 —— AssetLibrary.LoadTexture 对 .gif 解码失败时会自动回退到同名 .png。
    源版这些贴图靠 colorkey 抠底（bullet.py 的 _strip_colorkey_matte），
    这里把 colorkey 直接烘成 alpha 通道，否则会带着一块纯色底出现。
    """
    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))   # convert/convert_alpha 需要一个显示模式
    made = 0
    for path in find_gifs(ASSETS):
        twin = os.path.splitext(path)[0] + ".png"
        try:
            frame = pygame.image.load(path).convert()
            key = frame.get_at((0, 0))
            frame.set_colorkey(key)
            out = pygame.Surface(frame.get_size(), pygame.SRCALPHA)
            out.blit(frame, (0, 0))
            pygame.image.save(out, twin)
            made += 1
            print(f"  [PNG] {os.path.relpath(twin, ROOT)}")
        except Exception as exc:
            print(f"  [失败] {path}: {exc}", file=sys.stderr)

    return made


if __name__ == "__main__":
    raise SystemExit(main())
