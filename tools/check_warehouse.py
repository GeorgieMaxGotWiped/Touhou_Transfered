#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""一次 Godot 启动完成所有固定样本的双向逐字节比对。--include-real 另读真档快照。"""

from __future__ import annotations

import argparse
import json
import tempfile
import subprocess
import sys
from pathlib import Path

from parity_common import ROOT, find_godot, source_available, source_hint, source_root, use_source

OUT_DIR = ROOT / "previews/checks/warehouse"
REFERENCE = ROOT / "tests/fixtures/warehouse"


def fixtures() -> dict[str, dict]:
    """存档样本：覆盖新格式 / 旧格式 / 空档 / 脏数据。"""
    return {
        # 新格式：条目自带 prefix；含未知物品、无效前缀、同物品多前缀
        "mixed": {
            "inventory": [
                {"id": "arack", "count": 3, "prefix": None},
                {"id": "arack", "count": 1, "prefix": "fabled"},
                {"id": "arack", "count": 2, "prefix": "withered"},
                {"id": "power_orb", "count": 12, "prefix": None},
                {"id": "bonzos_mask", "count": 2, "prefix": "no_such_prefix"},
                {"id": "unknown_item_xyz", "count": 5, "prefix": None},
                {"id": "heavy_armor_boots", "count": 1, "prefix": "ancient"},
            ],
            "equipment": {
                "helmet": {"id": "bonzos_mask", "prefix": None},
                "weapon": {"id": "arack", "prefix": "fabled"},
                "accessory": {"id": "baby_yeti_pet", "prefix": "loving"},
            },
            "coins": 123456,
            "reforges": {"arack": "fabled"},
        },
        # 旧格式：条目没有 prefix 字段 → 前缀由 reforges 回填并合并分栈
        "legacy": {
            "inventory": [
                {"id": "arack", "count": 4},
                {"id": "power_orb", "count": 2},
                {"id": "bonzos_mask", "count": 1},
            ],
            # 旧档装备只有 id（字符串）；源版只认 dict / tuple / str，JSON 里没有 tuple
            "equipment": {"weapon": "arack", "helmet": "bonzos_mask"},
            "coins": 42,
            "reforges": {"arack": "necrotic", "power_orb": "unknown_prefix"},
        },
        # 空档
        "empty": {},
    }


# ---------------------------------------------------------------- 执行


def _py_roundtrip(data: dict) -> bytes:
    from src.systems.item_system import ItemInventory

    payload = ItemInventory.from_global_data(data).to_data()
    return json.dumps(payload, ensure_ascii=False, indent=2).replace("\n", "\r\n").encode("utf-8")


def _first_diff(a: bytes, b: bytes) -> str:
    limit = min(len(a), len(b))
    for i in range(limit):
        if a[i] != b[i]:
            start = max(0, i - 40)
            return (f"第 {i} 字节起不同：\n"
                    f"      源版 {a[start:i + 40]!r}\n"
                    f"      迁移 {b[start:i + 40]!r}")
    return f"前缀相同，但长度不同：源版 {len(a)} 字节 / 迁移 {len(b)} 字节"


def check(directory: Path, include_real: bool) -> int:
    cases = fixtures()
    live = source_available()
    if live:
        use_source()
    elif include_real:
        raise FileNotFoundError(source_hint())
    else:
        print(f"[Warehouse] {source_hint()} 固定样本使用仓库内的源版参考输出。")
    if include_real:
        # 只读一次，避免两个实现看到不同时间点的存档。
        cases["real"] = json.loads((source_root() / "warehouse.json").read_text(encoding="utf-8"))

    for name, data in cases.items():
        (directory / f"{name}.fixture.json").write_text(json.dumps(data, ensure_ascii=False, indent=2),
                                                        encoding="utf-8")
        if live:
            expected = _py_roundtrip(data)
        else:
            golden = (REFERENCE / f"{name}.json").read_text(encoding="utf-8")
            expected = golden.replace("\n", "\r\n").encode("utf-8")
        (directory / f"{name}.py.json").write_bytes(expected)

    proc = subprocess.run([find_godot(), "--headless", "--path", str(ROOT),
                           "--warehouse-batch", str(directory)], cwd=ROOT, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, timeout=180)
    log = proc.stdout.decode("utf-8", "replace")
    (directory / "batch.log").write_text(log, encoding="utf-8")
    markers = [line for line in log.splitlines() if line.startswith("CHECK_RESULT ")]
    if proc.returncode or markers != ["CHECK_RESULT warehouse PASS"]:
        print(f"[Warehouse] 批处理失败，退出码 {proc.returncode}\n{log}", file=sys.stderr)
        return 1

    failures = 0
    for name in cases:
        expected = (directory / f"{name}.py.json").read_bytes()
        for suffix in ("cs", "cs2"):
            actual = (directory / f"{name}.{suffix}.json").read_bytes()
            if actual != expected:
                failures += 1
                print(f"[FAIL] {name}.{suffix} {_first_diff(expected, actual)}")
                break
        else:
            print(f"  {name:8s} OK  {len(expected)} 字节")
    print(f"[Warehouse] {len(cases)} 个样本，{failures} 个失败，1 次 Godot 启动")
    return int(failures > 0)


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--keep", action="store_true", help="保留本次中间文件")
    parser.add_argument("--include-real", action="store_true", help="额外读取源版 warehouse.json 的快照")
    args = parser.parse_args()
    try:
        OUT_DIR.mkdir(parents=True, exist_ok=True)
        if args.keep:
            directory = Path(tempfile.mkdtemp(dir=OUT_DIR))
            print(f"[Warehouse] {directory}")
            code = check(directory, args.include_real)
        else:
            with tempfile.TemporaryDirectory(dir=OUT_DIR) as directory:
                code = check(Path(directory), args.include_real)
    except (OSError, ValueError, ImportError, subprocess.TimeoutExpired) as exc:
        print(f"[Warehouse] {exc}", file=sys.stderr)
        code = 1
    print("CHECK_RESULT warehouse " + ("PASS" if code == 0 else "FAIL"))
    return code


if __name__ == "__main__":
    raise SystemExit(main())
