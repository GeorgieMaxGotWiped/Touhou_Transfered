#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Fetch authentic Hypixel SkyBlock / vanilla Minecraft textures and render 3D icons."""

from __future__ import annotations

import io
import json
import math
import os
import shutil
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path
from typing import Callable

from PIL import Image, ImageDraw, ImageEnhance

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets"
PREVIEW_DIR = ROOT / "previews" / "skyblock_check"

UA = "TouhouTransfered/1.0 (asset-sync)"

# Official Hypixel SkyBlock Mojang texture URLs
SKULL_URLS = {
    "bonzo_balloon_red": "http://textures.minecraft.net/texture/52dd11da04252f76b6934bc26612f54f264f30eed74df89941209e191bebc0a2",
    "bonzo_balloon_yellow": "http://textures.minecraft.net/texture/cb1ae7a471729651b5667b81694e492808c5090c2b168f0a9190fd002ee50a26",
    "bonzo_balloon_blue": "http://textures.minecraft.net/texture/f868e6a5c4a445d60a3050b5bec1d37af1b25943745d2d479800c8436488065a",
    "rift_prism": "http://textures.minecraft.net/texture/7caa5bf1bede9a27a0d0b985f77e8b9730d5db3eda952dfe3f1a31b87d5efec8",
    # Verified fallback Mojang hashes for official SkyBlock Wiki sprites
    "sb_coin_silver": "http://textures.minecraft.net/texture/538071721cc5b4cd406ce431a13f86083a8973e1064d2f8897869930ee6e5237",
    "sb_coin_gold": "http://textures.minecraft.net/texture/c9b77999fed3a2758bfeaf0793e52283817bea64044bf43ef29433f954bb52f6",
    "living_metal_heart": "http://textures.minecraft.net/texture/f0278ee53a53b7733c7b8452fcf794dfbfbc3b032e750a6993573b5bd0299135",
    "accessory_bag": "http://textures.minecraft.net/texture/961a918c0c49ba8d053e522cb91abc74689367b4d8aa06bfc1ba9154730985ff",
}

_cache_bytes: dict[str, bytes] = {}
_wiki_url_cache: dict[str, str] = {}


def fetch_bytes(url: str, accept: str | None = None, retries: int = 3) -> bytes:
    if url in _cache_bytes:
        return _cache_bytes[url]
    headers = {"User-Agent": UA}
    if accept:
        headers["Accept"] = accept
    last_err: Exception | None = None
    for attempt in range(retries):
        try:
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=20) as resp:
                data = resp.read()
                _cache_bytes[url] = data
                return data
        except Exception as exc:
            last_err = exc
            time.sleep(0.8 * (attempt + 1))
    raise RuntimeError(f"Failed to download {url}: {last_err}")


def fetch_mc_texture(rel_path: str) -> Image.Image:
    urls = [
        f"https://assets.mcasset.cloud/1.20.4/assets/minecraft/textures/{rel_path}",
        f"https://cdn.jsdelivr.net/gh/InventivetalentDev/minecraft-assets@1.20.4/assets/minecraft/textures/{rel_path}",
        f"https://api.github.com/repos/InventivetalentDev/minecraft-assets/contents/assets/minecraft/textures/{rel_path}?ref=1.20.4",
    ]
    last_err: Exception | None = None
    for url in urls:
        try:
            accept = "application/vnd.github.raw" if "api.github.com" in url else None
            data = fetch_bytes(url, accept=accept, retries=2)
            return Image.open(io.BytesIO(data)).convert("RGBA")
        except Exception as exc:
            last_err = exc
    raise RuntimeError(f"Failed to download MC texture {rel_path}: {last_err}")


def fetch_neu_raw(rel_path: str) -> bytes:
    urls = [
        f"https://cdn.jsdelivr.net/gh/NotEnoughUpdates/NotEnoughUpdates-REPO@master/{rel_path}",
        f"https://raw.githubusercontent.com/NotEnoughUpdates/NotEnoughUpdates-REPO/master/{rel_path}",
        f"https://api.github.com/repos/NotEnoughUpdates/NotEnoughUpdates-REPO/contents/{rel_path}?ref=master",
    ]
    last_err: Exception | None = None
    for url in urls:
        try:
            accept = "application/vnd.github.raw" if "api.github.com" in url else None
            return fetch_bytes(url, accept=accept, retries=2)
        except Exception as exc:
            last_err = exc
    raise RuntimeError(f"Failed to download NEU asset {rel_path}: {last_err}")


def fetch_wiki_image(filename: str) -> Image.Image:
    if filename not in _wiki_url_cache:
        api = (
            "https://minecraft.wiki/api.php?action=query&titles=File:"
            + urllib.parse.quote(filename)
            + "&prop=imageinfo&iiprop=url&format=json"
        )
        data = json.loads(fetch_bytes(api).decode("utf-8"))
        pages = data.get("query", {}).get("pages", {})
        url = ""
        for page in pages.values():
            infos = page.get("imageinfo")
            if infos:
                url = infos[0]["url"]
                break
        if not url:
            raise RuntimeError(f"Wiki file not found: {filename}")
        _wiki_url_cache[filename] = url
    raw = fetch_bytes(_wiki_url_cache[filename])
    return Image.open(io.BytesIO(raw)).convert("RGBA")


