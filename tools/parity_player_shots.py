#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从源版采一份「自机射击」对拍数据（C2 自机弹验收用）。

不跑关卡：按机体分别模拟一段开火（火力从 0 爬到满、低速/高速交替），
每帧记录场上所有自机弹的完整状态。Godot 侧 --parity-player-shots 用
PlayerShotEmitter 回放同一组输入并逐帧比对。

物品系统（Loving / Terminator / Spirit Bow / Necrotic）属于 M3，
这里一律按"什么都没装"取值，C# 侧的 PlayerShotContext 也是同样口径。

用法：
    python tools/parity_player_shots.py <输出.jsonl> [帧数]
"""

from __future__ import annotations

import json
import math
import os
import sys

from parity_common import use_source


CHARACTERS = ["frozen_blaze", "mage", "archer", "tank"]

FIRE_EVERY = 4          # 源版 PLAYER_SHOOT_COOLDOWN 的节奏


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-player-shots.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 160

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.entities import bullet as bm
    from src.engine import settings as cfg

    dt = 1.0 / 60.0
    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)

    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "player_shots",
            "frames": frames,
            "dt": dt,
            "characters": CHARACTERS,
            "fire_every": FIRE_EVERY,
        }, ensure_ascii=False) + "\n")

        for key in CHARACTERS:
            cfg.set_player_character(key)
            spec = cfg.player_character_shot_spec(key)
            manager = bm.BulletManager()

            explosive_timer = 0
            mage_ray_timer = 0
            homing_skip = False
            damage_mult = cfg.player_damage_mult(key)

            for frame in range(frames):
                px = 288.0 + 90.0 * math.sin(frame * 0.021)
                py = 590.0 + 12.0 * math.sin(frame * 0.05)
                power = min(400, (frame // 2) * 8)
                focused = (frame // 26) % 2 == 1

                manager.update(dt, px, py)

                if explosive_timer > 0:
                    explosive_timer -= 1
                if mage_ray_timer > 0:
                    mage_ray_timer -= 1

                if frame % FIRE_EVERY == 0:
                    base_damage = cfg.BULLET_PLAYER_DAMAGE * damage_mult
                    lines = cfg.player_shot_count(spec, power // 100, 0)
                    pxb = px
                    pyb = py - 8

                    center = cfg.player_shot_center_spec(spec)
                    center_idx = -1
                    if center is not None:
                        interval = center["interval"]
                        if interval <= 0 or explosive_timer <= 0:
                            center_idx = cfg.player_shot_center_index(
                                spec, lines, focused)
                            if interval > 0:
                                explosive_timer = interval

                    styles = [cfg.player_shot_line_style(spec, i, lines)
                              for i in range(lines)]
                    spawn = cfg.player_shot_spawn_offsets(spec, lines, focused)
                    for idx, ((dx, dy), (_, tilt_deg)) in enumerate(zip(
                            spawn, cfg.player_shot_lines(spec, lines, focused))):
                        bx = pxb + dx
                        by = pyb + dy
                        if abs(tilt_deg) < 1e-6:
                            b = bm.create_player_bullet(bx, by)
                        else:
                            vx, vy = cfg.player_shot_velocity(tilt_deg)
                            b = bm.create_player_bullet(bx, by, vx, vy)
                        b.manager = manager
                        style = styles[idx]
                        if style is not None:
                            if style["path"]:
                                b.player_sprite_path = style["path"]
                                b.player_sprite_angle = style["angle"]
                            b.player_sprite_size = style["size"]
                            b.aim_x = style["aim_x"]
                            b.aim_range = style["aim_range"]
                        if idx == center_idx:
                            b.player_sprite_path = center["path"]
                            b.player_sprite_angle = center["angle"]
                            b.clear_radius_on_hit = center["clear_radius"]
                        b.damage = base_damage
                        b.homing = False
                        b.pierce = bool(spec.get("pierce"))
                        manager.add_player_bullet(b)

                    ray = cfg.player_shot_ray_spec(spec)
                    if ray is not None and mage_ray_timer <= 0:
                        speed = cfg.BULLET_PLAYER_SPEED
                        for dx, dy in cfg.player_shot_ray_offsets(spec, lines, focused):
                            heading = cfg.player_shot_ray_heading(spec, dx)
                            b = bm.create_player_bullet(
                                pxb + dx, pyb + dy,
                                vx=math.cos(heading) * speed,
                                vy=math.sin(heading) * speed)
                            b.manager = manager
                            b.ray_length = ray["length"]
                            b.player_sprite_path = ray["path"]
                            b.player_sprite_size = ray["size"]
                            b.lifetime = ray["frames"]
                            b.damage = base_damage * ray["damage_mult"]
                            b.pierce = bool(spec.get("pierce"))
                            manager.add_player_bullet(b)
                        mage_ray_timer = ray["interval"]

                    if spec.get("tracking", True) and power >= 15:
                        track_count = cfg.player_shot_tracking_columns(spec)
                        full_power = power >= 400
                        if full_power or not homing_skip:
                            ratio = (1 / 3 + (1 / 3) * (power - 15) / (400 - 15))
                            dmg_mult = cfg.player_shot_tracking_damage_mult(spec)
                            offsets = cfg.player_shot_tracking_offsets(spec, track_count)
                            for index, off in enumerate(offsets):
                                vx, vy = cfg.player_shot_tracking_velocity(
                                    spec, index, track_count)
                                hb = bm.create_player_bullet(
                                    pxb + off, pyb - 4, vx, vy, homing=True)
                                hb.damage = base_damage * ratio * dmg_mult
                                manager.add_player_bullet(hb)
                        if not full_power:
                            homing_skip = not homing_skip

                rows = []
                for b in manager.player_bullets:
                    sprite = os.path.basename(b.player_sprite_path) \
                        if b.player_sprite_path else ""
                    rows.append([
                        round(b.x, 6), round(b.y, 6),
                        round(b.vx, 6), round(b.vy, 6),
                        round(b.damage, 6), round(b.ray_length, 6),
                        int(b.lifetime),
                        1 if b.pierce else 0,
                        1 if b.homing else 0,
                        round(b.aim_x, 6),
                        int(b.player_sprite_size or 0),
                        sprite,
                    ])

                f.write(json.dumps({
                    "c": key, "f": frame,
                    "px": round(px, 6), "py": round(py, 6),
                    "power": power, "focused": focused,
                    "n": len(rows), "b": rows,
                }, ensure_ascii=False) + "\n")

    print(f"已写出 {out}  {frames} 帧 × {len(CHARACTERS)} 机体")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
