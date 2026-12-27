"""C4 敌机与波次对拍：源版采集参考数据。

覆盖五个兵种（妖精 / 侧入齐射 / 灵体 / 守卫 4 档 / 唤魂者）+ 顺序波次 + 定时波次，
逐帧记录每个在场敌人的位置、血量、存活、入场可见性，以及该帧新生成的敌弹参数。

用法：
    python tools/parity_enemies.py previews/m2/parity-enemies.jsonl 400
"""

import json
import math
import os
import sys

from parity_common import use_source

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")

use_source()

import pygame  # noqa: E402

pygame.init()
pygame.display.set_mode((1, 1))

from src.entities import bullet as bullet_mod  # noqa: E402
from src.entities.enemy import (  # noqa: E402
    EnemyManager,
    EnemyWave,
    FairyEnemy,
    FairyVolleyEnemy,
    GraveCasterEnemy,
    GuardEnemy,
    SpiritEnemy,
)
from src.engine import settings as cfg  # noqa: E402


# ---------------------------------------------------------------- 场景定义

def build_scene():
    """返回 (manager, 敌人 id 表)。id 按创建顺序编号，C# 端必须用同样顺序。"""
    manager = EnemyManager()
    ids = []

    def tag(enemies):
        for e in enemies:
            e._tid = len(ids)
            ids.append(e)
        return enemies

    # --- 顺序波次：延迟 20 帧，三只下潜妖精 ---
    wave1 = EnemyWave(tag([
        FairyEnemy(100.0, -20.0),
        FairyEnemy(288.0, -46.0),
        FairyEnemy(470.0, -20.0),
    ]), delay=20, name="fairy_row")
    manager.add_wave(wave1)

    # --- 顺序波次 2：斜向 + 正弦，延迟 60（上一波清空前不会出场）---
    wave2 = EnemyWave(tag([
        FairyEnemy(60.0, -30.0, "linear"),
        FairyEnemy(288.0, -30.0, "sin"),
        SpiritEnemy(500.0, -30.0),
    ]), delay=60, name="mixed")
    for e in wave2.enemies[:1]:
        e.vx = 0.9
        e.vy = 0.7
    manager.add_wave(wave2)

    # --- 定时波次：左右夹击齐射妖精（sprint → brake → cruise）---
    manager.add_timed_wave(1, EnemyWave(tag([
        FairyVolleyEnemy(-30.0, 90.0, volley_index=0, side="left"),
        FairyVolleyEnemy(-30.0, 120.0, volley_index=1, side="left"),
        FairyVolleyEnemy(606.0, 90.0, volley_index=2, side="right"),
        FairyVolleyEnemy(606.0, 120.0, volley_index=3, side="right"),
    ]), delay=0, name="volley"))

    # --- 定时波次：灵体散射 ---
    manager.add_timed_wave(30, EnemyWave(tag([
        SpiritEnemy(150.0, -20.0),
        SpiritEnemy(420.0, -20.0, "strafe"),
    ]), name="spirits"))

    # --- 定时波次：守卫 1/2 档 ---
    manager.add_timed_wave(90, EnemyWave(tag([
        GuardEnemy(288.0, -30.0, guard_tier=1),
    ]), name="guard1"))
    manager.add_timed_wave(150, EnemyWave(tag([
        GuardEnemy(150.0, -30.0, guard_tier=2),
        GuardEnemy(430.0, -30.0, guard_tier=2),
    ]), name="guard2"))

    # --- 定时波次：守卫 3/4 档 + 唤魂者，覆盖螺旋与连发环 ---
    manager.add_timed_wave(210, EnemyWave(tag([
        GuardEnemy(200.0, -30.0, guard_tier=3),
    ]), name="guard3"))
    manager.add_timed_wave(250, EnemyWave(tag([
        GraveCasterEnemy(288.0, -30.0, deploy_y=165.0, ring_count=14),
    ]), name="caster"))
    manager.add_timed_wave(300, EnemyWave(tag([
        GuardEnemy(288.0, -30.0, guard_tier=4),
    ]), name="guard4"))

    return manager, ids


