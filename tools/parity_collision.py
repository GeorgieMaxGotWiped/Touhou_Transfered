#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从源版采一份「碰撞结算」对拍数据（C3 验收用）。

跑的不是整个关卡，而是把 `_check_collisions()` 里与碰撞有关的三个块原样搬过来：
  1. 自机弹 vs 敌人（y 分桶 + 椭圆判定 + 瞬发射线 + 穿透弹）
  2. 敌弹 vs 自机（只记第一发，命中后 break）
  3. 擦弹（**只在低速时**判定）

目标是**真的** FairyEnemy 对象——判定椭圆由 `get_hitbox()` 按贴图透明像素算出来，
不是脚本另写一套。判定盒半轴、每发弹的碰撞半径都随数据一起导出，Godot 侧照抄这些
数值重建对象，于是对拍比的是「结算逻辑」而不是「判定半径怎么算」。

事件的 id 用**添加顺序**编号（源版弹没有 id）。Godot 的 BulletManager 也是按
Add* 调用的顺序发号，两边同一个生成顺序就必然对齐。

用法：
    python tools/parity_collision.py <输出.jsonl> [帧数]
"""

from __future__ import annotations

import json
import math
import os
import sys

from parity_common import use_source


DT = 1.0 / 60.0
FIRE_EVERY = 4

# 目标伤害倍率：源版 `_target_damage_mult`（道具加成）。这里固定成三个值，
# 让「倍率参与伤害结算」这条路径也被覆盖到。
TARGET_MULTS = [1.0, 1.0, 1.5, 1.0, 1.0, 2.0]


def main() -> int:
    out = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-collision.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 420

    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
    use_source()

    import pygame

    pygame.init()
    pygame.display.set_mode((1, 1))

    from src.entities import bullet as bm
    from src.entities.enemy import FairyEnemy, Enemy
    from src.engine import settings as cfg

    os.makedirs(os.path.dirname(os.path.abspath(out)) or ".", exist_ok=True)

    # --- 目标：四只贴图妖精（椭圆判定）+ 一只无贴图敌人（圆判定回退）+ 一只厚血 ---
    targets = [
        FairyEnemy(180.0, 380.0),
        FairyEnemy(288.0, 350.0),
        FairyEnemy(396.0, 380.0),
        FairyEnemy(240.0, 300.0),
        Enemy(340.0, 300.0, hp=240, size=14, sprite_paths=[]),
        FairyEnemy(288.0, 250.0),
    ]
    # 血量分两档：第 0 只很薄（保证「击破」事件出现），其余够厚，
    # 让整段 420 帧里持续有命中结算——否则目标一死完，后半程就什么都测不到了。
    hp_plan = [40.0, 900.0, 900.0, 900.0, 1200.0, 2400.0]
    for i, t in enumerate(targets):
        t.hp = hp_plan[i]
        t.max_hp = t.hp
        t.defense = 1.0

    meta_targets = []
    for t in targets:
        box = t.get_hitbox()
        rx = box[2]
        ry = box[3] if len(box) > 3 else box[2]
        meta_targets.append({"x": t.x, "y": t.y, "rx": rx, "ry": ry,
                             "hp": t.hp, "ellipse": len(box) > 3})

    manager = bm.BulletManager()
    player = type("P", (), {})()
    player.x = 288.0
    player.y = 540.0
    player.hitbox_radius = cfg.PLAYER_HITBOX_RADIUS
    player.graze_radius = cfg.PLAYER_GRAZE_RADIUS
    player.focused = False
    player.invincible = 0
    player.spell_invincible = False
    player.dead = False

    def can_be_hit():
        return player.invincible <= 0 and not player.spell_invincible and not player.dead

    def hit_player():
        player.invincible = 120

    # 事件 id：源版弹没有 id，按 add 顺序发号（Godot 侧同序）
    counter = {"next": 0}
    orig_add_player = manager.add_player_bullet
    orig_add_enemy = manager.add_enemy_bullet

    def add_player(b):
        b.pid = counter["next"]
        counter["next"] += 1
        orig_add_player(b)

    def add_enemy(b):
        b.pid = counter["next"]
        counter["next"] += 1
        orig_add_enemy(b)

    manager.add_player_bullet = add_player
    manager.add_enemy_bullet = add_enemy

    with open(out, "w", encoding="utf-8") as f:
        f.write(json.dumps({
            "kind": "meta",
            "scenario": "collision",
            "frames": frames,
            "dt": DT,
            "hitbox_radius": player.hitbox_radius,
            "graze_radius": player.graze_radius,
            "targets": meta_targets,
            "mults": TARGET_MULTS,
        }, ensure_ascii=False) + "\n")

        for frame in range(frames):
            px = 288.0 + 110.0 * math.sin(frame * 0.019)
            py = 520.0 + 42.0 * math.sin(frame * 0.031)
            focused = (frame // 18) % 2 == 1
            player.x, player.y = px, py
            player.focused = focused
            # 源版 player.update 每帧递减无敌（对应 C# PlayerState.Step）
            if player.invincible > 0:
                player.invincible -= 1

            manager.update(DT, px, py)

            spawn = []

            # --- 自机弹：常规 / 穿透 / 瞬发射线三种 ---
            if frame % FIRE_EVERY == 0:
                for i, dx in enumerate((-14.0, 0.0, 14.0)):
                    b = bm.create_player_bullet(px + dx, py - 8, vx=dx * 0.02, vy=-9.0)
                    b.pierce = (i == 2)
                    b.damage = 10.0 if i != 2 else 6.0
                    add_player(b)
                    spawn.append(["p", round(b.x, 6), round(b.y, 6),
                                  round(b.vx, 6), round(b.vy, 6),
                                  b.bullet_type, round(b.radius, 6),
                                  round(b.collision_radius, 6), round(b.damage, 6),
                                  1 if b.pierce else 0, 0.0, int(b.lifetime), 0.0])

            if frame % 24 == 6:
                for dx in (-10.0, 10.0):
                    b = bm.create_player_bullet(px + dx, py - 12, vx=0.0, vy=-11.0)
                    b.ray_length = 320.0
                    b.damage = 12.0
                    b.lifetime = 18
                    add_player(b)
                    spawn.append(["p", round(b.x, 6), round(b.y, 6),
                                  round(b.vx, 6), round(b.vy, 6),
                                  b.bullet_type, round(b.radius, 6),
                                  round(b.collision_radius, 6), round(b.damage, 6),
                                  0, round(b.ray_length, 6), int(b.lifetime), 0.0])

            # --- 敌弹：环形弹负责擦弹（从玩家身边擦过），瞄准弹负责命中 ---
            if frame % 26 == 0:
                cx, cy = 288.0, 120.0
                for i in range(18):
                    a = i * math.tau / 18 + frame * 0.01
                    b = bm.create_bullet_angle(cx, cy, a, 2.4, bm.Bullet.TYPE_CIRCLE,
                                               radius=4.0)
                    add_enemy(b)
                    spawn.append(["e", round(b.x, 6), round(b.y, 6),
                                  round(b.vx, 6), round(b.vy, 6),
                                  b.bullet_type, round(b.radius, 6),
                                  round(b.collision_radius, 6), 0.0, 0,
                                  0.0, int(b.lifetime), 0.0])

            if frame % 11 == 0:
                for ox in (-90.0, 0.0, 90.0):
                    b = bm.create_bullet_aimed(288.0 + ox, 150.0, px, py, 2.2,
                                               bm.Bullet.TYPE_RICE, radius=3.0)
                    add_enemy(b)
                    spawn.append(["e", round(b.x, 6), round(b.y, 6),
                                  round(b.vx, 6), round(b.vy, 6),
                                  b.bullet_type, round(b.radius, 6),
                                  round(b.collision_radius, 6), 0.0, 0,
                                  0.0, int(b.lifetime), 0.0])

            # 贴着玩家头顶撒一圈：必定有一发垂直穿过去，保证「命中自机」被覆盖到
            if frame % 60 == 20:
                for i in range(12):
                    a = i * math.tau / 12 - math.pi / 2
                    b = bm.create_bullet_angle(px, py - 70.0, a, 2.6,
                                               bm.Bullet.TYPE_CIRCLE, radius=4.0)
                    add_enemy(b)
                    spawn.append(["e", round(b.x, 6), round(b.y, 6),
                                  round(b.vx, 6), round(b.vy, 6),
                                  b.bullet_type, round(b.radius, 6),
                                  round(b.collision_radius, 6), 0.0, 0,
                                  0.0, int(b.lifetime), 0.0])

            # 飞行激光：负责「线段判定」这条分支
            if frame % 90 == 30:
                b = bm.create_traveling_laser(px, 300.0, math.pi / 2, speed=5.0, radius=3.0)
                add_enemy(b)
                spawn.append(["e", round(b.x, 6), round(b.y, 6),
                              round(b.vx, 6), round(b.vy, 6),
                              b.bullet_type, round(b.radius, 6),
                              round(b.collision_radius, 6), 0.0, 0,
                              round(b.laser_half_length, 6), int(b.lifetime),
                              round(b.laser_exit_distance, 6)])

            events = []

            # === 1. 自机弹 vs 敌人（源版 _check_collisions 的对应块）===
            enemies = [t for t in targets if t.alive]
            max_bullet_radius = 0.0
            for pb in manager.player_bullets:
                if not pb.is_ray:
                    max_bullet_radius = max(max_bullet_radius, pb.collision_radius)

            collision_cell = 64.0
            enemy_bins = {}
            if enemies and manager.player_bullets:
                for idx, enemy in enumerate(targets):
                    if not enemy.alive:
                        continue
                    box = enemy.get_hitbox()
                    hrx = box[2]
                    hry = box[3] if len(box) > 3 else box[2]
                    top = box[1] - hry - max_bullet_radius
                    bottom = box[1] + hry + max_bullet_radius
                    for cell in range(int(math.floor(top / collision_cell)),
                                      int(math.floor(bottom / collision_cell)) + 1):
                        enemy_bins.setdefault(cell, []).append((enemy, idx, hrx, hry))

            for pb in manager.player_bullets:
                if not pb.alive:
                    continue
                if pb.is_ray:
                    candidates = [(e, i, 0.0, 0.0) for i, e in enumerate(targets)
                                  if e.alive]
                else:
                    candidates = enemy_bins.get(int(math.floor(pb.y / collision_cell)), ())
                for enemy, idx, hrx, hry in candidates:
                    if not enemy.alive:
                        continue
                    if pb.is_ray:
                        hit = pb.ray_hits(enemy)
                    else:
                        reach = pb.collision_radius
                        if (abs(pb.x - enemy.x) > hrx + reach
                                or abs(pb.y - enemy.y) > hry + reach):
                            continue
                        hit = enemy.collides_with_bullet(pb.x, pb.y, reach)
                    if not hit:
                        continue
                    if not pb.try_hit(enemy):
                        continue
                    dmg = pb.damage * TARGET_MULTS[idx]
                    killed = enemy.take_damage(dmg)
                    events.append(["hit", pb.pid, idx, round(dmg, 6)])
                    events.append(["kill" if killed else "dmg", pb.pid, idx, round(dmg, 6)])
                    if not pb.pierce:
                        break

            # === 2. 敌弹 vs 自机 ===
            if can_be_hit():
                for eb in manager.enemy_bullets:
                    if eb.cancel_timer > 0 or eb.harmless:
                        continue
                    if eb.hits_player(player.x, player.y, player.hitbox_radius):
                        hit_player()
                        events.append(["phit", eb.pid, -1, 0.0])
                        break

            # === 3. 擦弹（只在低速）===
            if player.focused:
                for eb in manager.enemy_bullets:
                    if eb.grazed or eb.cancel_timer > 0 or eb.harmless:
                        continue
                    dist_sq = (eb.x - player.x) ** 2 + (eb.y - player.y) ** 2
                    if (dist_sq < (player.graze_radius + eb.collision_radius) ** 2
                            and dist_sq > (player.hitbox_radius + eb.collision_radius) ** 2):
                        eb.grazed = True
                        events.append(["graze", eb.pid, -1, 0.0])

            # 清理死亡弹（源版在 _sync_battle_fx 里做；这里同帧结算完就清）
            manager.player_bullets = [b for b in manager.player_bullets if b.alive]
            manager.enemy_bullets = [b for b in manager.enemy_bullets if b.alive]

            f.write(json.dumps({
                "f": frame,
                "px": round(px, 6), "py": round(py, 6),
                "focused": focused,
                "hp": [round(t.hp, 6) if t.alive else 0.0 for t in targets],
                "spawn": spawn,
                "ev": events,
            }, ensure_ascii=False) + "\n")

    print(f"已写出 {out}  {frames} 帧")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
