#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Generate Stage 5, Stage 6, and Extra Stage title banners matching Stage 1-4 styling (576x670 RGBA)."""

from __future__ import annotations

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
        gd.text(
            pos,
            text,
            font=font,
            fill=glow_color,
            anchor=anchor,
            stroke_width=stroke_width + 2,
            stroke_fill=glow_color,
        )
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


def draw_diamond(
    draw: ImageDraw.ImageDraw,
    cx: int,
    cy: int,
    r: int,
    fill: tuple[int, int, int, int],
    outline: tuple[int, int, int, int] | None = None,
) -> None:
    pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    draw.polygon(pts, fill=fill, outline=outline)


def draw_emblem_with_icon(
    img: Image.Image,
    cx: int,
    cy: int,
    icon_path: Path,
    glow_outer: tuple[int, int, int, int],
    glow_inner: tuple[int, int, int, int],
    ring_color: tuple[int, int, int, int],
    accent_color: tuple[int, int, int, int],
    icon_size: int = 76,
) -> None:
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((cx - 68, cy - 68, cx + 68, cy + 68), fill=glow_outer)
    gd.ellipse((cx - 46, cy - 46, cx + 46, cy + 46), fill=glow_inner)
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(glow)

    draw = ImageDraw.Draw(img)
    draw.ellipse((cx - 48, cy - 48, cx + 48, cy + 48), outline=ring_color, width=2)
    draw.ellipse((cx - 40, cy - 40, cx + 40, cy + 40), outline=accent_color, width=1)

    for sx, sy, sr, col in (
        (-66, -6, 5, ring_color),
        (-84, 10, 4, accent_color),
        (66, -6, 5, ring_color),
        (84, 10, 4, accent_color),
        (-52, 28, 4, accent_color),
        (52, 28, 4, accent_color),
    ):
        draw_diamond(draw, cx + sx, cy + sy, sr, col, (245, 240, 255, 210))

    if icon_path.exists():
        icon = Image.open(icon_path).convert("RGBA")
        bbox = icon.getbbox()
        if bbox:
            icon = icon.crop(bbox)
        iw, ih = icon.size
        ratio = icon_size / max(1, max(iw, ih))
        nw, nh = max(1, int(round(iw * ratio))), max(1, int(round(ih * ratio)))
        icon = icon.resize((nw, nh), Image.Resampling.LANCZOS)
        img.alpha_composite(icon, (cx - nw // 2, cy - nh // 2))


def build_title(
    stage_tag: str,
    title_zh: str,
    title_en: str,
    poetic: str,
    icon_path: Path,
    tag_fill: tuple[int, int, int, int],
    tag_glow: tuple[int, int, int, int],
    line_primary: tuple[int, int, int, int],
    line_secondary: tuple[int, int, int, int],
    zh_fill: tuple[int, int, int, int],
    zh_glow: tuple[int, int, int, int],
    en_fill: tuple[int, int, int, int],
    en_glow: tuple[int, int, int, int],
    poetic_fill: tuple[int, int, int, int],
    emblem_glow_outer: tuple[int, int, int, int],
    emblem_glow_inner: tuple[int, int, int, int],
) -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    font_tag = load_font(FONT_EN, 22)
    font_main = load_font(FONT_ZH, 52)
    font_sub = load_font(FONT_EN, 30)
    font_poetic = load_font(FONT_ZH, 20)

    draw_outlined_text(
        img,
        (W // 2, 168),
        stage_tag,
        font_tag,
        fill=tag_fill,
        stroke_color=(20, 12, 28, 245),
        stroke_width=2,
        glow_color=tag_glow,
        glow_radius=4,
    )

    line_y = 194
    draw.rectangle((116, line_y, W - 116, line_y + 2), fill=line_primary)
    draw.rectangle((140, line_y + 4, W - 140, line_y + 5), fill=line_secondary)
    draw_diamond(draw, 112, line_y + 1, 5, line_primary, (28, 12, 34, 240))
    draw_diamond(draw, W - 112, line_y + 1, 5, line_primary, (28, 12, 34, 240))

    draw_outlined_text(
        img,
        (W // 2, 248),
        title_zh,
        font_main,
        fill=zh_fill,
        stroke_color=(22, 10, 28, 255),
        stroke_width=3,
        glow_color=zh_glow,
        glow_radius=6,
    )

    draw_outlined_text(
        img,
        (W // 2, 314),
        title_en,
        font_sub,
        fill=en_fill,
        stroke_color=(22, 12, 28, 250),
        stroke_width=2,
        glow_color=en_glow,
        glow_radius=4,
    )

    draw_outlined_text(
        img,
        (W // 2, 358),
        poetic,
        font_poetic,
        fill=poetic_fill,
        stroke_color=(18, 10, 26, 245),
        stroke_width=2,
    )

    draw_emblem_with_icon(
        img,
        W // 2,
        452,
        icon_path,
        glow_outer=emblem_glow_outer,
        glow_inner=emblem_glow_inner,
        ring_color=line_primary,
        accent_color=line_secondary,
        icon_size=78,
    )
    return img


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    # Stage 5: The Wither Lords (crimson-gold wither relic)
    s5_icon = ROOT / "assets/_generated/items/wither_relic.png"
    if not s5_icon.exists():
        s5_icon = ROOT / "assets/items/wither_relic.png"
    s5 = build_title(
        stage_tag="STAGE  5",
        title_zh="凋零之厅",
        title_en="The Wither Lords",
        poetic="烈焰与雷霆交织的终末试炼",
        icon_path=s5_icon,
        tag_fill=(255, 198, 108, 255),
        tag_glow=(226, 118, 42, 130),
        line_primary=(248, 152, 74, 235),
        line_secondary=(214, 62, 74, 210),
        zh_fill=(255, 242, 228, 255),
        zh_glow=(228, 86, 48, 155),
        en_fill=(255, 206, 118, 255),
        en_glow=(216, 74, 52, 120),
        poetic_fill=(242, 218, 202, 245),
        emblem_glow_outer=(214, 68, 48, 46),
        emblem_glow_inner=(248, 158, 72, 92),
    )
    s5.save(OUT_DIR / "stage5.png")

    # Stage 6: Final Approach (dark violet-silver wither skull)
    s6_icon = ROOT / "assets/backgrounds/stage6/Wither_Skull.png"
    s6 = build_title(
        stage_tag="STAGE  6",
        title_zh="最终进军",
        title_en="Final Approach",
        poetic="通往凋零之王的王座",
        icon_path=s6_icon,
        tag_fill=(216, 186, 255, 255),
        tag_glow=(148, 72, 235, 135),
        line_primary=(192, 126, 255, 235),
        line_secondary=(236, 78, 112, 205),
        zh_fill=(248, 240, 255, 255),
        zh_glow=(156, 62, 238, 160),
        en_fill=(228, 198, 255, 255),
        en_glow=(178, 64, 156, 125),
        poetic_fill=(222, 206, 238, 245),
        emblem_glow_outer=(128, 42, 214, 48),
        emblem_glow_inner=(204, 88, 236, 92),
    )
    s6.save(OUT_DIR / "stage6.png")

    # Extra Stage: The Rift (cyan-violet Rift Prism)
    ex_icon = ROOT / "assets/titles/rift_prism.png"
    if not ex_icon.exists():
        ex_icon = ROOT / "assets/gui/mc_icons/nether_star.png"
    sx = build_title(
        stage_tag="EXTRA  STAGE",
        title_zh="裂隙",
        title_en="The Rift",
        poetic="通向多元宇宙的裂缝",
        icon_path=ex_icon,
        tag_fill=(136, 234, 255, 255),
        tag_glow=(106, 148, 255, 135),
        line_primary=(176, 118, 255, 235),
        line_secondary=(98, 224, 248, 210),
        zh_fill=(242, 236, 255, 255),
        zh_glow=(152, 82, 255, 165),
        en_fill=(166, 236, 255, 255),
        en_glow=(138, 86, 245, 130),
        poetic_fill=(218, 228, 248, 245),
        emblem_glow_outer=(112, 62, 238, 46),
        emblem_glow_inner=(92, 214, 248, 88),
    )
    sx.save(OUT_DIR / "stage_ex.png")

    print(f"Saved stage5.png, stage6.png, stage_ex.png to {OUT_DIR}")


if __name__ == "__main__":
    main()