def wave_spec(manager, ids):
    """把场景导成 C# 端可重建的描述（不含位置，位置由帧记录给出）。"""
    def enemy_spec(e):
        item = {"id": e._tid, "x": e.x, "y": e.y}
        if isinstance(e, GraveCasterEnemy):
            item.update(c="caster", deploy_y=e.deploy_y, rings=e.ring_count)
        elif isinstance(e, GuardEnemy):
            item.update(c="guard", tier=e.guard_tier)
        elif isinstance(e, FairyVolleyEnemy):
            item.update(c="volley", ix=e.volley_index, stagger=e.volley_stagger,
                        shoot_timer=e.shoot_timer, side=e.side,
                        ways=e.aimed_way_count, spread=e.aimed_spread,
                        interval=e.shoot_interval)
        elif isinstance(e, SpiritEnemy):
            item.update(c="spirit", move=e.move_pattern)
        elif isinstance(e, FairyEnemy):
            item.update(c="fairy", move=e.move_pattern, vx=e.vx, vy=e.vy)
        else:
            item.update(c="base", move=e.move_pattern, vx=e.vx, vy=e.vy)
        return item

    waves = [{"delay": w.delay, "enemies": [enemy_spec(e) for e in w.enemies]}
             for w in manager.waves]
    timed = [{"t": t, "enemies": [enemy_spec(e) for e in w.enemies]}
             for t, w in manager.timed_waves]
    return waves, timed


def player_track(frames):
    """玩家轨迹预先算成表，避免两端公式的浮点差异。"""
    track = []
    for t in range(frames):
        px = 288.0 + 150.0 * math.sin(t * 0.021)
        py = 540.0 + 70.0 * math.sin(t * 0.013)
        track.append([round(px, 6), round(py, 6)])
    return track


# ---------------------------------------------------------------- 主流程

def main():
    out_path = sys.argv[1] if len(sys.argv) > 1 else "previews/m2/parity-enemies.jsonl"
    frames = int(sys.argv[2]) if len(sys.argv) > 2 else 400

    manager, ids = build_scene()
    waves, timed = wave_spec(manager, ids)
    track = player_track(frames)

    bm = bullet_mod.BulletManager()
    dt = 1.0 / 60.0

    # 击破计划：让第一波按时清空，顺序波次才会推进到下一波（sin / linear 兵种）。
    # 两端都用 take_damage(极大值)，因此 defense 除法也在对拍范围内。
    kill = {0: 90, 1: 100, 2: 110}

    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as fp:
        fp.write(json.dumps({
            "kind": "meta",
            "frames": frames,
            "waves": waves,
            "timed": timed,
            "player": track,
            "count": len(ids),
            "kill": [[k, v] for k, v in sorted(kill.items())],
        }, ensure_ascii=False) + "\n")

        seen = 0
        for t in range(frames):
            px, py = track[t]
            for kill_id, at in kill.items():
                if t + 1 == at:
                    ids[kill_id].take_damage(1e9)

            manager.update(dt, bm, px, py, stage_time=t + 1)

            active = [
                [e._tid,
                 round(e.x, 6), round(e.y, 6),
                 round(e.hp, 6), 1 if e.alive else 0,
                 e.age, 1 if e.entry_done else 0,
                 str(getattr(e, "drop_phase", "") or "")]
                for e in manager.active_enemies
            ]

            fresh = []
            for b in bm.enemy_bullets[seen:]:
                fresh.append([
                    round(b.x, 6), round(b.y, 6),
                    round(b.vx, 6), round(b.vy, 6),
                    b.bullet_type, round(b.radius, 6),
                    round(getattr(b, "turn_rate", 0.0), 8),
                    round(getattr(b, "brake", 0.0), 8),
                    getattr(getattr(b, "owner", None), "_tid", -1),
                ])
            seen = len(bm.enemy_bullets)

            fp.write(json.dumps({"f": t + 1, "e": active, "s": fresh}) + "\n")

    print(f"写出 {frames} 帧，{len(ids)} 个敌人 → {out_path}")


if __name__ == "__main__":
    main()
