#!/usr/bin/env python3
"""生成第一面「蜘蛛的巢穴 ~ Spider's Den」开场标题与曲名贴图（576x670 RGBA）。"""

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


def draw_spider_web_emblem(img: Image.Image, cx: int, cy: int) -> None:
    """绘制紫晶蛛网八角纹章与翠绿毒瞳核心。"""
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for r, col in ((64, (168, 86, 240, 34)), (46, (108, 224, 152, 56)), (28, (186, 108, 248, 88))):
        gd.ellipse((cx - r, cy - r, cx + r, cy + r), fill=col)
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(glow)

    draw = ImageDraw.Draw(img)
    spokes = 8
    outer_r = 44
    angles = [i * math.tau / spokes for i in range(spokes)]

    # 银白八角丝网射线
    for ang in angles:
        ex = cx + int(round(math.cos(ang) * outer_r))
        ey = cy + int(round(math.sin(ang) * outer_r))
        draw.line([(cx, cy), (ex, ey)], fill=(224, 214, 246, 220), width=1)

    # 两圈银紫蜘蛛丝环
    for ring_r, col in ((40, (214, 198, 242, 225)), (27, (172, 114, 240, 220))):
        pts = [(cx + int(round(math.cos(a) * ring_r)), cy + int(round(math.sin(a) * ring_r))) for a in angles]
        pts.append(pts[0])
        draw.line(pts, fill=col, width=2 if ring_r == 40 else 1)

    # 中心紫晶毒瞳宝石
    inner = [(cx, cy - 17), (cx + 17, cy), (cx, cy + 17), (cx - 17, cy)]
    draw.polygon(inner, fill=(30, 18, 48, 240), outline=(228, 214, 255, 245))
    draw.ellipse((cx - 10, cy - 10, cx + 10, cy + 10), fill=(96, 232, 146, 255), outline=(212, 255, 228, 240))
    draw.polygon([(cx, cy - 8), (cx + 4, cy), (cx, cy + 8), (cx - 4, cy)], fill=(28, 16, 44, 255))
    draw.rectangle((cx - 3, cy - 4, cx - 1, cy - 2), fill=(242, 255, 246, 240))

    # 两侧悬浮蛛丝菱晶
    for sx, sy, sr in ((-62, -4, 5), (-80, 12, 4), (62, -4, 5), (80, 12, 4), (-48, 26, 4), (48, 26, 4)):
        draw_diamond(draw, cx + sx, cy + sy, sr, (176, 108, 244, 215), (228, 246, 236, 230))


def build_stage1_title() -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    font_tag = load_font(FONT_EN, 22)
    font_main = load_font(FONT_ZH, 56)
    font_sub = load_font(FONT_EN, 32)
    font_poetic = load_font(FONT_ZH, 20)

    draw_outlined_text(
        img, (W // 2, 168), "STAGE  1", font_tag,
        fill=(152, 248, 182, 255),
        stroke_color=(24, 14, 42, 245),
        stroke_width=2,
        glow_color=(102, 220, 148, 125),
        glow_radius=4,
    )

    line_y = 194
    draw.rectangle((128, line_y, W - 128, line_y + 2), fill=(216, 206, 244, 225))
    draw.rectangle((148, line_y + 4, W - 148, line_y + 5), fill=(116, 228, 156, 195))
    draw_diamond(draw, 124, line_y + 1, 5, (206, 134, 252, 245), (30, 16, 52, 240))
    draw_diamond(draw, W - 124, line_y + 1, 5, (206, 134, 252, 245), (30, 16, 52, 240))

    draw_outlined_text(
        img, (W // 2, 248), "蜘蛛的巢穴", font_main,
        fill=(244, 238, 255, 255),
        stroke_color=(22, 12, 38, 255),
        stroke_width=3,
        glow_color=(172, 92, 246, 145),
        glow_radius=6,
    )

    draw_outlined_text(
        img, (W // 2, 314), "Spider's Den", font_sub,
        fill=(164, 246, 188, 255),
        stroke_color=(22, 14, 38, 250),
        stroke_width=2,
        glow_color=(96, 208, 138, 120),
        glow_radius=4,
    )

    draw_outlined_text(
        img, (W // 2, 356), "幽谷悬丝织暗网，初入巢穴听蛛鸣", font_poetic,
        fill=(216, 208, 242, 245),
        stroke_color=(18, 10, 32, 245),
        stroke_width=2,
    )

    draw_spider_web_emblem(img, W // 2, 444)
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
    left_x = max(276, right_x - total_w)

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


def build_stage1_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="巢穴深处",
        en_text=" ~ Deep into the Den",
        accent_line=(124, 232, 162, 200),
        badge_fill=(172, 250, 198, 255),
        zh_fill=(244, 255, 248, 255),
        en_fill=(212, 236, 224, 255),
        glow_color=(112, 212, 148, 115),
    )


def build_stage1_boss_bgm() -> Image.Image:
    return build_bgm_banner(
        zh_text="蛛丝马迹！",
        en_text=" ~ Spider's Fragments",
        accent_line=(198, 122, 252, 210),
        badge_fill=(182, 248, 198, 255),
        zh_fill=(252, 244, 255, 255),
        en_fill=(228, 208, 248, 255),
        glow_color=(172, 86, 240, 125),
    )


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    title_path = OUT_DIR / "stage1.png"
    bgm_path = OUT_DIR / "stage1_bgm.png"
    boss_bgm_path = OUT_DIR / "stage1_boss_bgm.png"
    build_stage1_title().save(title_path)
    build_stage1_bgm().save(bgm_path)
    build_stage1_boss_bgm().save(boss_bgm_path)
    print(f"Saved {title_path}, {bgm_path}, and {boss_bgm_path}")


if __name__ == "__main__":
    main()
