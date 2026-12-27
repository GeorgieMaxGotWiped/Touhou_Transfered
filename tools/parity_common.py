"""源版只读导入与对拍工具定位。"""
from __future__ import annotations

import os
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
EXTRA_LIMITS = ((900, 1440, 3600), (1500, 1600, 1720, 2200, 1900, 1900))
DEFAULT_SOURCE = r"D:\pyz\my thingses\Touhou"
DEFAULT_GODOT = (
    r"F:\pyz\tools\Godot-4.7.2\Godot_v4.7.2-stable_mono_win64"
    r"\Godot_v4.7.2-stable_mono_win64.exe"
)


def find_godot() -> str:
    path = os.environ.get("TOUHOU_GODOT", "").strip()
    hint = ROOT / "godot_path.txt"
    if not path and hint.is_file():
        path = next((line.strip().strip('"') for line in hint.read_text(encoding="utf-8-sig").splitlines()
                     if line.strip()), "")
    return path or DEFAULT_GODOT


def source_root() -> Path:
    return Path(os.environ.get("TOUHOU_SOURCE", "").strip() or DEFAULT_SOURCE).expanduser().resolve()


def source_available() -> bool:
    root = source_root() / "src"
    return (root / "engine/settings.py").is_file() and (root / "systems/item_system.py").is_file()


def source_hint() -> str:
    return (f"找不到完整的源版目录 {source_root()}。请设置 TOUHOU_SOURCE 指向含 src 的根目录，"
            "或用 run_all_checks.py 复用有效缓存（不加 --recollect），或使用 --selftest-only。")


def use_source() -> None:
    if not source_available():
        raise SystemExit(source_hint())
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(source_root()))
