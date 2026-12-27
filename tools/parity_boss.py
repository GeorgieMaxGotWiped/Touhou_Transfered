"""C5 Boss 符卡容器对拍：源版采集参考数据。

三个 Boss 场景分别覆盖：
  hp_flow     —— 常规血量流：非符 → 血阈值开符 → 打穿 → 非符 → … → Last Spell（时符超时）
  time_flow   —— 非符靠时间触发开符；符卡超时（auto_break_frames）自动击破
  direct_next —— 结符后不插非符直接开下一张

每帧记录 Boss 状态机快照 + 该帧新生成的敌弹参数。
带随机的符卡（Last Spell 的追踪雨）同步导出随机数序列，C# 端按脚本回放。

用法：
    python tools/parity_boss.py previews/m2/parity-boss.jsonl 900
"""

import json
import math
import os
import random
import sys

from parity_common import use_source

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")

use_source()

import pygame  # noqa: E402

pygame.init()
pygame.display.set_mode((1, 1))

from src.entities import boss as boss_mod  # noqa: E402
from src.entities import bullet as bullet_mod  # noqa: E402
from src.engine import settings as cfg  # noqa: E402

COLOR_BLUE = cfg.COLOR_BLUE


def _spell(name, func, hp=None, end_hp=None, direct_next=False,
           time_spell=False, auto_break=None):
    return boss_mod.SpellCard(name, func, hp_threshold=hp,
                              end_hp_threshold=end_hp,
                              direct_next=direct_next, time_spell=time_spell,
                              auto_break_frames=auto_break)


def build_hp_flow():
    # non_spell_min_duration：压到阈值后仍要等这么久才开符（真实关卡都会设）
    boss = boss_mod.Boss("TestA", 3000, x=288.0, y=100.0,
                         size=20, non_spell_level=1, non_spell_min_duration=30)
    boss.non_spell_duration = 120
    boss.spell_cards = [
        _spell("Spell A1", boss_mod.spell_spiral_wave, hp=0.75),
        _spell("Spell A2", boss_mod.spell_cross_rings, hp=0.50),
        _spell("Spell A3", boss_mod.spell_laser_web, hp=0.25),
    ]
    boss.set_last_spell(_spell("Last A", boss_mod.spell_rain_homing,
                               hp=0.0, time_spell=True, auto_break=180))
    return boss


def build_time_flow():
    boss = boss_mod.Boss("TestB", 2400, x=288.0, y=100.0,
                         size=20, non_spell_level=2)
    boss.non_spell_duration = 40          # 比打到阈值快 → 靠时间开符
    boss.spell_cards = [
        # 超时击破：end_hp_threshold 决定打到哪里算结符
        _spell("Spell B1", boss_mod.spell_cross_rings, hp=0.10,
               end_hp=0.40, auto_break=120),
        _spell("Spell B2", boss_mod.spell_spiral_wave, hp=0.60, auto_break=90),
    ]
    boss.set_last_spell(_spell("Last B", boss_mod.spell_laser_web,
                               hp=0.0, time_spell=True, auto_break=120))
    return boss


def build_direct_next():
    boss = boss_mod.Boss("TestC", 2000, x=288.0, y=100.0,
                         size=20, non_spell_level=0)
    boss.non_spell_duration = 60
    boss.spell_cards = [
        _spell("Spell C1", boss_mod.spell_spiral_wave, hp=0.80, direct_next=True),
        _spell("Spell C2", boss_mod.spell_cross_rings, hp=0.40),
    ]
    boss.set_last_spell(_spell("Last C", boss_mod.spell_rain_homing,
                               hp=0.0, time_spell=True, auto_break=120))
    return boss


SCENES = [
    {"name": "hp_flow", "build": build_hp_flow, "damage": 12.0},
    {"name": "time_flow", "build": build_time_flow, "damage": 14.0},
    {"name": "direct_next", "build": build_direct_next, "damage": 16.0},
]


def player_track(frames):
    track = []
    for t in range(frames):
        px = 288.0 + 130.0 * math.sin(t * 0.019)
        py = 540.0 + 60.0 * math.sin(t * 0.011)
        track.append([round(px, 6), round(py, 6)])
    return track


def run_scene(scene, frames):
    random.seed(20261107)
    boss = scene["build"]()
    bm = bullet_mod.BulletManager()
    dt = 1.0 / 60.0
    track = player_track(frames)

    rows = []
    rands = []
    seen = 0
    for t in range(frames):
        px, py = track[t]
        if boss.alive:
            boss.take_damage(scene["damage"])
        before = len(rands)
        boss.update(dt, bm, px, py)
        # 记录本帧消耗的随机数（源版 random.uniform 底层调 random()）
        rows.append({
            "f": t + 1,
            "s": [
                str(boss.phase),
                round(boss.hp, 4),
                boss.current_spell_idx,
                boss.current_spell.timer if boss.current_spell else -1,
                round(boss.x, 6), round(boss.y, 6),
                1 if boss.alive else 0,
                1 if boss.invincible else 0,
                round(boss.resistance, 6),
                boss.non_spell_timer,
                1 if boss.spell_banner_active else 0,
                round(boss._ring_ns_budget or 0.0, 4),
                round(boss._ring_sp_budget or 0.0, 4),
            ],
            "b": [],
        })
        for b in bm.enemy_bullets[seen:]:
            rows[-1]["b"].append([
                round(b.x, 6), round(b.y, 6), round(b.vx, 6), round(b.vy, 6),
                b.bullet_type, round(b.radius, 6), round(b.turn_rate, 8),
            ])
        seen = len(bm.enemy_bullets)
        del before

    return rows, track


def main():
    out_path = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-boss.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 900

    # 随机序列：单独跑一遍「只摇随机数」的场景，把源版实际用到的值导出来。
    # 最简单可靠的做法是 monkey-patch random.uniform，把每次参数与结果记下来，
    # C# 端按 (a,b) 反推 u = (v-a)/(b-a) 一比一回放。
    recorded = []

    real_uniform = random.uniform

    def spy(a, b):
        v = real_uniform(a, b)
        recorded.append([round(a, 6), round(b, 6), round(v, 12)])
        return v

    random.uniform = spy

    scenes = []
    for scene in SCENES:
        recorded.clear()
        rows, track = run_scene(scene, frames)
        scenes.append({
            "name": scene["name"],
            "damage": scene["damage"],
            "player": track,
            "frames": (rows, None),
            "randoms": list(recorded),
        })

    random.uniform = real_uniform

    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as fp:
        fp.write(json.dumps({
            "kind": "meta",
            "frames": frames,
            "scenes": [
                {"name": s["name"], "damage": s["damage"],
                 "player": s["player"], "randoms": s["randoms"]}
                for s in scenes
            ],
        }, ensure_ascii=False) + "\n")

        for s in scenes:
            for row in s["frames"][0]:
                fp.write(json.dumps(row) + "\n")

    total = sum(len(s["frames"][0]) for s in scenes)
    print(f"写出 {len(scenes)} 个场景 × {frames} 帧 = {total} 行 → {out_path}")
    for s in scenes:
        print(f"  {s['name']}: 随机数 {len(s['randoms'])} 个")


if __name__ == "__main__":
    main()
