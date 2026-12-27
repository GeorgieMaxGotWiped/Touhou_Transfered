#!/usr/bin/env python3
"""生成第四面「地下墓穴深处 ~ The Catacombs」开场标题与曲名贴图（576x670 RGBA）。"""

import math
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


def draw_necromancer_sigil(img: Image.Image, cx: int, cy: int) -> None:
    """绘制像素感冥紫死灵法阵与鎏金绯红颅瞳纹章。"""
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for r, col in ((68, (162, 56, 232, 34)), (48, (226, 68, 72, 56)), (28, (232, 168, 84, 88))):
        gd.ellipse((cx - r, cy - r, cx + r, cy + r), fill=col)
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(glow)

    draw = ImageDraw.Draw(img)
    outer_r = 44
    pts1 = [(cx + int(round(math.cos(i * math.tau / 4 - math.pi / 2) * outer_r)),
             cy + int(round(math.sin(i * math.tau / 4 - math.pi / 2) * outer_r))) for i in range(4)]
    pts2 = [(cx + int(round(math.cos(i * math.tau / 4 - math.pi / 4) * outer_r)),
             cy + int(round(math.sin(i * math.tau / 4 - math.pi / 4) * outer_r))) for i in range(4)]
    draw.polygon(pts1, fill=(24, 14, 34, 225), outline=(228, 178, 98, 240))
    draw.polygon(pts2, outline=(176, 86, 240, 230))

    draw.ellipse((cx - 26, cy - 26, cx + 26, cy + 26), fill=(32, 16, 46, 240), outline=(232, 186, 108, 235))
    draw.ellipse((cx - 17, cy - 17, cx + 17, cy + 17), fill=(138, 44, 212, 245), outline=(242, 92, 92, 240))
    draw.ellipse((cx - 10, cy - 10, cx + 10, cy + 10), fill=(228, 56, 68, 255))
    draw.polygon([(cx, cy - 8), (cx + 4, cy), (cx, cy + 8), (cx - 4, cy)], fill=(22, 10, 26, 255))
    draw.rectangle((cx - 3, cy - 4, cx - 1, cy - 2), fill=(255, 228, 198, 240))

    for sx, sy, sr, c in (
        (-64, -4, 5, (186, 88, 248, 225)),
        (-82, 12, 4, (238, 76, 82, 220)),
        (64, -4, 5, (186, 88, 248, 225)),
        (82, 12, 4, (238, 76, 82, 220)),
        (-50, 26, 4, (236, 182, 94, 225)),
        (50, 26, 4, (236, 182, 94, 225)),
    ):
        draw_diamond(draw, cx + sx, cy + sy, sr, c, (248, 222, 176, 230))


def build_stage4_title() -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    font_tag = load_font(FONT_EN, 22)
    font_main = load_font(FONT_ZH, 52)
    font_sub = load_font(FONT_EN, 32)
    font_poetic = load_font(FONT_ZH, 20)

    draw_outlined_text(
        img, (W // 2, 168), "STAGE  4", font_tag,
        fill=(248, 198, 108, 255),
        stroke_color=(30, 12, 36, 245),
        stroke_width=2,
        glow_color=(218, 132, 54, 125),
        glow_radius=4,
    )

    line_y = 194
    draw.rectangle((124, line_y, W - 124, line_y + 2), fill=(228, 178, 98, 230))
    draw.rectangle((144, line_y + 4, W - 144, line_y + 5), fill=(182, 82, 238, 200))
    draw_diamond(draw, 120, line_y + 1, 5, (236, 72, 82, 245), (36, 14, 34, 240))
    draw_diamond(draw, W - 120, line_y + 1, 5, (236, 72, 82, 245), (36, 14, 34, 240))

    draw_outlined_text(
        img, (W // 2, 248), "地下墓穴深处", font_main,
        fill=(252, 236, 242, 255),
        stroke_color=(26, 10, 32, 255),
        stroke_width=3,
        glow_color=(182, 68, 232, 150),
        glow_radius=6,
    )

    draw_outlined_text(
        img, (W // 2, 314), "The Catacombs", font_sub,
        fill=(250, 204, 118, 255),
        stroke_color=(28, 12, 30, 250),
        stroke_width=2,
        glow_color=(210, 74, 72, 120),
        glow_radius=4,
    )

    draw_outlined_text(
        img, (W // 2, 356), "幽陵深锁亡灵阵，绯火重燃死灵宴", font_poetic,
        fill=(228, 202, 236, 245),
        stroke_color=(20, 10, 28, 245),
        stroke_width=2,
    )

    draw_necromancer_sigil(img, W // 2, 444)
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
    """右下底角紧凑型东方曲名条（y=626..664，避开自机 (288, 590) 活动区）。"""
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    font_label = load_font(FONT_EN, 12)
    font_zh = load_font(FONT_ZH, 15)
    font_en = load_font(FONT_EN, 13)

    measure = ImageDraw.Draw(img)
    en_w = measure.textbbox((0, 0), en_text, font=font_en)[2]
    zh_w = measure.textbbox((0, 0), zh_text, font=font_zh)[2]
    total_w = zh_w + en_w + 18

    right_x = W - 12
    left_x = max(236, right_x - total_w)

    grad = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    span = max(1, right_x - left_x + 28)
    for px in range(left_x - 24, right_x + 4):
        t = max(0.0, min(1.0, (px - (left_x - 24)) / span))
        alpha = int(125 * (t ** 0.85))
        gd.line([(px, 628), (px, 662)], fill=(14, 8, 22, alpha))
    grad = grad.filter(ImageFilter.GaussianBlur(3))
    img.alpha_composite(grad)

    draw = ImageDraw.Draw(img)
    draw.rectangle((left_x - 8, 642, right_x, 643), fill=accent_line)
    draw_diamond(draw, left_x - 10, 642, 3, badge_fill, (20, 12, 34, 240))

    draw_pixel_note(draw, right_x - 52, 626, badge_fill, (20, 12, 34, 245))
    draw_outlined_text(
        img, (right_x, 634), "BGM", font_label,
        fill=badge_fill,
        stroke_color=(20, 12, 34, 245),
        stroke_width=2,
        anchor="rm",
    )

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


def build_stage4_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="墓穴深处",
        en_text=" ~ The Catacombs",
        accent_line=(182, 108, 246, 205),
        badge_fill=(248, 204, 122, 255),
        zh_fill=(252, 242, 255, 255),
        en_fill=(228, 210, 246, 255),
        glow_color=(162, 74, 232, 120),
    )


def build_stage4_boss_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="死灵王的狂宴",
        en_text=" ~ Necromancer's Feast",
        accent_line=(238, 86, 86, 210),
        badge_fill=(252, 204, 114, 255),
        zh_fill=(255, 242, 236, 255),
        en_fill=(252, 198, 174, 255),
        glow_color=(218, 62, 68, 130),
    )


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    title_path = OUT_DIR / "stage4.png"
    bgm_path = OUT_DIR / "stage4_bgm.png"
    boss_bgm_path = OUT_DIR / "stage4_boss_bgm.png"
    build_stage4_title().save(title_path)
    build_stage4_bgm().save(bgm_path)
    build_stage4_boss_bgm().save(boss_bgm_path)
    print(f"Saved {title_path}, {bgm_path}, and {boss_bgm_path}")


if __name__ == "__main__":
    main()
