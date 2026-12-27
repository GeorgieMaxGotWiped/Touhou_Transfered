#!/usr/bin/env python3
"""生成第三面「地下墓穴 ~ The Catacombs Floor 1」开场标题与曲名贴图（576x670 RGBA）。"""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]
FONT_EN = str(ROOT / "resources" / "fonts" / "font1.ttf")
FONT_ZH = str(ROOT / "resources" / "fonts" / "font2.otf")
OUT_DIR = ROOT / "assets" / "titles"

W, H = 576, 670


def load_font(path: str, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(path, size)


def draw_outlined_text(
    img: Image.Image,
    pos: tuple[int, int],
    text: str,
    font: ImageFont.FreeTypeFont,
    fill: tuple[int, int, int, int],
    stroke_color: tuple[int, int, int, int],
    stroke_width: int = 2,
    anchor: str = "mm",
    glow_color: tuple[int, int, int, int] | None = None,
    glow_radius: int = 4,
) -> None:
    if glow_color is not None:
        glow_layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
        gd = ImageDraw.Draw(glow_layer)
        gd.text(pos, text, font=font, fill=glow_color, anchor=anchor,
                stroke_width=stroke_width + 2, stroke_fill=glow_color)
        glow_layer = glow_layer.filter(ImageFilter.GaussianBlur(glow_radius))
        img.alpha_composite(glow_layer)

    draw = ImageDraw.Draw(img)
    draw.text(
        pos,
        text,
        font=font,
        fill=fill,
        anchor=anchor,
        stroke_width=stroke_width,
        stroke_fill=stroke_color,
    )


def draw_diamond(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int,
                 fill: tuple[int, int, int, int], outline: tuple[int, int, int, int] | None = None) -> None:
    pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    draw.polygon(pts, fill=fill, outline=outline)


def draw_watcher_eye_emblem(img: Image.Image, cx: int, cy: int) -> None:
    """绘制像素感守望者幽瞳与骨环纹章。"""
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for r, a in ((64, 34), (48, 58), (32, 88), (18, 125)):
        gd.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(64, 218, 224, a))
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(glow)

    draw = ImageDraw.Draw(img)
    # 骨金外八角菱框
    outer = [(cx, cy - 42), (cx + 46, cy), (cx, cy + 42), (cx - 46, cy)]
    draw.polygon(outer, fill=(22, 26, 36, 230), outline=(228, 212, 162, 240))
    # 幽青眼廓
    draw.ellipse((cx - 32, cy - 22, cx + 32, cy + 22), fill=(30, 56, 72, 245), outline=(88, 234, 238, 240))
    draw.ellipse((cx - 21, cy - 18, cx + 21, cy + 18), fill=(46, 206, 218, 255))
    # 绯红眼瞳核心
    draw.ellipse((cx - 12, cy - 12, cx + 12, cy + 12), fill=(224, 64, 78, 255), outline=(248, 224, 168, 240))
    draw.ellipse((cx - 6, cy - 6, cx + 6, cy + 6), fill=(24, 18, 28, 255))
    draw.rectangle((cx - 3, cy - 4, cx - 1, cy - 2), fill=(240, 250, 255, 235))

    # 两侧悬浮幽火骨片
    for sx, sy, sr in ((-64, -4, 5), (-82, 12, 4), (64, -4, 5), (82, 12, 4), (-50, 26, 4), (50, 26, 4)):
        draw_diamond(draw, cx + sx, cy + sy, sr, (82, 228, 232, 215), (234, 222, 184, 225))


