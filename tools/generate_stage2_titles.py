#!/usr/bin/env python3
"""生成第二面「末地最底层 ~ Dragon's Nest」开场标题与曲名贴图（576x670 RGBA）。"""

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


def draw_end_crystal_emblem(img: Image.Image, cx: int, cy: int) -> None:
    """绘制像素感末影水晶 / 末影之眼纹章。"""
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for r, a in ((64, 38), (48, 64), (32, 95), (18, 130)):
        gd.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(176, 86, 248, a))
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(glow)

    draw = ImageDraw.Draw(img)
    outer = [(cx, cy - 42), (cx + 42, cy), (cx, cy + 42), (cx - 42, cy)]
    draw.polygon(outer, fill=(24, 16, 40, 225), outline=(228, 194, 112, 240))
    mid = [(cx, cy - 33), (cx + 33, cy), (cx, cy + 33), (cx - 33, cy)]
    draw.polygon(mid, fill=(44, 24, 72, 235), outline=(188, 108, 252, 235))

    draw.ellipse((cx - 19, cy - 19, cx + 19, cy + 19), fill=(142, 54, 228, 255), outline=(248, 224, 150, 255))
    draw.ellipse((cx - 11, cy - 11, cx + 11, cy + 11), fill=(214, 134, 255, 255))
    draw.polygon([(cx, cy - 9), (cx + 4, cy), (cx, cy + 9), (cx - 4, cy)], fill=(38, 18, 56, 255))
    draw.polygon([(cx, cy - 6), (cx + 2, cy), (cx, cy + 6), (cx - 2, cy)], fill=(120, 240, 255, 240))

    for sx, sy, sr in ((-62, -6, 6), (-80, 12, 4), (62, -6, 6), (80, 12, 4), (-48, 26, 4), (48, 26, 4)):
        draw_diamond(draw, cx + sx, cy + sy, sr, (186, 98, 250, 220), (242, 210, 255, 230))


def build_stage2_title() -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    font_tag = load_font(FONT_EN, 22)
    font_main = load_font(FONT_ZH, 56)
    font_sub = load_font(FONT_EN, 32)
    font_poetic = load_font(FONT_ZH, 20)

    draw_outlined_text(
        img, (W // 2, 168), "STAGE  2", font_tag,
        fill=(252, 224, 128, 255),
        stroke_color=(28, 16, 48, 245),
        stroke_width=2,
        glow_color=(210, 148, 58, 120),
        glow_radius=4,
    )

    line_y = 194
    draw.rectangle((128, line_y, W - 128, line_y + 2), fill=(224, 188, 110, 225))
    draw.rectangle((148, line_y + 4, W - 148, line_y + 5), fill=(176, 98, 245, 195))
    draw_diamond(draw, 124, line_y + 1, 5, (248, 216, 124, 245), (36, 20, 58, 240))
    draw_diamond(draw, W - 124, line_y + 1, 5, (248, 216, 124, 245), (36, 20, 58, 240))

    draw_outlined_text(
        img, (W // 2, 248), "末地最底层", font_main,
        fill=(242, 234, 255, 255),
        stroke_color=(24, 14, 42, 255),
        stroke_width=3,
        glow_color=(168, 84, 248, 150),
        glow_radius=6,
    )

    draw_outlined_text(
        img, (W // 2, 314), "Dragon's Nest", font_sub,
        fill=(255, 222, 138, 255),
        stroke_color=(28, 16, 46, 250),
        stroke_width=2,
        glow_color=(186, 118, 48, 120),
        glow_radius=4,
    )

    draw_outlined_text(
        img, (W // 2, 356), "星渊尽头、黑曜龙巢", font_poetic,
        fill=(206, 194, 238, 245),
        stroke_color=(20, 12, 36, 245),
        stroke_width=2,
    )

    draw_end_crystal_emblem(img, W // 2, 444)
    return img


def draw_pixel_note(draw: ImageDraw.ImageDraw, x: int, y: int,
                    fill: tuple[int, int, int, int],
                    outline: tuple[int, int, int, int]) -> None:
    """手绘清晰像素八分音符（避免字体缺字）。"""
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
    """右下底角紧凑型东方曲名条（y=626..664，彻底避开自机 (288, 590) 活动区）。"""
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    font_label = load_font(FONT_EN, 12)
    font_zh = load_font(FONT_ZH, 16)
    font_en = load_font(FONT_EN, 14)

    measure = ImageDraw.Draw(img)
    en_w = measure.textbbox((0, 0), en_text, font=font_en)[2]
    zh_w = measure.textbbox((0, 0), zh_text, font=font_zh)[2]
    total_w = zh_w + en_w + 18

    right_x = W - 12
    left_x = max(296, right_x - total_w)

    # 极轻柔的水平渐变阴影（无厚重方块边框，避免遮挡视效）
    grad = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    span = max(1, right_x - left_x + 28)
    for px in range(left_x - 24, right_x + 4):
        t = max(0.0, min(1.0, (px - (left_x - 24)) / span))
        alpha = int(125 * (t ** 0.85))
        gd.line([(px, 628), (px, 662)], fill=(12, 8, 24, alpha))
    grad = grad.filter(ImageFilter.GaussianBlur(3))
    img.alpha_composite(grad)

    draw = ImageDraw.Draw(img)
    # 纤细装饰线 + 菱点
    draw.rectangle((left_x - 8, 642, right_x, 643), fill=accent_line)
    draw_diamond(draw, left_x - 10, 642, 3, badge_fill, (20, 12, 34, 240))

    # 右上微标：像素音符 + BGM
    draw_pixel_note(draw, right_x - 52, 626, badge_fill, (20, 12, 34, 245))
    draw_outlined_text(
        img, (right_x, 634), "BGM", font_label,
        fill=badge_fill,
        stroke_color=(20, 12, 34, 245),
        stroke_width=2,
        anchor="rm",
    )

    # 底行紧凑曲名
    base_y = 654
    draw_outlined_text(
        img, (right_x, base_y), en_text, font_en,
        fill=en_fill,
        stroke_color=(18, 10, 32, 250),
        stroke_width=2,
        anchor="rm",
    )
    draw_outlined_text(
        img, (right_x - en_w - 2, base_y - 1), zh_text, font_zh,
        fill=zh_fill,
        stroke_color=(18, 10, 32, 255),
        stroke_width=2,
        anchor="rm",
        glow_color=glow_color,
        glow_radius=3,
    )
    return img


def build_stage2_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="末影之底",
        en_text=" ~ Depths of the End",
        accent_line=(188, 120, 252, 200),
        badge_fill=(252, 222, 134, 255),
        zh_fill=(255, 246, 255, 255),
        en_fill=(224, 210, 255, 255),
        glow_color=(168, 86, 248, 115),
    )


def build_stage2_boss_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="龙之怒嚎",
        en_text=" ~ Dragon's Wrath",
        accent_line=(246, 132, 92, 210),
        badge_fill=(255, 210, 112, 255),
        zh_fill=(255, 244, 232, 255),
        en_fill=(255, 208, 178, 255),
        glow_color=(220, 74, 62, 125),
    )


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    title_path = OUT_DIR / "stage2.png"
    bgm_path = OUT_DIR / "stage2_bgm.png"
    boss_bgm_path = OUT_DIR / "stage2_boss_bgm.png"
    build_stage2_title().save(title_path)
    build_stage2_bgm().save(bgm_path)
    build_stage2_boss_bgm().save(boss_bgm_path)
    print(f"Saved {title_path}, {bgm_path}, and {boss_bgm_path}")


if __name__ == "__main__":
    main()
