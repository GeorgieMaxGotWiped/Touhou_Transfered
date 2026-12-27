"""C6 整关对拍：采集第一至第四面的逐帧状态，以及第六面的关卡事件。

跑法：
    python tools/parity_stage.py previews/m3/parity-stage.jsonl 7000
    python tools/parity_stage.py previews/checks/stage2.jsonl 10000 --stage 2
    python tools/parity_stage.py previews/checks/stage4.jsonl --stage 4
    python tools/parity_stage.py previews/checks/stage6_bullets.jsonl --stage 6 --bullet-audit
    （Godot）--parity-stage previews/m3/parity-stage.jsonl

玩家固定站在 (288, 560) 不射击；为了走完所有阶段，脚本用两条确定性的
「外力」推动血量与清场：

  • 每 60 帧把在场小怪全部 take_damage(1e9)（模拟清场，让后段波次推进）；
  • Boss 开战后每帧承受固定伤害，依次触发符卡。四面巨符改打当前巨人，
    留出 180 帧攻击时间供落地、投石、激光与环弹完整出现。

两端跑同一套规则，因此比的是**关卡编排本身**：波次生成时刻、敌人行为、弹幕、
Boss 状态机、对话触发帧、通关时刻。

对话在两端都「立刻跳过」（相当于玩家一路按 Z）：源版在检测到 dialogue_active 时
记录事件并调用 on_dialogue_end / on_defeat_dialogue_end；C# 端在有战前对话的
Boss 登场时直接 ArmCombat(36)（源版 BOSS_COMBAT_DELAY）。
"""

import argparse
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

from src.entities import bullet as bullet_mod  # noqa: E402
from src.stages.stage1 import Stage1_SkyblockHub  # noqa: E402
from src.stages.stage2 import Stage2_DragonsNest  # noqa: E402
from src.stages.stage3 import Stage3_CatacombsF1  # noqa: E402
from src.stages.stage4 import Stage4_Catacombs  # noqa: E402
from src.stages.wave_overrides import apply_wave_override  # noqa: E402

FRAMES_DEFAULT = 7000
PLAYER_X = 288.0
PLAYER_Y = 560.0
BOSS_DPS_PER_FRAME = 24.0
ENEMY_CLEAR_EVERY = 60


def run(frames, stage_num):
    stage = {1: Stage1_SkyblockHub, 2: Stage2_DragonsNest,
             3: Stage3_CatacombsF1, 4: Stage4_Catacombs}[stage_num]()
    stage.background = None          # 背景是纯渲染，不参与对拍
    stage.setup_waves()
    if stage_num == 4 and not apply_wave_override(stage):
        raise RuntimeError("第四面参考数据需要源版已启用的正式波次表")

    bm = bullet_mod.BulletManager()
    dt = 1.0 / 60.0

    rows = []
    events = []
    last_phase = stage.phase

    for f in range(1, frames + 1):
        # 1) 弹幕推进（与 PlayingState 同序：先弹，再关卡）
        bm.update(dt, PLAYER_X, PLAYER_Y)

        # 2) 清场 / 输出：两端同一套确定性规则
        if f % ENEMY_CLEAR_EVERY == 0:
            for e in list(stage.enemy_manager.active_enemies):
                if e.alive:
                    e.take_damage(1e9)

        in_giant_spell = (stage_num == 4 and stage.phase == "boss"
                          and stage.boss.current_spell_idx == 1 and stage.boss.phase == "spell")
        if in_giant_spell:
            for giant in stage.get_active_enemies():
                if stage.boss.sadan_giant_state["t"] >= 180:
                    giant.take_damage(BOSS_DPS_PER_FRAME)
        else:
            for boss in (stage.mid_boss, stage.boss):
                if boss is not None and boss.alive and getattr(boss, "combat_enabled", True):
                    boss.take_damage(BOSS_DPS_PER_FRAME)

        # 3) 关卡推进（内部会推进小怪 / Boss / 阶段机）
        stage.update(dt, bm, PLAYER_X, PLAYER_Y)

        # 4) 对话：记录触发事件并立刻跳过（相当于一路按 Z）
        if stage.dialogue_active:
            # 二面自己的战前对话沿用 on_dialogue_end 的默认分支，未设置 event。
            events.append(["dialogue", f, stage.dialogue_event or "boss_pre"])
            event = stage.dialogue_event
            stage.dialogue_active = False
            if event == "boss_post":
                stage.on_defeat_dialogue_end()
            else:
                stage.on_dialogue_end()

        if stage.phase != last_phase:
            events.append(["phase", f, stage.phase])
            last_phase = stage.phase

        # 5) 记录本帧状态
        enemies = [
            [round(e.x, 6), round(e.y, 6), round(e.hp, 6), 1 if e.alive else 0, e.age]
            for e in stage.enemy_manager.active_enemies
        ]

        boss_row = None
        boss = stage.boss or stage.mid_boss
        if boss is not None:
            boss_row = [round(boss.hp, 6), round(boss.max_hp, 6), str(boss.phase),
                        int(getattr(boss, "current_spell_idx", 0)),
                        1 if boss.alive else 0]

        bullets = [bullet for bullet in bm.enemy_bullets if bullet.alive]
        row = {
            "f": f,
            "p": stage.phase,
            "e": enemies,
            "b": len(bullets),
            "bx": round(sum(b.x for b in bullets), 3),
            "by": round(sum(b.y for b in bullets), 3),
            "bh": boss_row,
        }
        if stage_num in (2, 3):
            row["bullets"] = [[round(b.x, 6), round(b.y, 6)] for b in bullets]
        rows.append(row)

    return rows, events