def fetch_skyblock_wiki_image(filename: str) -> Image.Image:
    cache_key = f"sb:{filename}"
    if cache_key not in _wiki_url_cache:
        api = (
            "https://hypixel-skyblock.fandom.com/api.php?action=query&titles=File:"
            + urllib.parse.quote(filename)
            + "&prop=imageinfo&iiprop=url&format=json"
        )
        data = json.loads(fetch_bytes(api).decode("utf-8"))
        pages = data.get("query", {}).get("pages", {})
        url = ""
        for page in pages.values():
            infos = page.get("imageinfo")
            if infos:
                url = infos[0]["url"]
                break
        if not url:
            raise RuntimeError(f"SkyBlock Wiki file not found: {filename}")
        _wiki_url_cache[cache_key] = url
    raw = fetch_bytes(_wiki_url_cache[cache_key])
    return Image.open(io.BytesIO(raw)).convert("RGBA")


def fetch_skull_skin(key: str) -> Image.Image:
    data = fetch_bytes(SKULL_URLS[key])
    return Image.open(io.BytesIO(data)).convert("RGBA")


def first_frame_square(img: Image.Image) -> Image.Image:
    w, h = img.size
    side = min(w, h)
    return img.crop((0, 0, side, side)).convert("RGBA")


def shade_image(img: Image.Image, factor: float) -> Image.Image:
    r, g, b, a = img.split()
    rgb = Image.merge("RGB", (r, g, b))
    rgb = ImageEnhance.Brightness(rgb).enhance(factor)
    r2, g2, b2 = rgb.split()
    return Image.merge("RGBA", (r2, g2, b2, a))


def render_iso_box(
    top: Image.Image,
    left: Image.Image,
    right: Image.Image,
    canvas_size: int = 256,
    scale_mul: float = 1.0,
    shade_top: float = 1.0,
    shade_left: float = 0.80,
    shade_right: float = 0.60,
    draw_back_overlay: bool = False,
) -> Image.Image:
    """Render a crisp 3D isometric Minecraft cube using supersampled nearest-neighbor quads."""
    # Exact 3D orthographic isometric projection (yaw 45°, pitch atan(1/sqrt(2)))
    # Project box corners from [-0.5, 0.5]^3
    yaw = math.radians(45.0)
    pitch = math.radians(30.0)
    cy, sy = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)

    # Half extent in world space
    hs = 0.5 * scale_mul
    # Target unit scale fits full cube cleanly inside canvas_size with small margin
    unit = canvas_size * 0.52

    def proj(vx: float, vy: float, vz: float) -> tuple[float, float]:
        # Y is up in 3D, screen Y is down
        rx = vx * cy - vz * sy
        rz = vx * sy + vz * cy
        ry = vy * cp - rz * sp
        return (canvas_size * 0.5 + rx * unit, canvas_size * 0.5 - ry * unit)

    def paint_face(dst: Image.Image, tex: Image.Image, p00, p10, p11, p01, brightness: float):
        tex = shade_image(tex.convert("RGBA"), brightness)
        tw, th = tex.size
        pixels = tex.load()
        draw = ImageDraw.Draw(dst)
        for j in range(th):
            v0 = j / th
            v1 = (j + 1) / th
            for i in range(tw):
                r, g, b, a = pixels[i, j]
                if a == 0:
                    continue
                u0 = i / tw
                u1 = (i + 1) / tw

                def bilerp(u: float, v: float) -> tuple[float, float]:
                    tx = p00[0] * (1 - u) * (1 - v) + p10[0] * u * (1 - v) + p11[0] * u * v + p01[0] * (1 - u) * v
                    ty = p00[1] * (1 - u) * (1 - v) + p10[1] * u * (1 - v) + p11[1] * u * v + p01[1] * (1 - u) * v
                    return (tx, ty)

                poly = [bilerp(u0, v0), bilerp(u1, v0), bilerp(u1, v1), bilerp(u0, v1)]
                # Slight overlap eliminates hairline seams between adjacent face texels
                cx_p = sum(p[0] for p in poly) / 4.0
                cy_p = sum(p[1] for p in poly) / 4.0
                poly = [
                    (p[0] + (p[0] - cx_p) * 0.08, p[1] + (p[1] - cy_p) * 0.08)
                    for p in poly
                ]
                draw.polygon(poly, fill=(r, g, b, a))

    # Draw in back-to-front painter's order (left = +Z front? Wait: camera at (+, +, +))
    # With yaw=45: x' = (x-z)/sqrt2, z' = (x+z)/sqrt2 (closer to camera when larger)
    # Visible faces: +Y (top), -X? Let's verify:
    # corner (+hs, +hs, +hs) is front-most center-bottom? Actually for (0,0,0) center:
    # +X goes right-up/down: rx = +cy > 0 (screen right), rz = +sy > 0 (closer)
    # +Z goes left: rx = -sy < 0 (screen left), rz = +cy > 0 (closer)
    # So Left visible face is +Z (front face of MC head!), Right visible face is +X (right side of MC head!), Top is +Y!
    out = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))

    # Top (+Y): tex top-left (-hs, +hs, -hs), top-right (+hs, +hs, -hs), bot-right (+hs, +hs, +hs), bot-left (-hs, +hs, +hs)
    # Left/Front (+Z): tex top-left (-hs, +hs, +hs), top-right (+hs, +hs, +hs), bot-right (+hs, -hs, +hs), bot-left (-hs, -hs, +hs)
    # Right (+X): tex top-left (+hs, +hs, +hs), top-right (+hs, +hs, -hs), bot-right (+hs, -hs, -hs), bot-left (+hs, -hs, +hs)
    faces = [
        (left, proj(-hs, hs, hs), proj(hs, hs, hs), proj(hs, -hs, hs), proj(-hs, -hs, hs), shade_left),
        (right, proj(hs, hs, hs), proj(hs, hs, -hs), proj(hs, -hs, -hs), proj(hs, -hs, hs), shade_right),
        (top, proj(-hs, hs, -hs), proj(hs, hs, -hs), proj(hs, hs, hs), proj(-hs, hs, hs), shade_top),
    ]
    for tex, p00, p10, p11, p01, sh in faces:
        layer = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))
        paint_face(layer, tex, p00, p10, p11, p01, sh)
        out.alpha_composite(layer)
    return out