def build_stage3_title() -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    font_tag = load_font(FONT_EN, 22)
    font_main = load_font(FONT_ZH, 56)
    font_sub = load_font(FONT_EN, 27)
    font_poetic = load_font(FONT_ZH, 20)

    draw_outlined_text(
        img, (W // 2, 168), "STAGE  3", font_tag,
        fill=(158, 244, 236, 255),
        stroke_color=(16, 26, 36, 245),
        stroke_width=2,
        glow_color=(58, 198, 210, 120),
        glow_radius=4,
    )

    line_y = 194
    draw.rectangle((116, line_y, W - 116, line_y + 2), fill=(226, 206, 146, 225))
    draw.rectangle((136, line_y + 4, W - 136, line_y + 5), fill=(72, 220, 214, 195))
    draw_diamond(draw, 112, line_y + 1, 5, (158, 244, 236, 245), (18, 28, 38, 240))
    draw_diamond(draw, W - 112, line_y + 1, 5, (158, 244, 236, 245), (18, 28, 38, 240))

    draw_outlined_text(
        img, (W // 2, 248), "地下墓穴", font_main,
        fill=(238, 250, 248, 255),
        stroke_color=(16, 24, 34, 255),
        stroke_width=3,
        glow_color=(64, 212, 208, 145),
        glow_radius=6,
    )

    draw_outlined_text(
        img, (W // 2, 314), "The Catacombs Floor 1", font_sub,
        fill=(242, 222, 152, 255),
        stroke_color=(18, 22, 34, 250),
        stroke_width=2,
        glow_color=(196, 154, 68, 115),
        glow_radius=4,
    )

    draw_outlined_text(
        img, (W // 2, 356), "回荡亡灵低语的幽暗长廊", font_poetic,
        fill=(194, 232, 228, 245),
        stroke_color=(14, 20, 30, 245),
        stroke_width=2,
    )

    draw_watcher_eye_emblem(img, W // 2, 444)
    return img


def draw_pixel_note(draw: ImageDraw.ImageDraw, x: int, y: int,
                    fill: tuple[int, int, int, int],
                    outline: tuple[int, int, int, int]) -> None:
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            draw.rectangle((x + 4 + dx, y + 1 + dy, x + 6 + dx, y + 12 + dy), fill=outline)
            draw.rectangle((x + 6 + dx, y + 1 + dy, x + 11 + dx, y + 3 + dy), fill=outline)
            draw.rectangle((x + 9 + dx, y + 3 + dy, x + 11 + dx, y + 5 + dy), fill=outline)
            draw.ellipse((x + dx, y + 8 + dy, x + 6 + dx, y + 14 + dy), fill=outline)
    draw.rectangle((x + 4, y + 1, x + 6, y + 12), fill=fill)
    draw.rectangle((x + 6, y + 1, x + 11, y + 3), fill=fill)
    draw.rectangle((x + 9, y + 3, x + 11, y + 5), fill=fill)
    draw.ellipse((x, y + 8, x + 6, y + 14), fill=fill)


def build_bgm_banner(
    zh_text: str,
    en_text: str,
    accent_line: tuple[int, int, int, int],
    badge_fill: tuple[int, int, int, int],
    zh_fill: tuple[int, int, int, int],
    en_fill: tuple[int, int, int, int],
    glow_color: tuple[int, int, int, int],
) -> Image.Image:
    """右下底角紧凑型东方曲名条（y=626..664，避开自机活动区）。"""
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    font_label = load_font(FONT_EN, 12)
    font_zh = load_font(FONT_ZH, 16)
    font_en = load_font(FONT_EN, 14)

    measure = ImageDraw.Draw(img)
    en_w = measure.textbbox((0, 0), en_text, font=font_en)[2]
    zh_w = measure.textbbox((0, 0), zh_text, font=font_zh)[2]
    total_w = zh_w + en_w + 18

    right_x = W - 12
    left_x = max(210, right_x - total_w)

    grad = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    span = max(1, right_x - left_x + 28)
    for px in range(left_x - 24, right_x + 4):
        t = max(0.0, min(1.0, (px - (left_x - 24)) / span))
        alpha = int(125 * (t ** 0.85))
        gd.line([(px, 628), (px, 662)], fill=(12, 16, 24, alpha))
    grad = grad.filter(ImageFilter.GaussianBlur(3))
    img.alpha_composite(grad)

    draw = ImageDraw.Draw(img)
    draw.rectangle((left_x - 8, 642, right_x, 643), fill=accent_line)
    draw_diamond(draw, left_x - 10, 642, 3, badge_fill, (16, 20, 30, 240))

    draw_pixel_note(draw, right_x - 52, 626, badge_fill, (16, 20, 30, 245))
    draw_outlined_text(
        img, (right_x, 634), "BGM", font_label,
        fill=badge_fill,
        stroke_color=(16, 20, 30, 245),
        stroke_width=2,
        anchor="rm",
    )

    base_y = 654
    draw_outlined_text(
        img, (right_x, base_y), en_text, font_en,
        fill=en_fill,
        stroke_color=(14, 18, 28, 250),
        stroke_width=2,
        anchor="rm",
    )
    draw_outlined_text(
        img, (right_x - en_w - 2, base_y - 1), zh_text, font_zh,
        fill=zh_fill,
        stroke_color=(14, 18, 28, 255),
        stroke_width=2,
        anchor="rm",
        glow_color=glow_color,
        glow_radius=3,
    )
    return img


def build_stage3_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="墓穴回响",
        en_text=" ~ Echoes of the Catacombs",
        accent_line=(78, 224, 214, 205),
        badge_fill=(246, 222, 142, 255),
        zh_fill=(240, 252, 250, 255),
        en_fill=(190, 240, 236, 255),
        glow_color=(54, 206, 198, 120),
    )


def build_stage3_boss_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="小丑嘉年华",
        en_text=" ~ Bonzo's Carnival",
        accent_line=(244, 120, 146, 210),
        badge_fill=(255, 216, 118, 255),
        zh_fill=(255, 244, 246, 255),
        en_fill=(255, 204, 222, 255),
        glow_color=(226, 68, 118, 125),
    )


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    title_path = OUT_DIR / "stage3.png"
    bgm_path = OUT_DIR / "stage3_bgm.png"
    boss_bgm_path = OUT_DIR / "stage3_boss_bgm.png"
    build_stage3_title().save(title_path)
    build_stage3_bgm().save(bgm_path)
    build_stage3_boss_bgm().save(boss_bgm_path)
    print(f"Saved {title_path}, {bgm_path}, and {boss_bgm_path}")


if __name__ == "__main__":
    main()
