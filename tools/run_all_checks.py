#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""日常回归按编译、Core 单测、Godot 自检、存档互通、核心契约对拍的顺序执行。

日志和缓存位于 previews/checks/。--legacy-parity 追加历史对照，有差异则如实返回 1。
"""

from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET
import unicodedata
from dataclasses import dataclass
from pathlib import Path

from parity_common import EXTRA_LIMITS, ROOT, find_godot, source_available, source_hint, source_root

CHECKS_DIR = ROOT / "previews" / "checks"
LOG_DIR = CHECKS_DIR / "logs"

# 与「启动游戏.bat」一致：先看环境变量，再看 godot_path.txt，最后用固定路径。
DEFAULT_PYTHON = r"C:\Users\admin\AppData\Local\Python\pythoncore-3.11-64\python.exe"

PASS = "PASS"
FAIL = "FAIL"
SKIP = "SKIP"

# 汇总表列宽（按显示宽度算，全表 99 列，控制在 100 以内）
NAME_W, STATUS_W, TIME_W, NOTE_W = 16, 6, 8, 56


@dataclass(frozen=True)
class Suite:
    """一套对拍：一个采集脚本 + 一个 Godot 回放入口。"""

    key: str            # 也是 previews/checks/<key>.jsonl 的文件名
    label: str
    script: str         # tools/ 下的采集脚本
    arg: str            # Godot 回放参数
    frames: int
    collect_timeout: int = 600
    replay_timeout: int = 900
    collect_args: tuple[str, ...] = ()


# 帧数取各脚本自己的默认值；stage 用历史验收的 7600 帧（docs/11 里跑完整一面），
# boss 用默认 900 帧 × 3 场景 = 2700 帧（docs/10 的验收口径）。
SUITES: tuple[Suite, ...] = (
    Suite("player", "自机移动", "parity_player.py", "--parity-player", 600),
    Suite("bullets", "弹幕运动", "parity_bullets.py", "--parity-bullets", 300),
    Suite("behaviors", "特殊行为弹", "parity_behaviors.py", "--parity-behaviors", 120),
    Suite("player_shots", "自机射击", "parity_player_shots.py", "--parity-player-shots", 160),
    Suite("collision", "碰撞结算", "parity_collision.py", "--parity-collision", 420),
    Suite("enemies", "敌人波次", "parity_enemies.py", "--parity-enemies", 400),
    Suite("boss", "Boss 符卡", "parity_boss.py", "--parity-boss", 900, 900, 1200),
    Suite("stage", "整关一面", "parity_stage.py", "--parity-stage", 7600, 1800, 2400),
    Suite("stage2", "整关二面", "parity_stage.py", "--parity-stage", 10000, 1800, 2400,
          collect_args=("--stage", "2")),
    Suite("stage3", "整关三面", "parity_stage.py", "--parity-stage", 8100, 1800, 2400,
          collect_args=("--stage", "3")),
    Suite("stage4", "整关四面", "parity_stage.py", "--parity-stage", 17500, 1800, 2400,
          collect_args=("--stage", "4")),
    Suite("stage5", "整关五面", "parity_stage.py", "--parity-stage", 22000, 1800, 2400,
          collect_args=("--stage", "5")),
    Suite("stage6_bullets", "六面事件及弹幕", "parity_stage.py", "--parity-stage", 14000, 1800, 2400,
          collect_args=("--stage", "6", "--bullet-audit")),
    Suite("extra", "Ex 源版符卡", "parity_extra.py", "--parity-extra", 0),
    Suite("items", "物品背包", "parity_items.py", "--parity-items", 0),
    Suite("battlefx", "战斗内效果", "parity_battle_effects.py", "--parity-battle-fx", 0),
)

# 源版仍是历史对照，保留首差与非零退出码。不要为通过对拍改写采集结果。
LEGACY = {
    "stage": "一面道中按东方原作重制",
    "stage2": "道中与末影龙符卡重制，保留源版电光结符行为",
    "stage3": "道中及 Boss 弹幕已分化",
    "stage4": "四面道中与 Boss 战弹幕和血量已分化",
    "stage5": "Thorn、Necron 等符卡重制",
    "stage6_bullets": "Kaeman 事件序列与弹幕已分化（合并校验）",
    "extra": "Ex 符卡重制，仍逐帧核对未列入白名单的卡",
}


@dataclass
class Result:
    name: str
    status: str
    seconds: float
    conclusion: str


@dataclass
class CommandResult:
    code: int | None
    seconds: float
    lines: list[str]
    text: str
    timed_out: bool = False
    error: str = ""


# ---------------------------------------------------------------- 命令执行


def run_cmd(cmd: list[object], log_path: Path, timeout: int) -> CommandResult:
    """跑一条命令，stdout/stderr 合并后落盘，返回退出码与行列表。

    用 subprocess.run 而不是 Popen 逐行读：超时能可靠杀掉子进程，
    不会因为 readline 阻塞把回归脚本一起挂住。
    """
    log_path.parent.mkdir(parents=True, exist_ok=True)
    started = time.perf_counter()
    try:
        proc = subprocess.run(
            [str(part) for part in cmd],
            cwd=str(ROOT),
            env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1", "PYTHONUTF8": "1"},
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            timeout=timeout,
        )
        raw = proc.stdout or b""
        code, timed_out, error = proc.returncode, False, ""
    except subprocess.TimeoutExpired as exc:
        raw = exc.stdout or b""
        code, timed_out, error = None, True, ""
    except OSError as exc:
        raw = b""
        code, timed_out, error = None, False, str(exc)

    seconds = time.perf_counter() - started
    text = _decode(raw).replace("\r\n", "\n")
    try:
        log_path.write_text(text, encoding="utf-8", errors="replace", newline="\n")
    except OSError:
        pass
    return CommandResult(code, seconds, text.splitlines(), text, timed_out, error)


def _decode(raw: bytes) -> str:
    """Godot / Python 在 Windows 上的输出可能是 UTF-8，也可能被控制台转成 GBK。"""
    for encoding in ("utf-8", "gbk"):
        try:
            return raw.decode(encoding)
        except UnicodeDecodeError:
            continue
    return raw.decode("utf-8", "replace")


# ---------------------------------------------------------------- 输出排版


def _display_width(text: str) -> int:
    return sum(2 if unicodedata.east_asian_width(ch) in ("W", "F") else 1
               for ch in text)


def _clip(text: str, width: int) -> str:
    """按显示宽度截断，中文算 2 列；超宽补 ASCII 省略号。

    不用「…」是因为它是 East Asian Ambiguous，中文控制台里可能按 2 列渲染，
    不同字体下表格右边框会差一格；三个点永远是 3 列。
    """
    if _display_width(text) <= width:
        return text
    kept: list[str] = []
    used = 0
    for ch in text:
        w = 2 if unicodedata.east_asian_width(ch) in ("W", "F") else 1
        if used + w > width - 3:
            break
        kept.append(ch)
        used += w
    return "".join(kept) + "..."


def _pad(text: str, width: int, right: bool = False) -> str:
    text = _clip(text, width)
    fill = " " * max(0, width - _display_width(text))
    return fill + text if right else text + fill


def _wrap(text: str, width: int) -> list[str]:
    rows: list[str] = []
    current: list[str] = []
    used = 0
    for ch in text:
        w = 2 if unicodedata.east_asian_width(ch) in ("W", "F") else 1
        if used + w > width and current:
            rows.append("".join(current))
            current, used = [], 0
        current.append(ch)
        used += w
    if current:
        rows.append("".join(current))
    return rows or [""]


def _rel(path: Path) -> str:
    try:
        return path.resolve().relative_to(ROOT).as_posix()
    except (ValueError, OSError):
        return str(path)


def _print_summary(rows: list[Result], total_seconds: float) -> None:
    border = (
        "+" + "-" * (NAME_W + 2) + "+" + "-" * (STATUS_W + 2) + "+"
        + "-" * (TIME_W + 2) + "+" + "-" * (NOTE_W + 2) + "+"
    )
    header = (
        f"| {_pad('项目', NAME_W)} | {_pad('状态', STATUS_W)} | "
        f"{_pad('耗时(秒)', TIME_W, right=True)} | {_pad('结论', NOTE_W)} |"
    )

    print()
    print("回归汇总")
    print(border)
    print(header)
    print(border)
    for row in rows:
        seconds = "-" if row.status == SKIP else f"{row.seconds:.1f}"
        print(
            f"| {_pad(row.name, NAME_W)} | {_pad(row.status, STATUS_W)} | "
            f"{_pad(seconds, TIME_W, right=True)} | {_pad(row.conclusion, NOTE_W)} |"
        )
    print(border)

    n_pass = sum(1 for r in rows if r.status == PASS)
    n_fail = sum(1 for r in rows if r.status == FAIL)
    n_skip = sum(1 for r in rows if r.status == SKIP)
    print(
        f"合计 {len(rows)} 项：PASS {n_pass} / FAIL {n_fail} / SKIP {n_skip}"
        f"    总耗时 {_format_seconds(total_seconds)}"
    )

    if n_fail:
        print()
        print("失败明细（表格里已截断，这里是完整结论）：")
        for row in rows:
            if row.status != FAIL:
                continue
            lines = _wrap(f"{row.name}：{row.conclusion}", 94)
            print(f"  - {lines[0]}")
            for extra in lines[1:]:
                print(f"    {extra}")
        print()
        print(f"完整输出见 {_rel(LOG_DIR)}/")


def _format_seconds(seconds: float) -> str:
    if seconds < 60.0:
        return f"{seconds:.1f} 秒"
    minutes = int(seconds // 60)
    return f"{seconds:.1f} 秒（{minutes} 分 {seconds - minutes * 60:.1f} 秒）"


# ---------------------------------------------------------------- 结论抓取


def _last_non_empty(lines: list[str]) -> str:
    for line in reversed(lines):
        if line.strip():
            return line.strip()
    return ""


def _passed(res: CommandResult, kind: str) -> bool:
    markers = [line for line in res.lines if line.startswith("CHECK_RESULT ")]
    return res.code == 0 and markers == [f"CHECK_RESULT {kind} PASS"]


def _conclusion(res: CommandResult, kind: str, label: str, prefix: str) -> Result:
    # 中文文本仅供人阅读。退出码和唯一的完成标记共同防止提前退出误报成功。
    detail = next((line.strip() for line in reversed(res.lines) if line.startswith(prefix)), "")
    if _passed(res, kind):
        return Result(label, PASS, res.seconds, detail or "PASS")
    if res.code == 0:
        reason = "缺少唯一的成功标记或标记冲突"
    elif detail and res.code is not None:
        reason = f"退出码 {res.code}，{detail}"
    else:
        reason = _fail_conclusion(label, res)
    return Result(label, FAIL, res.seconds, reason)


def _last_int(text: str, pattern: str) -> int | None:
    found = None
    for match in re.finditer(pattern, text, flags=re.IGNORECASE):
        found = int(match.group(1))
    return found


def _build_conclusion(res: CommandResult) -> str:
    if res.timed_out:
        return "编译超时"
    if res.error:
        return f"无法启动 dotnet：{res.error}"
    if res.code == 0:
        warns = _last_int(res.text, r"(\d+)\s*(?:个警告|Warning\(s\))")
        errors = _last_int(res.text, r"(\d+)\s*(?:个错误|Error\(s\))")
        if warns is not None and errors is not None:
            return f"编译通过（{warns} 个警告 / {errors} 个错误）"
        return "编译通过"
    # 编译失败时 -v q 的最后一行通常是「已用时间」，挑一条含 error/错误的行更有用
    tail = ""
    for line in res.lines:
        if re.search(r"error|错误", line, flags=re.IGNORECASE):
            tail = line.strip()
    tail = tail or _last_non_empty(res.lines)
    return f"编译失败（退出码 {res.code}）" + (f"：{tail}" if tail else "")


def _fail_conclusion(stage: str, res: CommandResult) -> str:
    if res.timed_out:
        return f"{stage}超时（超过 {res.seconds:.0f} 秒）"
    if res.error:
        return f"{stage}无法启动：{res.error}"
    tail = next((line for line in reversed(res.lines) if line.strip() and not line.startswith("CHECK_RESULT ")), "")
    return f"{stage}失败（退出码 {res.code}）" + (f"：{tail}" if tail else "")


# ---------------------------------------------------------------- 参数与工具链


def _normalize(token: str) -> str:
    text = token.strip().lower().replace("-", "_")
    if text.endswith(".py"):
        text = text[:-3]
    if text.startswith("parity_"):
        text = text[len("parity_"):]
    return text


def _select_suites(args: argparse.Namespace) -> list[Suite]:
    if args.selftest_only:
        return []
    if args.quick:
        return [s for s in SUITES if s.key == "stage"]
    if args.only is None:
        return [s for s in SUITES if args.legacy_parity or s.key not in LEGACY]

    available = SUITES
    known = {s.key: s for s in available}
    picked: list[Suite] = []
    unknown: list[str] = []
    for token in args.only.split(","):
        if not token.strip():
            continue
        key = _normalize(token)
        suite = known.get(key)
        if suite is None:
            unknown.append(token.strip())
        elif suite not in picked:
            picked.append(suite)

    if unknown:
        raise ValueError(
            f"未知套件 {'、'.join(unknown)}；可用：{'、'.join(s.key for s in available)}"
        )
    if not picked:
        raise ValueError("--only 没有给出任何套件")
    # 保持固定顺序，汇总表才稳定
    return [s for s in available if s in picked]


def _resolve_tools(need_dotnet: bool) -> tuple[str, str, str, str]:
    python = os.environ.get("TOUHOU_PYTHON", "").strip() or DEFAULT_PYTHON
    if not Path(python).is_file():
        python = sys.executable
    if not python or not Path(python).is_file():
        return "", "", "", "找不到可用的 Python 解释器（设置 TOUHOU_PYTHON 或确认安装路径）"

    godot = find_godot()
    if not Path(godot).is_file():
        return "", "", "", f"找不到 Godot 可执行文件：{godot}"

    dotnet = ""
    if need_dotnet:
        dotnet = shutil.which("dotnet") or ""
        if not dotnet:
            candidate = Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "dotnet" / "dotnet.exe"
            if candidate.is_file():
                dotnet = str(candidate)
        if not dotnet:
            return "", "", "", "找不到 dotnet，请安装 .NET 8 SDK"

    return python, godot, dotnet, ""


# ---------------------------------------------------------------- 采集缓存


def _digest(path: Path) -> str:
    with path.open("rb") as stream:
        digest = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
        return digest.hexdigest()


def _source_version() -> str | None:
    if not source_available():
        return None
    root = source_root()
    digest = hashlib.sha256()
    files = sorted((root / "src").rglob("*.py"))
    waves = root / "assets/stage_waves.json"
    if waves.is_file():
        files.append(waves)
    for path in files:
        digest.update(path.relative_to(root).as_posix().encode())
        digest.update(_digest(path).encode())
    return digest.hexdigest()


def _collector_version(suite: Suite) -> str:
    return ":".join([_digest(ROOT / "tools" / suite.script), _digest(ROOT / "tools/parity_common.py"),
                     str(suite.frames), *suite.collect_args])


def _valid_jsonl(path: Path, suite: Suite) -> bool:
    """首次采集和无摘要的旧缓存要实际解析。拒绝空文件、截断、错套件及仅事件的六面。"""
    try:
        with path.open(encoding="utf-8") as stream:
            header = json.loads(stream.readline())
            rows = (json.loads(line) for line in stream)
            if suite.key == "extra":
                # 每张卡都必须有连续帧，直到结符或采集上限。名称与重制策略由 C# 验证。
                for boss, limits in enumerate(EXTRA_LIMITS):
                    for card, limit in enumerate(limits):
                        if (boss, card) != (0, 0):
                            header = next(rows)
                        if len(header) != 4 or header[:2] != [boss, card] or header[3] is not False:
                            return False
                        for frame in range(1, limit + 1):
                            row = next(rows)
                            if len(row) not in (11, 12) or row[0] != frame:
                                return False
                            if row[4] is False:
                                break
                return not any(True for _ in rows)
            if not isinstance(header, dict) or header.get("kind") != "meta":
                return False
            scenario = {"player": "player_move", "bullets": "bullet_motion",
                        "behaviors": "bullet_behaviors", "collision": "collision",
                        "player_shots": "player_shots"}.get(suite.key)
            if scenario and header.get("scenario") != scenario:
                return False
            if suite.key == "battlefx":
                cases = list(rows)
                return header.get("stage") == 1 and 0 < len(cases) == header.get("cases", 7) and all(
                    case["kind"] == "case" and case["expect"] for case in cases)
            if suite.key == "items":
                ops = list(rows)
                return (header.get("scenario") == "items" and ops[-1]["op"] == "state"
                        and len(ops) == header.get("operations", 69))
            frames = header["frames"]
            if not isinstance(frames, int) or frames <= 0:
                return False
            if suite.key.startswith("stage"):
                stage = int(suite.collect_args[1]) if suite.collect_args else 1
                if header.get("stage") != stage:
                    return False
                if stage == 2 and "removed_lightning_markers" in header:
                    return False
                if stage == 5:
                    count = 0
                    for row in rows:
                        if len(row) != 3:
                            return False
                        count += 1
                    return count == frames <= suite.frames
                if stage == 6:
                    events = bullets = 0
                    for row in rows:
                        if len(row) == 3 and not bullets:
                            events += 1
                        elif len(row) == 2:
                            bullets += 1
                        else:
                            return False
                    return events > 0 and bullets == header["bullet_rows"] == frames <= suite.frames
            if frames != suite.frames:
                return False
            groups = 1
            if suite.key == "boss":
                groups = len(header["scenes"])
                if groups != 3:
                    return False
            if suite.key == "player_shots":
                groups = len(header["characters"])
                if groups != 4:
                    return False
            first = 1 if suite.key in ("enemies", "boss") or suite.key.startswith("stage") else 0
            required = {
                "player": {"k", "s", "x", "y", "vx", "vy", "cd", "inv"},
                "bullets": {"px", "py", "b"}, "behaviors": {"px", "py", "n", "b"},
                "player_shots": {"c", "power", "focused", "n", "b"},
                "collision": {"hp", "spawn", "ev"}, "enemies": {"e", "s"}, "boss": {"s", "b"},
            }.get(suite.key, {"p", "e", "b", "bx", "by", "bh"})
            count = 0
            for row in rows:
                if not required.issubset(row) or row["f"] != first + count % frames:
                    return False
                count += 1
            return count == frames * groups
    except (OSError, ValueError, KeyError, IndexError, TypeError, StopIteration):
        return False


def _cache_hit(path: Path, suite: Suite, source: str | None) -> bool:
    if not path.is_file():
        return False
    stamp = path.with_suffix(".meta.json")
    if not stamp.exists():
        # 无法从旧缓存追溯源版版本。只做结构校验，不为它补签当前源码摘要。
        return _valid_jsonl(path, suite)
    try:
        meta = json.loads(stamp.read_text(encoding="utf-8"))
        return (meta["collector"] == _collector_version(suite)
                and (source is None or meta["source"] == source)
                and meta["sha256"] == _digest(path))
    except (OSError, KeyError, TypeError, ValueError):
        return False


def _collect(path: Path, suite: Suite, python: str, source: str) -> str:
    # 同盘临时文件，失败保留旧缓存。这一轮绝不回退到旧数据。
    with tempfile.TemporaryDirectory(dir=CHECKS_DIR) as temp:
        new = Path(temp) / path.name
        proc = run_cmd([python, "-B", ROOT / "tools" / suite.script, new, suite.frames, *suite.collect_args],
                       LOG_DIR / f"{suite.key}.collect.log", suite.collect_timeout)
        if proc.code != 0:
            return _fail_conclusion("采集", proc)
        if not _valid_jsonl(new, suite):
            return "采集输出缺失或内容无效"
        meta = {"collector": _collector_version(suite), "source": source, "sha256": _digest(new)}
        stamp = new.with_suffix(".meta.json")
        stamp.write_text(json.dumps(meta), encoding="utf-8")
        new.replace(path)
        stamp.replace(path.with_suffix(".meta.json"))
    return ""


def run_suite(suite: Suite, python: str, godot: str, source: str | None, recollect: bool) -> Result:
    path = CHECKS_DIR / f"{suite.key}.jsonl"
    start = time.perf_counter()
    try:
        cached = not recollect and _cache_hit(path, suite, source)
        action = "复用缓存" if cached else "重新采集"
        if cached and not path.with_suffix(".meta.json").exists():
            action += "（旧格式，仅校验结构）"
        print(f"[{suite.key}] {action} → {suite.label}", flush=True)
        if not cached:
            error = _collect(path, suite, python, source) if source else source_hint()
            if error:
                return Result(suite.key, FAIL, time.perf_counter() - start, error)
        replay = run_cmd([godot, "--headless", "--path", ROOT,
                          "--log-file", LOG_DIR / f"{suite.key}.godot.log", suite.arg, path],
                         LOG_DIR / f"{suite.key}.replay.log", suite.replay_timeout)
        result = _conclusion(replay, "parity", suite.key, "[Parity] 判定")
        result.seconds = time.perf_counter() - start
        return result
    except OSError as exc:
        return Result(suite.key, FAIL, time.perf_counter() - start, str(exc))


def run_unit(dotnet: str, no_build: bool) -> Result:
    report = LOG_DIR / "unit.trx"
    report.unlink(missing_ok=True)
    cmd: list[object] = [dotnet, "test", "tests/Core.Tests/Core.Tests.csproj", "--nologo",
           "--results-directory", LOG_DIR, "--logger", "trx;LogFileName=unit.trx"]
    if no_build:
        cmd.append("--no-build")
    proc = run_cmd(cmd, LOG_DIR / "unit.log", 300)
    if proc.code != 0:
        return Result("核心单测", FAIL, proc.seconds, _fail_conclusion("dotnet test", proc))
    try:
        counters = ET.parse(report).find(".//{*}Counters")
        if counters is not None:
            passed = int(counters.attrib["passed"])
            if passed > 0 and passed == int(counters.attrib["total"]):
                return Result("核心单测", PASS, proc.seconds, f"xUnit {passed} 项通过")
    except (OSError, ET.ParseError, ValueError, KeyError):
        pass
    return Result("核心单测", FAIL, proc.seconds, "未发现测试、存在未通过项或 TRX 无效")


def main(argv: list[str] | None = None) -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__, epilog=(
        "日常对拍 " + ", ".join(s.key for s in SUITES if s.key not in LEGACY) +
        "\n历史对拍 " + ", ".join(LEGACY)), formatter_class=argparse.RawDescriptionHelpFormatter)
    scope = parser.add_mutually_exclusive_group()
    scope.add_argument("--quick", action="store_true", help="保留单测、自检、存档，对拍仅跑一面")
    scope.add_argument("--only", metavar="KEY[,KEY...]", help="对拍只跑指定套件，跳过存档互通")
    scope.add_argument("--selftest-only", action="store_true", help="仅编译、单测、Godot 自检")
    scope.add_argument("--legacy-parity", action="store_true", help="追加所有历史对拍，差异仍计为失败")
    parser.add_argument("--skip-selftest", action="store_true", help="跳过单测和 Godot 自检，配合 --only 单独调试")
    parser.add_argument("--selftest-filter", metavar="KEYWORD[,KEYWORD...]", help="透传 Godot 自检筛选")
    parser.add_argument("--no-build", action="store_true", help="复用已构建的 Debug 程序和测试 DLL")
    parser.add_argument("--recollect", action="store_true", help="忽略缓存重新采集源版数据")
    parser.add_argument("--jobs", type=int, default=1, metavar="N", help="并行对拍数，默认 1")
    args = parser.parse_args(argv)
    if args.jobs < 1:
        parser.error("--jobs 必须为正整数")
    if args.skip_selftest and (args.selftest_only or args.selftest_filter is not None):
        parser.error("--skip-selftest 不能和 --selftest-only 或 --selftest-filter 同用")
    try:
        suites = _select_suites(args)
    except ValueError as exc:
        parser.error(str(exc))
    python, godot, dotnet, error = _resolve_tools(not args.no_build or not args.skip_selftest)
    if error:
        print(error, file=sys.stderr)
        return 1

    LOG_DIR.mkdir(parents=True, exist_ok=True)
    started = time.perf_counter()
    results: list[Result] = []

    def record(result: Result) -> None:
        results.append(result)
        print(f"  {result.name} {result.status}  {result.seconds:.1f}s  {result.conclusion}", flush=True)

    if not args.no_build:
        print("编译 Debug", flush=True)
        build = run_cmd([dotnet, "build", "TouhouTransfered.csproj", "-v", "q", "-nologo"],
                        LOG_DIR / "build.log", 900)
        record(Result("编译", PASS if build.code == 0 else FAIL, build.seconds, _build_conclusion(build)))
        if build.code != 0:
            _print_summary(results, time.perf_counter() - started)
            return 1

    if not args.skip_selftest:
        print("运行 dotnet test 和 Godot 自检", flush=True)
        record(run_unit(dotnet, args.no_build))
        cmd: list[object] = [godot, "--headless", "--path", ROOT, "--selftest"]
        if args.selftest_filter is not None:
            cmd.extend(["--selftest-filter", args.selftest_filter])
        record(_conclusion(run_cmd(cmd, LOG_DIR / "selftest.log", 600),
                           "selftest", "Godot 自检", "=== 结果"))
    if args.only is None and not args.selftest_only:
        print("存档互通", flush=True)
        warehouse = run_cmd([python, "-B", "tools/check_warehouse.py"], LOG_DIR / "warehouse.log", 300)
        label = "存档互通" if source_available() else "存档参考输出"
        record(_conclusion(warehouse, "warehouse", label, "[Warehouse]"))

    if suites:
        source = _source_version()
        if not source:
            print(source_hint())
        for key, reason in LEGACY.items():
            if any(s.key == key for s in suites):
                print(f"历史对拍 {key}  {reason}")
            elif args.only is None and not args.quick:
                print(f"日常排除 {key}  {reason}（--legacy-parity 可追加）")

        def run(suite: Suite) -> Result:
            return run_suite(suite, python, godot, source, args.recollect)

        if args.jobs == 1:
            for suite in suites:
                record(run(suite))
        else:
            with ThreadPoolExecutor(max_workers=args.jobs) as pool:
                for result in pool.map(run, suites):
                    record(result)

    _print_summary(results, time.perf_counter() - started)
    return int(any(row.status == FAIL for row in results))


if __name__ == "__main__":
    raise SystemExit(main())