def render_skull_iso(skin: Image.Image, out_size: int = 64) -> Image.Image:
    """Render a 64x64 or 64x32 MC player skin head (inner + hat overlay) as an isometric 3D icon."""
    s = skin.convert("RGBA")
    work = max(256, out_size * 2)

    # Inner head layer
    top_in = s.crop((8, 0, 16, 8))
    front_in = s.crop((8, 8, 16, 16))
    right_in = s.crop((16, 8, 24, 16))

    base = render_iso_box(top_in, front_in, right_in, canvas_size=work, scale_mul=0.92)

    # Hat / outer overlay layer (slightly larger cube)
    top_hat = s.crop((40, 0, 48, 8))
    front_hat = s.crop((40, 8, 48, 16))
    right_hat = s.crop((48, 8, 56, 16))
    has_hat = any(
        face.getchannel("A").getextrema()[1] > 0
        for face in (top_hat, front_hat, right_hat)
    )
    if has_hat:
        hat = render_iso_box(top_hat, front_hat, right_hat, canvas_size=work, scale_mul=1.02)
        base.alpha_composite(hat)

    # Trim transparent border with slight padding and fit into out_size square
    bbox = base.getbbox()
    if bbox:
        base = base.crop(bbox)
    bw, bh = base.size
    pad = max(2, out_size // 16)
    max_side = out_size - pad * 2
    ratio = min(max_side / max(1, bw), max_side / max(1, bh))
    nw, nh = max(1, int(round(bw * ratio))), max(1, int(round(bh * ratio)))
    resample = Image.Resampling.NEAREST if out_size <= 64 else Image.Resampling.LANCZOS
    resized = base.resize((nw, nh), resample)
    canvas = Image.new("RGBA", (out_size, out_size), (0, 0, 0, 0))
    canvas.alpha_composite(resized, ((out_size - nw) // 2, (out_size - nh) // 2))
    return canvas


def render_block_iso(
    top: Image.Image,
    side_left: Image.Image | None = None,
    side_right: Image.Image | None = None,
    out_size: int = 64,
) -> Image.Image:
    t = first_frame_square(top)
    l = first_frame_square(side_left if side_left is not None else top)
    r = first_frame_square(side_right if side_right is not None else l)
    work = max(256, out_size * 2)
    base = render_iso_box(t, l, r, canvas_size=work, scale_mul=0.98)
    bbox = base.getbbox()
    if bbox:
        base = base.crop(bbox)
    bw, bh = base.size
    pad = max(2, out_size // 16)
    max_side = out_size - pad * 2
    ratio = min(max_side / max(1, bw), max_side / max(1, bh))
    nw, nh = max(1, int(round(bw * ratio))), max(1, int(round(bh * ratio)))
    resized = base.resize((nw, nh), Image.Resampling.NEAREST if out_size <= 64 else Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (out_size, out_size), (0, 0, 0, 0))
    canvas.alpha_composite(resized, ((out_size - nw) // 2, (out_size - nh) // 2))
    return canvas


def render_humanoid_3d(skin: Image.Image, out_w: int = 180, out_h: int = 240) -> Image.Image:
    """Render a 64x64 MC player skin in a crisp 3/4 isometric standing pose."""
    s = skin.convert("RGBA")
    work = 512
    canvas = Image.new("RGBA", (work, work), (0, 0, 0, 0))

    # Camera looking from front-right slightly above
    yaw = math.radians(28.0)
    pitch = math.radians(16.0)
    cy, sy = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)
    scale = 11.5

    def to_cam(vx: float, vy: float, vz: float) -> tuple[float, float, float]:
        rx = vx * cy - vz * sy
        rz = vx * sy + vz * cy
        ry = vy * cp - rz * sp
        depth = vy * sp + rz * cp
        return (work * 0.5 + rx * scale, work * 0.52 - ry * scale, depth)

    def add_box(
        quads: list[tuple[float, list[tuple[float, float]], Image.Image, float]],
        cx: float, cy_b: float, cz: float,
        w: float, h: float, d: float,
        uv: dict[str, tuple[int, int, int, int]],
        arm_tilt_deg: float = 0.0,
        pivot_y: float = 0.0,
    ):
        hw, hh, hd = w * 0.5, h * 0.5, d * 0.5
        ang = math.radians(arm_tilt_deg)
        ca, sa = math.cos(ang), math.sin(ang)

        def xf(lx: float, ly: float, lz: float) -> tuple[float, float, float]:
            px, py, pz = cx + lx, cy_b + ly, cz + lz
            if arm_tilt_deg != 0.0:
                dy = py - pivot_y
                ny = pivot_y + dy * ca - pz * sa
                nz = dy * sa + pz * ca
                py, pz = ny, nz
            return to_cam(px, py, pz)

        face_defs = [
            ("front", (-hw, hh, hd), (hw, hh, hd), (hw, -hh, hd), (-hw, -hh, hd), 0.96),
            ("back", (hw, hh, -hd), (-hw, hh, -hd), (-hw, -hh, -hd), (hw, -hh, -hd), 0.72),
            ("right", (hw, hh, hd), (hw, hh, -hd), (hw, -hh, -hd), (hw, -hh, hd), 0.74),
            ("left", (-hw, hh, -hd), (-hw, hh, hd), (-hw, -hh, hd), (-hw, -hh, -hd), 0.80),
            ("top", (-hw, hh, -hd), (hw, hh, -hd), (hw, hh, hd), (-hw, hh, hd), 1.00),
            ("bottom", (-hw, -hh, hd), (hw, -hh, hd), (hw, -hh, -hd), (-hw, -hh, -hd), 0.55),
        ]
        for key, a0, a1, a2, a3, shade in face_defs:
            if key not in uv:
                continue
            tex = s.crop(uv[key])
            if tex.getchannel("A").getextrema()[1] == 0:
                continue
            pts3 = [xf(*a0), xf(*a1), xf(*a2), xf(*a3)]
            # Backface cull in screen space
            p0, p1, p2 = pts3[0], pts3[1], pts3[2]
            cross = (p1[0] - p0[0]) * (p2[1] - p0[1]) - (p1[1] - p0[1]) * (p2[0] - p0[0])
            if cross <= 0:
                continue
            avg_depth = sum(p[2] for p in pts3) / 4.0
            quads.append((avg_depth, [(p[0], p[1]) for p in pts3], tex, shade))

    def std_box_uv(ox: int, oy: int, w: int, h: int, d: int) -> dict[str, tuple[int, int, int, int]]:
        return {
            "top": (ox + d, oy, ox + d + w, oy + d),
            "bottom": (ox + d + w, oy, ox + d + 2 * w, oy + d),
            "left": (ox, oy + d, ox + d, oy + d + h),
            "front": (ox + d, oy + d, ox + d + w, oy + d + h),
            "right": (ox + d + w, oy + d, ox + 2 * d + w, oy + d + h),
            "back": (ox + 2 * d + w, oy + d, ox + 2 * d + 2 * w, oy + d + h),
        }

    quads: list[tuple[float, list[tuple[float, float]], Image.Image, float]] = []
    # Vertical coordinates in MC pixels (0 = waist, +12 = neck, +20 = head top, -12 = feet)
    # Right Leg (-X side facing viewer's left)
    add_box(quads, -2, -6, 0, 4, 12, 4, std_box_uv(0, 16, 4, 12, 4))
    add_box(quads, -2, -6, 0, 4.5, 12.5, 4.5, std_box_uv(0, 32, 4, 12, 4))
    # Left Leg (+X)
    add_box(quads, 2, -6, 0, 4, 12, 4, std_box_uv(16, 48, 4, 12, 4))
    add_box(quads, 2, -6, 0, 4.5, 12.5, 4.5, std_box_uv(0, 48, 4, 12, 4))
    # Torso
    add_box(quads, 0, 6, 0, 8, 12, 4, std_box_uv(16, 16, 8, 12, 4))
    add_box(quads, 0, 6, 0, 8.5, 12.5, 4.5, std_box_uv(16, 32, 8, 12, 4))
    # Right Arm (slightly swung forward)
    add_box(quads, -6, 6, 0, 4, 12, 4, std_box_uv(40, 16, 4, 12, 4), arm_tilt_deg=-10, pivot_y=10)
    add_box(quads, -6, 6, 0, 4.5, 12.5, 4.5, std_box_uv(40, 32, 4, 12, 4), arm_tilt_deg=-10, pivot_y=10)
    # Left Arm (slightly swung back)
    add_box(quads, 6, 6, 0, 4, 12, 4, std_box_uv(32, 48, 4, 12, 4), arm_tilt_deg=12, pivot_y=10)
    add_box(quads, 6, 6, 0, 4.5, 12.5, 4.5, std_box_uv(48, 48, 4, 12, 4), arm_tilt_deg=12, pivot_y=10)
    # Head
    add_box(quads, 0, 16, 0, 8, 8, 8, std_box_uv(0, 0, 8, 8, 8))
    add_box(quads, 0, 16, 0, 9.0, 9.0, 9.0, std_box_uv(32, 0, 8, 8, 8))

    quads.sort(key=lambda item: item[0])
    for _depth, pts, tex, shade in quads:
        p00, p10, p11, p01 = pts
        layer = Image.new("RGBA", (work, work), (0, 0, 0, 0))
        draw = ImageDraw.Draw(layer)
        st = shade_image(tex, shade)
        tw, th = st.size
        px = st.load()
        for j in range(th):
            v0, v1 = j / th, (j + 1) / th
            for i in range(tw):
                r, g, b, a = px[i, j]
                if a == 0:
                    continue
                u0, u1 = i / tw, (i + 1) / tw

                def bl(u: float, v: float) -> tuple[float, float]:
                    return (
                        p00[0] * (1 - u) * (1 - v) + p10[0] * u * (1 - v) + p11[0] * u * v + p01[0] * (1 - u) * v,
                        p00[1] * (1 - u) * (1 - v) + p10[1] * u * (1 - v) + p11[1] * u * v + p01[1] * (1 - u) * v,
                    )

                poly = [bl(u0, v0), bl(u1, v0), bl(u1, v1), bl(u0, v1)]
                cx_p = sum(p[0] for p in poly) / 4.0
                cy_p = sum(p[1] for p in poly) / 4.0
                poly = [(p[0] + (p[0] - cx_p) * 0.08, p[1] + (p[1] - cy_p) * 0.08) for p in poly]
                draw.polygon(poly, fill=(r, g, b, a))
        canvas.alpha_composite(layer)

    bbox = canvas.getbbox()
    if bbox:
        canvas = canvas.crop(bbox)
    bw, bh = canvas.size
    pad = 8
    ratio = min((out_w - pad * 2) / max(1, bw), (out_h - pad * 2) / max(1, bh))
    nw, nh = max(1, int(round(bw * ratio))), max(1, int(round(bh * ratio)))
    resized = canvas.resize((nw, nh), Image.Resampling.LANCZOS)
    out = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    out.alpha_composite(resized, ((out_w - nw) // 2, (out_h - nh) // 2))
    return out


def fit_square(img: Image.Image, size: int, pad: int = 2, nearest: bool = False) -> Image.Image:
    bbox = img.getbbox()
    if bbox:
        img = img.crop(bbox)
    bw, bh = img.size
    avail = max(1, size - pad * 2)
    ratio = min(avail / max(1, bw), avail / max(1, bh))
    nw, nh = max(1, int(round(bw * ratio))), max(1, int(round(bh * ratio)))
    resample = Image.Resampling.NEAREST if nearest else Image.Resampling.LANCZOS
    resized = img.resize((nw, nh), resample)
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.alpha_composite(resized, ((size - nw) // 2, (size - nh) // 2))
    return out


def fit_rect(img: Image.Image, out_w: int, out_h: int, pad: int = 8) -> Image.Image:
    bbox = img.getbbox()
    if bbox:
        img = img.crop(bbox)
    bw, bh = img.size
    ratio = min(max(1, out_w - pad * 2) / max(1, bw), max(1, out_h - pad * 2) / max(1, bh))
    nw, nh = max(1, int(round(bw * ratio))), max(1, int(round(bh * ratio)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    out = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    out.alpha_composite(resized, ((out_w - nw) // 2, (out_h - nh) // 2))
    return out


def save_png(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    img.convert("RGBA").save(path, "PNG", optimize=True)
    print(f"  [OK] {path.relative_to(ROOT)} ({img.size[0]}x{img.size[1]})")


def save_preview(img: Image.Image, name: str) -> None:
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    img.convert("RGBA").save(PREVIEW_DIR / name, "PNG")


def upscale_nearest(img: Image.Image, size: int) -> Image.Image:
    return first_frame_square(img).resize((size, size), Image.Resampling.NEAREST)


def with_alpha_scale(img: Image.Image, factor: float) -> Image.Image:
    r, g, b, a = img.convert("RGBA").split()
    a = a.point(lambda v: int(round(v * factor)))
    return Image.merge("RGBA", (r, g, b, a))


def tint_multiply(img: Image.Image, rgb: tuple[int, int, int]) -> Image.Image:
    r, g, b, a = img.convert("RGBA").split()
    r = r.point(lambda v: v * rgb[0] // 255)
    g = g.point(lambda v: v * rgb[1] // 255)
    b = b.point(lambda v: v * rgb[2] // 255)
    return Image.merge("RGBA", (r, g, b, a))


def build_ex_wall() -> Image.Image:
    """Build a seamless 512x128 Rift/End-themed brick wall from vanilla MC blocks."""
    crying = first_frame_square(fetch_mc_texture("block/crying_obsidian.png")).resize((32, 32), Image.Resampling.NEAREST)
    obsidian = first_frame_square(fetch_mc_texture("block/obsidian.png")).resize((32, 32), Image.Resampling.NEAREST)
    purpur = first_frame_square(fetch_mc_texture("block/purpur_block.png")).resize((32, 32), Image.Resampling.NEAREST)
    pillar = first_frame_square(fetch_mc_texture("block/purpur_pillar.png")).resize((32, 32), Image.Resampling.NEAREST)
    amethyst = first_frame_square(fetch_mc_texture("block/amethyst_block.png")).resize((32, 32), Image.Resampling.NEAREST)

    # Darken slightly so bullet visibility stays high
    crying = shade_image(crying, 0.78)
    obsidian = shade_image(obsidian, 0.85)
    purpur = shade_image(purpur, 0.56)
    pillar = shade_image(pillar, 0.60)
    amethyst = shade_image(amethyst, 0.62)

    wall = Image.new("RGBA", (512, 128), (0, 0, 0, 255))
    for gy in range(4):
        for gx in range(16):
            if gx % 8 == 0:
                tile = pillar
            elif gy == 0 or gy == 3:
                tile = obsidian if (gx + gy) % 3 else crying
            elif gy == 2 and (gx % 4 == 2):
                tile = amethyst
            elif (gx + gy) % 5 == 0:
                tile = crying
            else:
                tile = purpur
            wall.alpha_composite(tile, (gx * 32, gy * 32))
    return wall


def build_citadel_glass() -> Image.Image:
    """Build a 576x670 translucent stained-glass overlay from vanilla MC purple & magenta glass."""
    purple = first_frame_square(fetch_mc_texture("block/purple_stained_glass.png")).resize((48, 48), Image.Resampling.NEAREST)
    magenta = first_frame_square(fetch_mc_texture("block/magenta_stained_glass.png")).resize((48, 48), Image.Resampling.NEAREST)
    black_g = first_frame_square(fetch_mc_texture("block/black_stained_glass.png")).resize((48, 48), Image.Resampling.NEAREST)

    canvas = Image.new("RGBA", (576, 670), (20, 14, 38, 178))
    tile_layer = Image.new("RGBA", (576, 670), (0, 0, 0, 0))
    cols = (576 + 47) // 48
    rows = (670 + 47) // 48
    for gy in range(rows):
        for gx in range(cols):
            dist_edge = min(gx, cols - 1 - gx)
            if dist_edge <= 1:
                tile = black_g
            elif (gx + gy) % 3 == 0:
                tile = magenta
            else:
                tile = purple
            tile_layer.alpha_composite(with_alpha_scale(tile, 0.28), (gx * 48, gy * 48))

    # Subtle vertical dusk darkening gradient to keep bullets crisp
    grad = Image.new("RGBA", (576, 670), (0, 0, 0, 0))
    gd = ImageDraw.Draw(grad)
    for y in range(670):
        t = y / 669.0
        a = int(125 + 65 * t)
        gd.line([(0, y), (576, y)], fill=(14, 10, 30, a))
    canvas.alpha_composite(tile_layer)
    canvas.alpha_composite(grad)
    return canvas


def build_storm_pillar_tile() -> Image.Image:
    bricks = first_frame_square(fetch_mc_texture("block/stone_bricks.png"))
    chiseled = first_frame_square(fetch_mc_texture("block/chiseled_stone_bricks.png"))
    tile = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    tile.alpha_composite(bricks, (0, 0))
    tile.alpha_composite(bricks, (16, 0))
    tile.alpha_composite(chiseled, (0, 16))
    tile.alpha_composite(chiseled, (16, 16))
    return tile


def main() -> int:
    def fetch_sb_or_skull(wiki_file: str, skull_key: str, out_size: int = 64, pad: int = 2) -> Image.Image:
        try:
            return fit_square(fetch_skyblock_wiki_image(wiki_file), out_size, pad=pad)
        except Exception as exc:
            print(f"  [WARN] SkyBlock Wiki {wiki_file} failed ({exc}), using verified Mojang skull {skull_key}")
            return render_skull_iso(fetch_skull_skin(skull_key), out_size=out_size)

    print("=== 1. Pickups (assets/sprites/pickups) ===")
    save_png(upscale_nearest(fetch_mc_texture("item/redstone.png"), 64), ASSETS / "sprites/pickups/power_small.png")
    redstone_block_tex = fetch_mc_texture("block/redstone_block.png")
    save_png(render_block_iso(redstone_block_tex, out_size=64), ASSETS / "sprites/pickups/power_big.png")

    coin_small = fetch_sb_or_skull("Coins.png", "sb_coin_silver", out_size=64, pad=2)
    coin_big = fetch_sb_or_skull("Coins_(Gold).png", "sb_coin_gold", out_size=64, pad=2)
    save_png(coin_small, ASSETS / "sprites/pickups/coin_small.png")
    save_png(coin_big, ASSETS / "sprites/pickups/coin_big.png")

    print("=== 2. Ex-stage enemies (assets/sprites/enemies/stage_ex) ===")
    save_png(fit_square(fetch_skyblock_wiki_image("Slime.png"), 160, pad=8), ASSETS / "sprites/enemies/stage_ex/globowl.png")
    save_png(fit_square(fetch_skyblock_wiki_image("Blobbercyst.png"), 160, pad=6), ASSETS / "sprites/enemies/stage_ex/blobbercyst.png")
    save_png(fit_square(fetch_skyblock_wiki_image("Silverfish.png"), 160, pad=8), ASSETS / "sprites/enemies/stage_ex/vermin.png")
    save_png(fit_square(fetch_skyblock_wiki_image("Shy.png"), 160, pad=8), ASSETS / "sprites/enemies/stage_ex/crux.png")
    save_png(fit_rect(fetch_skyblock_wiki_image("Fledgling.png"), 180, 240, pad=8), ASSETS / "sprites/enemies/stage_ex/vampire.png")

    print("=== 3. Skill sprites (assets/sprites/skills) ===")
    try:
        creeper = fit_square(fetch_wiki_image("Creeper_JE2_BE1.png"), 128, pad=4)
    except Exception:
        creeper = fit_square(fetch_wiki_image("Creeper_JE3_BE1.png"), 128, pad=4)
    save_png(creeper, ASSETS / "sprites/skills/wither_cloak_creeper.png")

    save_png(render_skull_iso(fetch_skull_skin("bonzo_balloon_red"), out_size=64), ASSETS / "sprites/skills/bonzo_balloon_red.png")
    save_png(render_skull_iso(fetch_skull_skin("bonzo_balloon_yellow"), out_size=64), ASSETS / "sprites/skills/bonzo_balloon_yellow.png")
    save_png(render_skull_iso(fetch_skull_skin("bonzo_balloon_blue"), out_size=64), ASSETS / "sprites/skills/bonzo_balloon_blue.png")
    save_png(fetch_sb_or_skull("Living_Metal_Heart.png", "living_metal_heart", out_size=64, pad=2), ASSETS / "sprites/skills/living_metal_heart.png")
    save_png(render_block_iso(fetch_mc_texture("block/lapis_block.png"), out_size=64), ASSETS / "sprites/skills/living_snake_lapis.png")
    save_png(render_block_iso(fetch_mc_texture("block/light_blue_stained_glass.png"), out_size=64), ASSETS / "sprites/skills/living_snake_frozen.png")

    print("=== 4. Stage 5 mechanism sprites (assets/sprites/stage5) ===")
    tnt_img = fit_square(fetch_wiki_image("TNT_JE3_BE2.png"), 96, pad=4)
    save_png(tnt_img, ASSETS / "sprites/stage5/tnt.png")
    save_png(build_storm_pillar_tile(), ASSETS / "sprites/stage5/storm_pillar_tile.png")
    sea_lantern_top = first_frame_square(fetch_mc_texture("block/sea_lantern.png"))
    save_png(upscale_nearest(sea_lantern_top, 64), ASSETS / "sprites/stage5/storm_pillar_cap.png")

    lamp_off = first_frame_square(fetch_mc_texture("block/redstone_lamp.png"))
    lamp_on = first_frame_square(fetch_mc_texture("block/redstone_lamp_on.png"))
    save_png(render_block_iso(lamp_off, out_size=64), ASSETS / "sprites/stage5/terminal_off.png")
    save_png(render_block_iso(lamp_on, out_size=64), ASSETS / "sprites/stage5/terminal_on.png")

    print("=== 5. Ex-stage background wall & glass ===")
    save_png(build_ex_wall(), ASSETS / "backgrounds/stage_ex/wall.png")
    save_png(build_citadel_glass(), ASSETS / "backgrounds/stage_ex/citadel_glass.png")

    print("=== 6. UI icons (assets/gui/mc_icons, 64x64 crisp nearest) ===")
    icons_dir = ASSETS / "gui/mc_icons"
    icons_dir.mkdir(parents=True, exist_ok=True)

    # 3D block UI icons
    for name, wiki_file, fallback_block in [
        ("chest", "Chest_(S)_JE2.png", "block/oak_planks.png"),
        ("ender_chest", "Ender_Chest_JE2_BE2.png", "block/obsidian.png"),
        ("anvil", "Anvil_JE3_BE3.png", "block/iron_block.png"),
    ]:
        try:
            save_png(fit_square(fetch_wiki_image(wiki_file), 64, pad=2), icons_dir / f"{name}.png")
        except Exception as exc:
            print(f"  [WARN] {wiki_file} failed ({exc}), rendering fallback block")
            save_png(render_block_iso(fetch_mc_texture(fallback_block), out_size=64), icons_dir / f"{name}.png")

    save_png(render_block_iso(fetch_mc_texture("block/lime_terracotta.png"), out_size=64), icons_dir / "terracotta_lime.png")
    save_png(render_block_iso(fetch_mc_texture("block/red_terracotta.png"), out_size=64), icons_dir / "terracotta_red.png")

    # Vanilla 16x16 items -> 64x64 nearest
    item_map = {
        "emerald": "item/emerald.png",
        "diamond": "item/diamond.png",
        "gold_ingot": "item/gold_ingot.png",
        "ender_pearl": "item/ender_pearl.png",
        "hopper": "item/hopper.png",
        "book": "item/book.png",
        "clock": "item/clock_00.png",
        "apple_gold": "item/golden_apple.png",
        "armor": "item/diamond_chestplate.png",
        "helmet": "item/diamond_helmet.png",
        "nether_star": "item/nether_star.png",
        "sword": "item/diamond_sword.png",
        "barrier": "item/barrier.png",
        "clear_x": "item/barrier.png",
        "slot_helmet": "item/empty_armor_slot_helmet.png",
        "slot_chestplate": "item/empty_armor_slot_chestplate.png",
        "slot_leggings": "item/empty_armor_slot_leggings.png",
        "slot_boots": "item/empty_armor_slot_boots.png",
        "slot_weapon": "item/empty_slot_sword.png",
        "slot_accessory": "item/empty_armor_slot_shield.png",
    }
    for out_name, mc_rel in item_map.items():
        try:
            save_png(upscale_nearest(fetch_mc_texture(mc_rel), 64), icons_dir / f"{out_name}.png")
        except Exception as exc:
            print(f"  [WARN] {mc_rel} failed: {exc}")

    # Potion: bottle + cyan overlay
    bottle = fetch_mc_texture("item/potion.png")
    overlay = tint_multiply(fetch_mc_texture("item/potion_overlay.png"), (60, 215, 245))
    bottle.alpha_composite(overlay)
    save_png(upscale_nearest(bottle, 64), icons_dir / "potion.png")

    # Arrows rotated from vanilla diagonal item/arrow.png (tip points top-right = +45° from right-up)
    arrow_src = fetch_mc_texture("item/arrow.png").resize((64, 64), Image.Resampling.NEAREST)
    save_png(arrow_src.rotate(-45, resample=Image.Resampling.NEAREST), icons_dir / "arrow_right.png")
    save_png(arrow_src.rotate(135, resample=Image.Resampling.NEAREST), icons_dir / "arrow_left.png")

    # Authentic SkyBlock coin, accessory bag & sack of sacks
    save_png(coin_big, icons_dir / "coin.png")
    save_png(fetch_sb_or_skull("Accessory_Bag.png", "accessory_bag", out_size=64, pad=2), icons_dir / "ring.png")
    save_png(fit_square(fetch_skyblock_wiki_image("Sack_of_Sacks.png"), 64, pad=2), icons_dir / "bag.png")

    # Stained glass panes (translucent SkyBlock style)
    pane_map = {
        "pane_black": "block/black_stained_glass.png",
        "pane_red": "block/red_stained_glass.png",
        "pane_lime": "block/lime_stained_glass.png",
        "pane_lightgray": "block/light_gray_stained_glass.png",
        "pane_purple": "block/purple_stained_glass.png",
        "pane_yellow": "block/yellow_stained_glass.png",
    }
    for out_name, mc_rel in pane_map.items():
        glass = with_alpha_scale(fetch_mc_texture(mc_rel), 0.78)
        save_png(upscale_nearest(glass, 64), icons_dir / f"{out_name}.png")

    # HUD heart & bomb icons
    heart_bg = fetch_mc_texture("gui/sprites/hud/heart/container.png")
    heart_fg = fetch_mc_texture("gui/sprites/hud/heart/full.png")
    heart_bg.alpha_composite(heart_fg)
    save_png(upscale_nearest(heart_bg, 64), icons_dir / "hud_heart.png")
    save_png(upscale_nearest(fetch_mc_texture("item/nether_star.png"), 64), icons_dir / "hud_bomb.png")

    print("=== 7. Combat particles (assets/sprites/particles/mc) ===")
    p_dir = ASSETS / "sprites/particles/mc"
    p_dir.mkdir(parents=True, exist_ok=True)
    save_png(first_frame_square(fetch_mc_texture("particle/critical_hit.png")), p_dir / "critical_hit.png")
    save_png(first_frame_square(fetch_mc_texture("particle/damage.png")), p_dir / "damage.png")
    stone_tex = first_frame_square(fetch_mc_texture("block/stone.png"))
    save_png(stone_tex, p_dir / "crumb_base.png")

    print("=== 8. Simplified 3D block textures ===")
    bedrock = shade_image(first_frame_square(fetch_mc_texture("block/bedrock.png")), 0.65)
    save_png(bedrock.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage6/witherking3d/bedrock_dark.png")
    lava_top = first_frame_square(fetch_mc_texture("block/lava_still.png"))
    save_png(lava_top.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage6/witherking3d/lava_block.png")
    orange_wool = first_frame_square(fetch_mc_texture("block/orange_wool.png"))
    save_png(orange_wool.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage6/witherking3d/orange_wool.png")
    andesite = first_frame_square(fetch_mc_texture("block/andesite.png"))
    save_png(andesite.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage6/witherking3d/pale_stone.png")
    save_png(sea_lantern_top.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage4/sadan3d/sea_lantern.png")

    skel_entity = fetch_mc_texture("entity/skeleton/skeleton.png")
    skel_face = skel_entity.crop((8, 8, 16, 16)).convert("RGBA")
    save_png(skel_face.resize((256, 256), Image.Resampling.NEAREST), ASSETS / "backgrounds/stage3/catacombs3d/skeleton_skull.png")

    print("=== DONE ===")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
