"""把 GIF 拆成 PNG 帧序列（Godot 不能直接读 GIF）。

源版 `bullet.py::_get_cancel_explosion_frames` 是运行时用 PIL 逐帧解码
`explosion.gif` 再缩放；Godot 侧没有 GIF 解码，所以在这里一次性拆成
`assets/sprites/bullets/explosion_frames/f00.png ...`，运行时按帧号取图。

用法：python tools/extract_gif_frames.py [输入.gif] [输出目录]
"""

import os
import sys

from PIL import Image, ImageSequence


def main() -> int:
    src = sys.argv[1] if len(sys.argv) > 1 else "assets/sprites/bullets/explosion.gif"
    out_dir = sys.argv[2] if len(sys.argv) > 2 else "assets/sprites/bullets/explosion_frames"

    if not os.path.isfile(src):
        print(f"缺少源文件：{src}")
        return 1

    os.makedirs(out_dir, exist_ok=True)
    with Image.open(src) as gif:
        frames = [frame.convert("RGBA") for frame in ImageSequence.Iterator(gif)]
        size = gif.size

    for index, frame in enumerate(frames):
        frame.save(os.path.join(out_dir, f"f{index:02d}.png"))

    print(f"{src} → {out_dir}：{len(frames)} 帧，{size[0]}×{size[1]}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