def bullet_snapshot(manager):
    """逐帧比较弹数、坐标和、以及均匀分布的最多 16 发单弹状态。"""
    alive = [bullet for bullet in manager.enemy_bullets if bullet.alive]
    count = len(alive)
    sample_count = min(16, count)
    indices = [i * (count - 1) // max(1, sample_count - 1) for i in range(sample_count)]
    return [count, round(sum(b.x for b in alive), 6), round(sum(b.y for b in alive), 6),
            [[round(b.x, 6), round(b.y, 6), round(b.vx, 6), round(b.vy, 6)]
             for b in (alive[index] for index in indices)]]


def run_stage5(frames):
    """立即完成对白，给每张符卡留出攻击时间，再推进连战。"""
    from src.stages.stage5 import Stage5_WitherLords, _livid_swap_positions

    stage = Stage5_WitherLords()
    stage.background = None
    stage.setup_waves()
    manager = bullet_mod.BulletManager()
    rows, spells = [], set()
    hold = 720
    for _ in range(frames):
        manager.update(1 / 60, PLAYER_X, PLAYER_Y)
        boss = stage.boss
        if boss is not None and boss.alive and boss.combat_enabled:
            card = boss.current_spell
            if card is not None and card.timer >= hold:
                if boss.name == "Goldor" and boss.current_spell_idx == 0:
                    # 机械符的实际终端操作另外有自检。此路线在相同帧推进到下一符。
                    boss._end_spell()
                elif boss.name == "Maxor" and boss.frenzy_state["mode"] == "frenzy":
                    # 以完成拾取为固定输入，保留其后的揭幕和螺旋弹幕。
                    for crystal in boss.frenzy_crystals:
                        crystal["collected"] = True
                    boss.frenzy_state["crystals_collected"] = len(boss.frenzy_crystals)
            if card is None or card.timer >= hold:
                boss.take_damage(BOSS_DPS_PER_FRAME)
        stage.update(1 / 60, manager, PLAYER_X, PLAYER_Y)
        # 源版把黑幕淡出时钟放在绘制中。无窗口采集仍推进这一帧的演出状态。
        if boss is not None and getattr(boss, "livid_blackout_frames", 0) > 0:
            boss.livid_blackout_frames -= 1
            if boss.livid_blackout_frames == 0 and boss.livid_swap_pending:
                _livid_swap_positions(boss)
                boss.livid_swap_pending = False
        while stage.dialogue_active:
            if stage.dialogue_is_defeat:
                stage.on_defeat_dialogue_end()
            else:
                stage.on_dialogue_end()
        boss = stage.boss
        if boss is not None and boss.current_spell is not None:
            spells.add((boss.name, boss.current_spell_idx))
        label = f"{boss.name} {boss.phase} {boss.current_spell_idx}" if boss is not None else stage.phase
        rows.append([label, round(boss.hp, 6) if boss is not None else None, bullet_snapshot(manager)])
        if stage.phase == "cleared":
            break
    else:
        raise SystemExit(f"第 5 面在 {frames} 帧内未通关，末态 {label}")
    if len(spells) != 10 or len({name for name, _ in spells}) != 8:
        raise SystemExit(f"第 5 面参考数据未覆盖八场和十张符卡：{sorted(spells)}")
    return rows, hold


def run_stage6(out_path, frames, bullet_audit):
    """固定清场节奏与伤害，记录每个阶段、攻击里程碑与符卡转换。"""
    from src.stages.stage6 import Stage6_FinalApproach

    random.seed(20261107)
    stage = Stage6_FinalApproach()
    stage.background = None
    stage.setup_waves()
    waves = list(stage.enemy_manager.timed_waves)
    bullets = bullet_mod.BulletManager()
    dt = 1.0 / 60.0
    events = []
    rows = []
    wisp_randoms = []
    combat_randoms = []
    previous = {}
    clear_every = 180
    hold_spell = 720
    real_uniform = random.uniform
    real_choice, real_random, real_randrange = random.choice, random.random, random.randrange
    combat_functions = {
        "_ghost_spell_storm", "_kaeman_withered_dragon_init", "_wd_statue_burst",
        "_atomize_spawn_residue", "_slumber_spawn_wave", "_slumber_color",
        "_slumber_release_convert", "_slumber_release_nova", "_slumber_release_erupt",
    }

    def record_uniform(a, b):
        value = real_uniform(a, b)
        caller = sys._getframe(1).f_code.co_name
        if caller == "_update_energy" and (a, b) in ((80, 496), (0, math.tau)):
            wisp_randoms.append((value - a) / (b - a))
        elif caller in combat_functions:
            combat_randoms.append((value - a) / (b - a))
        return value

    def record_random():
        value = real_random()
        if sys._getframe(1).f_code.co_name in combat_functions:
            combat_randoms.append(value)
        return value

    def record_choice(values):
        value = real_choice(values)
        if sys._getframe(1).f_code.co_name in combat_functions:
            combat_randoms.append((values.index(value) + 0.5) / len(values))
        return value

    def record_range(*args):
        value = real_randrange(*args)
        if sys._getframe(1).f_code.co_name in combat_functions:
            choices = range(*args)
            combat_randoms.append((choices.index(value) + 0.5) / len(choices))
        return value

    def note(kind, frame, value):
        if previous.get(kind) != value:
            events.append([kind, frame, value])
            previous[kind] = value

    for frame in range(1, frames + 1):
        bullets.update(dt, PLAYER_X, PLAYER_Y)
        if frame % clear_every == 0:
            for enemy in stage.enemy_manager.get_active_enemies():
                enemy.take_damage(1e9)
        boss = stage.boss
        if boss is not None and boss.alive and boss.combat_enabled:
            if boss.current_spell is None or boss.current_spell.timer >= hold_spell:
                boss.take_damage(BOSS_DPS_PER_FRAME)

        if bullet_audit:
            random.uniform, random.choice = record_uniform, record_choice
            random.random, random.randrange = record_random, record_range
        try:
            stage.update(dt, bullets, PLAYER_X, PLAYER_Y)
        finally:
            random.uniform, random.choice = real_uniform, real_choice
            random.random, random.randrange = real_random, real_randrange
        for start, wave in waves:
            if start == frame:
                if not wave.spawned:
                    raise RuntimeError(f"第 {frame} 帧未生成波次 {wave.name}")
                events.append(["wave", frame, f"{wave.name} {len(wave.enemies)}"])
        if stage.dialogue_active:
            if stage.dialogue_is_defeat:
                events.append(["dialogue", frame, "boss_post"])
                stage.on_defeat_dialogue_end()
            else:
                events.append(["dialogue", frame, "boss_pre"])
                stage.on_dialogue_end()

        note("phase", frame, stage.phase)
        note("skull", frame, stage.kaeman_skull["state"] if stage.kaeman_skull else "none")
        note("ghost", frame, stage.ghosts[-1]["id"] if stage.ghosts else "none")
        boss = stage.boss
        if boss is not None:
            phase = boss.phase if boss.alive else "defeated"
            note("boss", frame, f"{phase} {boss.current_spell_idx}")
            if boss.current_spell is not None and boss.current_spell.timer == 0:
                note("spell_hp", frame, str(round(boss.hp)))
            mechanic = stage6_mechanic(boss)
            if mechanic is not None:
                note("mechanic", frame, mechanic)
        if bullet_audit:
            label = f"Boss {boss.current_spell_idx} {boss.phase}" if boss is not None else stage.phase
            rows.append([label, bullet_snapshot(bullets)])
        if stage.phase == "cleared":
            break
    else:
        raise SystemExit(f"第六面在 {frames} 帧内未通关")

    spells = [value for kind, _, value in events if kind == "boss" and value.startswith("spell ")]
    if spells != [f"spell {i}" for i in range(6)]:
        raise SystemExit(f"第六面参考数据未覆盖六张符卡：{spells}")
    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as fp:
        fp.write(json.dumps({
            "kind": "meta", "stage": 6, "frames": frame, "player": [PLAYER_X, PLAYER_Y],
            "enemy_clear_every": clear_every, "boss_damage": BOSS_DPS_PER_FRAME,
            "hold_spell": hold_spell,
            "bullet_rows": len(rows),
            "wisp_randoms": wisp_randoms,
            "combat_randoms": combat_randoms,
        }) + "\n")
        for event in events:
            fp.write(json.dumps(event, ensure_ascii=False) + "\n")
        for row in rows:
            fp.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")
    print(f"第六面在第 {frame} 帧通关，写出 {len(events)} 条事件 → {out_path}")
    if bullet_audit:
        print(f"弹幕快照 {len(rows)} 帧，单弹抽样 {sum(len(snapshot[-1]) for _, snapshot in rows)} 发")


def stage6_mechanic(boss):
    if boss.kaeman_dominion:
        return f"dominion {len(boss.kaeman_dominion['border'])}"
    if boss.kaeman_relics:
        return "relics"
    if dragon := getattr(boss, "kaeman_dragon", None):
        if dive := dragon["dive"]:
            return f"dragon dive {dive['statue']}"
        if warning := dragon["telegraph"]:
            return f"dragon warning {warning['statue']}"
        return "dragon orbit"
    if (slash := getattr(boss, "kaeman_slash", None)) and slash["cracks"]:
        return "slash warning"
    if ray := getattr(boss, "kaeman_atomize", None):
        return f"ray {ray['beam_count']}" if ray["beam_active"] else "ray charge"
    if slumber := getattr(boss, "kaeman_slumber", None):
        return f"slumber {slumber['phase']} {slumber['cycle']}"
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out_path", nargs="?", default="previews/m3/parity-stage.jsonl")
    parser.add_argument("frames", nargs="?", type=int)
    parser.add_argument("--stage", type=int, choices=(1, 2, 3, 4, 5, 6), default=1)
    parser.add_argument("--bullet-audit", action="store_true", help="第六面追加逐帧弹幕审计")
    args = parser.parse_args()
    out_path = args.out_path
    default_frames = {1: FRAMES_DEFAULT, 2: 10000, 3: 8100, 4: 17500, 5: 22000, 6: 14000}
    frames = args.frames if args.frames is not None else default_frames[args.stage]
    if frames <= 0:
        parser.error("frames 必须大于 0")
    if args.stage == 6:
        run_stage6(out_path, frames, args.bullet_audit)
        return

    real_uniform = random.uniform
    recorded = []

    def spy(a, b):
        v = real_uniform(a, b)
        recorded.append([round(a, 6), round(b, 6), round(v, 12)])
        return v

    random.uniform = spy

    # random.choice 也要走同一条流：源版丝符用它挑散弹颜色，而 C# 端是
    # 「Uniform(0,1) 三等分」。这里把 choice 改写成基于 uniform 的实现，
    # 两端的随机消耗与结果就完全一致（choice 不含 uniform，靠 _randbelow，录不到）。
    real_choice = random.choice

    def choice_spy(seq):
        seq = list(seq)
        pick = spy(0.0, 1.0)
        return seq[min(len(seq) - 1, int(pick * len(seq)))]

    random.choice = choice_spy
    real_shuffle = random.shuffle
    real_sample = random.sample
    real_randint = random.randint
    real_random = random.random
    real_randrange = random.randrange

    def shuffle_spy(seq):
        for index in range(len(seq) - 1, 0, -1):
            chosen = int(spy(0.0, 1.0) * (index + 1))
            seq[index], seq[chosen] = seq[chosen], seq[index]

    def sample_spy(seq, count):
        if count != 2 or len(seq) != 4:
            raise ValueError("第四面只支持从四种招式中抽取两种")
        first = int(spy(0.0, 1.0) * len(seq))
        second = int(spy(0.0, 1.0) * (len(seq) - 1))
        return [seq[first], seq[second + (second >= first)]]

    if args.stage == 4:
        random.shuffle = shuffle_spy
        random.sample = sample_spy
        random.randint = lambda a, b: a + int(spy(0.0, 1.0) * (b - a + 1))
    if args.stage in (3, 5):
        random.random = lambda: spy(0.0, 1.0)
        random.randint = lambda a, b: a + int(spy(0.0, 1.0) * (b - a + 1))
        random.randrange = lambda *args: choice_spy(range(*args))
        random.shuffle = shuffle_spy

        def sample_in_order(seq, k):
            pool = list(seq)
            return [pool.pop(int(spy(0.0, 1.0) * len(pool))) for _ in range(k)]

        random.sample = sample_in_order
    random.seed(20261107)
    try:
        if args.stage == 5:
            rows, hold = run_stage5(frames)
        else:
            rows, events = run(frames, args.stage)
    finally:
        random.uniform = real_uniform
        random.choice = real_choice
        random.shuffle = real_shuffle
        random.sample = real_sample
        random.randint = real_randint
        random.random = real_random
        random.randrange = real_randrange

    if args.stage == 5:
        os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
        with open(out_path, "w", encoding="utf-8") as fp:
            fp.write(json.dumps({
                "kind": "meta", "stage": 5, "frames": len(rows), "player": [PLAYER_X, PLAYER_Y],
                "boss_damage": BOSS_DPS_PER_FRAME, "enemy_clear_every": 0,
                "hold_spell": hold, "randoms": recorded,
            }) + "\n")
            for row in rows:
                fp.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")
        print(f"第 5 面八场十符，弹幕快照 {len(rows)} 帧 → {out_path}")
        return

    if args.stage in (2, 3, 4):
        spells = {
            (row["p"], row["bh"][3])
            for row in rows if row["bh"] is not None and row["bh"][2] == "spell"
        }
        expected = {("mid_boss", 0), *(("boss", i) for i in range(5 if args.stage == 3 else 4))}
        if rows[-1]["p"] != "cleared" or spells != expected:
            raise SystemExit(f"第 {args.stage} 面参考数据未覆盖所有符卡及通关：{sorted(spells)}")

    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as fp:
        fp.write(json.dumps({
            "kind": "meta",
            "frames": len(rows),
            "stage": args.stage,
            "player": [PLAYER_X, PLAYER_Y],
            "boss_damage": BOSS_DPS_PER_FRAME,
            "enemy_clear_every": ENEMY_CLEAR_EVERY,
            "events": events,
            "randoms": recorded,
        }, ensure_ascii=False) + "\n")
        for row in rows:
            fp.write(json.dumps(row) + "\n")

    phases = {}
    for row in rows:
        phases[row["p"]] = phases.get(row["p"], 0) + 1
    print(f"写出 {len(rows)} 帧 → {out_path}")
    print("  阶段分布:", phases)
    print("  事件:", events[:12], "..." if len(events) > 12 else "")
    print(f"  随机数 {len(recorded)} 个，弹幕峰值 {max(r['b'] for r in rows)}")


if __name__ == "__main__":
    main()
