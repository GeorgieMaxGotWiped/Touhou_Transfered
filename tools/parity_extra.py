"""Capture the Python Ex spell cards from a shared starting position.

Both versions start each card at the settled position (288, 120). The
player normally stays at (288, 560), with a scripted shot for Wizard
Brawl. Pass --moving-player to exercise aimed volleys and moving hazards.
"""

import argparse
import json
import math
import os
from pathlib import Path
from types import SimpleNamespace

from parity_common import EXTRA_LIMITS, use_source

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
use_source()

import pygame

pygame.init()
pygame.display.set_mode((1, 1))

from src.entities.bullet import BulletManager
from src.stages.stage_ex import ExtraStageTheRift
from src.ui.menu import PlayingState

KINDS = {"circle": 0, "rice": 1, "arrow": 2, "big": 3, "big_orb": 4, "knife": 5,
         "beam": 6, "laser": 7, "scale": 8}


def trace(boss, index, frames, moving):
    dt = 1 / 60
    manager = BulletManager()
    orb_test = SimpleNamespace(bullet_manager=manager, player=SimpleNamespace(can_be_hit=lambda: False))
    boss.x, boss.y = 288, 120
    boss.entering = False
    boss.arm_combat(0)
    boss.current_spell_idx = index
    card = boss.spell_cards[index]
    boss.hp = round(card.hp_threshold * boss.max_hp)
    boss._start_spell(card)
    for frame in range(1, frames + 1):
        player = (288 + 180 * math.sin(frame / 74), 470 + 154 * math.sin(frame / 98)) if moving else (288, 560)
        manager.update(dt, *player)
        boss.update(dt, manager, *player)
        shot_orb = boss.name == "Wizardman" and index == 1 and frame == 321
        if shot_orb:
            orb = next(b for b in manager.enemy_bullets if b.alive and b.shootable and b.cancel_timer == 0)
            orb.hp = 0
            PlayingState._explode_shootable_orb(orb_test, orb)
        live = [bullet for bullet in manager.enemy_bullets if bullet.alive and bullet.cancel_timer == 0]
        bullets = [bullet for bullet in live if not bullet.harmless]
        row = [
            frame, card.timer, boss.x, boss.y, boss.current_spell is card,
            getattr(boss, "spell_timer_hold", 0), len(bullets),
            sum(b.x for b in bullets), sum(b.y for b in bullets),
            sum(b.vx for b in bullets), sum(b.vy for b in bullets),
        ]
        if frame == 1 or frame % 60 == 0 or shot_orb or (boss.name == "Wizardman" and index == 1 and frame == 322) or boss.current_spell is not card:
            row.append([[KINDS[b.bullet_type], b.x, b.y, b.vx, b.vy, b.harmless] for b in live])
        yield row
        if boss.current_spell is not card:
            break


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    parser.add_argument("frames", type=int, nargs="?", default=0, help="override the frame limit per card")
    parser.add_argument("--moving-player", action="store_true", help="move the player on a deterministic route")
    options = parser.parse_args()
    options.out.parent.mkdir(parents=True, exist_ok=True)
    with options.out.open("w", encoding="utf-8") as output:
        for boss_index, group in enumerate(EXTRA_LIMITS):
            for index, limit in enumerate(group):
                stage = ExtraStageTheRift()
                if boss_index == 0:
                    stage.setup_mid_boss()
                    boss = stage.mid_boss
                else:
                    stage.setup_boss()
                    boss = stage.boss
                card = boss.spell_cards[index]
                print(json.dumps([boss_index, index, card.name, options.moving_player],
                                 ensure_ascii=False), file=output)
                count = 0
                for row in trace(boss, index, options.frames or limit, options.moving_player):
                    print(json.dumps(row, separators=(",", ":")), file=output)
                    count += 1
                print(f"{boss.name} / {card.name}: {count} frames")


if __name__ == "__main__":
    main()
