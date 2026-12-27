"""Local editor server for mid-stage enemy waves.

Run:
    python tools/wave_editor/server.py --open
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import sys
import tempfile
import webbrowser
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any
from urllib.parse import urlparse


EDITOR_DIR = Path(__file__).resolve().parent
ROOT = EDITOR_DIR.parents[1]
DATA_PATH = ROOT / "assets" / "stage_waves.json"
DEFAULT_PORT = 0
MAX_BODY = 8 * 1024 * 1024

AREA_WIDTH = 576
AREA_HEIGHT = 670

STAGES = [
    {
        "id": "1", "num": 1, "title": "蜘蛛的巢穴", "subtitle": "Spider's Den",
        "titleArt": "/assets/titles/stage1.png",
        "floor": "/assets/backgrounds/stage1/floor.png",
        "wall": "/assets/backgrounds/stage1/wall2.png",
        "midBoss": "Arachne", "midBossAt": 47, "hasPost": True,
        "accent": "#e1b45c",
    },
    {
        "id": "2", "num": 2, "title": "末地最底层", "subtitle": "Dragon's Nest",
        "titleArt": "/assets/titles/stage2.png",
        "floor": "/assets/backgrounds/stage2/floor1.png",
        "wall": "/assets/backgrounds/stage2/wall1.png",
        "midBoss": "End Stone Protector", "midBossAt": 47, "hasPost": True,
        "accent": "#8f86dd",
    },
    {
        "id": "3", "num": 3, "title": "地下墓穴", "subtitle": "Catacombs F1",
        "titleArt": "/assets/titles/stage3.png",
        "floor": "/assets/backgrounds/stage3/floor.png",
        "wall": "/assets/backgrounds/stage3/wall.png",
        "midBoss": "The Watcher", "midBossAt": 47, "hasPost": True,
        "accent": "#d76d68",
    },
    {
        "id": "4", "num": 4, "title": "地下墓穴深处", "subtitle": "The Catacombs",
        "titleArt": "/assets/titles/stage4.png",
        "floor": "/assets/backgrounds/stage4/floor.png",
        "wall": "/assets/backgrounds/stage4/wall.png",
        "midBoss": "Scarf", "midBossAt": 120, "hasPost": True,
        "accent": "#7fc8a9",
    },
    {
        "id": "5", "num": 5, "title": "凋零之厅", "subtitle": "Wither Lords",
        "titleArt": "/assets/titles/stage5.png",
        "floor": "/assets/backgrounds/stage5/floor.png",
        "wall": "/assets/backgrounds/stage5/wall.png",
        "midBoss": "Boss Rush", "midBossAt": None, "hasPost": False,
        "accent": "#d7a05b", "editable": False,
    },
    {
        "id": "6", "num": 6, "title": "最终进军", "subtitle": "Final Approach",
        "titleArt": "/assets/titles/stage6.png",
        "floor": "/assets/backgrounds/stage6/floor.png",
        "wall": "/assets/backgrounds/stage6/wall.png",
        "midBoss": "Kaeman", "midBossAt": 100, "hasPost": False,
        "accent": "#cf796d",
    },
    {
        "id": "7", "num": 7, "title": "裂隙", "subtitle": "Extra Stage",
        "titleArt": "/assets/titles/stage_ex.png",
        "floor": "/assets/backgrounds/stage_ex/floor.png",
        "wall": "/assets/backgrounds/stage_ex/wall.png",
        "midBoss": "Wizardman", "midBossAt": 45, "hasPost": True,
        "accent": "#66cbd0", "editable": False,
    },
]


def _kind(stage: str, key: str, label: str, group: str, sprite: str,
          move: str = "descend", **extra: Any) -> dict[str, Any]:
    data = {
        "stage": stage, "kind": key, "label": label, "group": group,
        "sprite": f"/assets/sprites/enemies/{sprite}", "move": move,
    }
    data.update(extra)
    return data


CATALOG = [
    _kind("1", "fairy", "妖精", "基础", "stage1/fairy.png", size=36),
    _kind("1", "spirit", "灵体", "基础", "stage1/spirit.png", size=48),
    _kind("1", "guard", "守卫", "重装", "stage1/guardian.png", move="static", size=54),

    _kind("2", "fairy", "末地妖精", "基础", "stage2/fairy.png", size=36),
    _kind("2", "spirit", "虚空灵体", "基础", "stage2/spirit.png", move="strafe", size=48),
    _kind("2", "guard", "黑曜守卫", "重装", "stage2/guardian.png", move="static", size=54),
    _kind("2", "volley", "齐射妖精", "编队", "stage2/fairy.png", size=34,
          params={
              "side": "left", "shoot_delay": 18, "chain_count": 6,
              "chain_spacing": 40, "chain_depth": 46, "chain_stagger": 4,
          }),

    _kind("3", "fairy", "亡灵", "基础", "stage3/undead.png", size=38),
    _kind("3", "spirit", "墓穴幽魂", "基础", "stage3/soul.png", move="strafe", size=50),
    _kind("3", "guard", "骷髅守卫", "重装", "stage3/skeleton.png", move="static", size=56),
    _kind("3", "caster", "唤魂者", "术师", "stage3/caster.png",
          params={"deploy_y": 165}, size=54),
    _kind("3", "volley", "亡灵编队", "编队", "stage3/undead.png", size=34,
          params={
              "side": "left", "shoot_delay": 18, "chain_count": 6,
              "chain_spacing": 40, "chain_depth": 46, "chain_stagger": 4,
          }),

    _kind("4", "fairy", "食尸鬼", "基础", "stage4/undead.png", size=38),
    _kind("4", "spirit", "游魂", "基础", "stage4/soul.png", move="strafe", size=50),
    _kind("4", "guard", "骷髅守卫", "重装", "stage4/skeleton.png", move="static", size=56),
    _kind("4", "caster", "唤魂者", "术师", "stage4/caster.png",
          params={"deploy_y": 168}, size=54),
    _kind("4", "wraith", "墓穴幽魂", "侧袭", "stage4/soul.png", move="sin",
          params={"direction": 1}, size=54),
    _kind("4", "sniper", "骷髅狙击手", "重装", "stage4/skeleton.png", move="static", size=56),
    _kind("4", "skeletor", "Skeletor", "特殊", "stage4/skeletor.png", move="strafe", size=52),
    _kind("4", "volley", "食尸鬼编队", "编队", "stage4/undead.png", size=34,
          params={
              "side": "left", "shoot_delay": 18, "chain_count": 6,
              "chain_spacing": 40, "chain_depth": 46, "chain_stagger": 4,
          }),

    _kind("6", "husk", "凋零游魂", "基础", "stage6/undead.png", size=40),
    _kind("6", "guard", "凋零守卫", "重装", "stage6/skeleton.png", move="static", size=54),
    _kind("6", "miner", "凋零矿工", "基础", "stage6/caster.png", size=50),
    _kind("6", "wisp", "凋零游魂", "术师", "stage6/soul.png", move="sin", size=48),
    _kind("6", "colossus", "凋零巨像", "重型", "stage6/The_Diamond_Giant.png",
          move="none", params={"deploy_y": 150}, size=68),
    _kind("6", "lord", "骷髅领主", "侧袭", "stage6/skeleton_lord.png",
          move="none", params={"side": -1}, size=60),

    _kind("7", "vermin", "裂隙虫", "基础", "stage_ex/vermin.png", size=34),
    _kind("7", "globowl", "Globowl", "基础", "stage_ex/globowl.png", move="strafe", size=44),
    _kind("7", "blobbercyst", "Blobbercyst", "部署", "stage_ex/blobbercyst.png",
          move="strafe", params={"deploy_y": 164}, size=46),
    _kind("7", "vampire", "裂隙吸血鬼", "重装", "stage_ex/vampire.png",
          move="strafe", size=54),
    _kind("7", "crux", "Crux 刻印者", "术师", "stage_ex/crux.png",
          move="strafe", size=56),
]


def _empty_stage(stage_id: str) -> dict[str, Any]:
    return {
        "version": 1,
        "enabled": False,
        "pre": [],
        "post": [],
        "stageId": stage_id,
    }


def _default_data() -> dict[str, Any]:
    return {
        "version": 1,
        "stages": {stage["id"]: _empty_stage(stage["id"]) for stage in STAGES},
    }


def _read_data() -> tuple[dict[str, Any], str]:
    try:
        content = DATA_PATH.read_bytes()
    except FileNotFoundError:
        return _default_data(), "missing"
    except OSError as exc:
        raise RuntimeError(f"无法读取 {DATA_PATH.name}: {exc}") from exc
    try:
        data = json.loads(content.decode("utf-8-sig"))
        if not isinstance(data, dict) or not isinstance(data.get("stages"), dict):
            raise ValueError("缺少 stages 对象")
    except (UnicodeError, ValueError) as exc:
        raise RuntimeError(f"无法读取 {DATA_PATH.name}: {exc}") from exc
    return data, hashlib.sha256(content).hexdigest()


def _finite(value: Any, default: float = 0.0) -> float:
    try:
        number = float(value)
    except (TypeError, ValueError):
        return default
    return number if math.isfinite(number) else default


def _sanitize_enemy(raw: Any, stage_id: str) -> dict[str, Any]:
    if not isinstance(raw, dict):
        raise ValueError("敌人条目必须是对象")
    kind = str(raw.get("kind", ""))
    allowed = {item["kind"] for item in CATALOG if item["stage"] == stage_id}
    if kind not in allowed:
        raise ValueError(f"第 {stage_id} 面不支持兵种 {kind}")
    result = {
        "id": str(raw.get("id") or "")[:64],
        "kind": kind,
        "x": round(max(-220.0, min(AREA_WIDTH + 220.0, _finite(raw.get("x")))), 1),
        "y": round(max(-220.0, min(AREA_HEIGHT + 120.0, _finite(raw.get("y")))), 1),
        "move": str(raw.get("move") or "descend")[:20],
        "spawn_delay": round(max(0.0, min(120.0, _finite(raw.get("spawn_delay")))), 2),
    }
    params = raw.get("params")
    if isinstance(params, dict):
        clean = {}
        if "deploy_y" in params:
            clean["deploy_y"] = round(
                max(40.0, min(AREA_HEIGHT - 80.0, _finite(params["deploy_y"], 160))), 1
            )
        if "direction" in params:
            clean["direction"] = 1 if _finite(params["direction"], 1) >= 0 else -1
        if "side" in params:
            raw_side = params["side"]
            if isinstance(raw_side, str) and raw_side.lower() in ("left", "right"):
                clean["side"] = raw_side.lower()
            else:
                clean["side"] = 1 if _finite(raw_side, -1) >= 0 else -1
        if "shoot_delay" in params:
            clean["shoot_delay"] = max(0, min(3600, int(_finite(params["shoot_delay"]))))
        if "chain_count" in params:
            clean["chain_count"] = max(1, min(32, int(_finite(params["chain_count"], 1))))
        if "chain_spacing" in params:
            clean["chain_spacing"] = max(
                4, min(120, int(_finite(params["chain_spacing"], 40)))
            )
        if "chain_depth" in params:
            clean["chain_depth"] = max(
                10, min(160, int(_finite(params["chain_depth"], 46)))
            )
        if "chain_stagger" in params:
            clean["chain_stagger"] = max(
                0, min(30, int(_finite(params["chain_stagger"], 4)))
            )
        if clean:
            result["params"] = clean
    return result


def _sanitize_event(raw: Any, stage_id: str) -> dict[str, Any]:
    if not isinstance(raw, dict):
        raise ValueError("波次条目必须是对象")
    enemies = raw.get("enemies", [])
    if not isinstance(enemies, list) or len(enemies) > 500:
        raise ValueError("每波敌人数必须为 0-500")
    return {
        "id": str(raw.get("id") or "")[:64],
        "time": round(max(0.0, min(1800.0, _finite(raw.get("time")))), 2),
        "name": str(raw.get("name") or "Wave")[:80],
        "enemies": [_sanitize_enemy(enemy, stage_id) for enemy in enemies],
    }


def _sanitize_data(raw: Any, previous: dict[str, Any]) -> dict[str, Any]:
    if not isinstance(raw, dict):
        raise ValueError("保存内容必须是 JSON 对象")
    raw_stages = raw.get("stages")
    if not isinstance(raw_stages, dict):
        raise ValueError("缺少 stages")
    stages = dict(previous["stages"])
    for stage in STAGES:
        stage_id = stage["id"]
        if not stage.get("editable", True) or stage_id not in raw_stages:
            continue
        source = raw_stages[stage_id]
        if not isinstance(source, dict):
            raise ValueError(f"第 {stage_id} 面的配置必须是对象")
        pre = source.get("pre", [])
        post = source.get("post", [])
        if not isinstance(pre, list) or not isinstance(post, list):
            raise ValueError(f"第 {stage_id} 面的 pre/post 必须是数组")
        if len(pre) > 500 or len(post) > 500:
            raise ValueError(f"第 {stage_id} 面波次过多")
        if post and not stage["hasPost"]:
            raise ValueError(f"第 {stage_id} 面仅支持前段波次")
        stages[stage_id] = {
            "version": 1,
            "enabled": bool(source.get("enabled")) and stage.get("editable", True),
            "pre": [_sanitize_event(event, stage_id) for event in pre],
            "post": [_sanitize_event(event, stage_id) for event in post],
            "stageId": stage_id,
        }
    return {**previous, "version": 1, "stages": stages}


def _write_data(data: dict[str, Any]) -> None:
    DATA_PATH.parent.mkdir(parents=True, exist_ok=True)
    fd, temp_name = tempfile.mkstemp(
        prefix="stage_waves_", suffix=".json", dir=str(DATA_PATH.parent)
    )
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as file:
            json.dump(data, file, ensure_ascii=False, indent=2)
            file.write("\n")
        os.replace(temp_name, DATA_PATH)
    except Exception:
        try:
            os.unlink(temp_name)
        except OSError:
            pass
        raise


class Handler(SimpleHTTPRequestHandler):
    server_version = "WaveEditor/1.0"

    def _json(self, status: int, payload: dict[str, Any]) -> None:
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def end_headers(self) -> None:
        if not self.path.startswith("/api/"):
            self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def translate_path(self, path: str) -> str:
        clean = urlparse(path).path
        if clean.startswith("/assets/"):
            base = ROOT / "assets"
            relative = clean.removeprefix("/assets/")
        else:
            base = EDITOR_DIR
            relative = clean.lstrip("/") or "index.html"
        target = (base / relative).resolve()
        try:
            target.relative_to(base.resolve())
        except ValueError:
            return str(EDITOR_DIR / "404.html")
        return str(target)

    def do_GET(self) -> None:
        path = urlparse(self.path).path
        if path == "/api/bootstrap":
            try:
                data, revision = _read_data()
            except RuntimeError as exc:
                self._json(500, {"ok": False, "error": str(exc)})
                return
            self._json(200, {
                "ok": True,
                "stages": STAGES,
                "catalog": CATALOG,
                "data": data,
                "revision": revision,
                "area": {"width": AREA_WIDTH, "height": AREA_HEIGHT, "fps": 60},
                "dataPath": str(DATA_PATH),
            })
            return
        if path == "/api/health":
            self._json(200, {"ok": True})
            return
        super().do_GET()

    def do_POST(self) -> None:
        if urlparse(self.path).path != "/api/save":
            self._json(404, {"ok": False, "error": "Not found"})
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
        except ValueError:
            length = 0
        if length <= 0 or length > MAX_BODY:
            self._json(413, {"ok": False, "error": "请求体大小无效"})
            return
        try:
            raw = json.loads(self.rfile.read(length).decode("utf-8"))
        except (UnicodeDecodeError, ValueError) as exc:
            self._json(400, {"ok": False, "error": str(exc)})
            return
        lock = DATA_PATH.with_name(f"{DATA_PATH.name}.lock")
        try:
            DATA_PATH.parent.mkdir(parents=True, exist_ok=True)
            lock.mkdir()
        except FileExistsError:
            self._json(409, {"ok": False, "error": "波次表正在保存，请稍后重试"})
            return
        except OSError as exc:
            self._json(500, {"ok": False, "error": str(exc)})
            return
        try:
            previous, revision = _read_data()
            if self.headers.get("X-Wave-Revision") != revision:
                self._json(409, {"ok": False, "error": "磁盘上的波次表已被其他窗口更新。请先导出本页草稿，再刷新页面。"})
                return
            data = _sanitize_data(raw, previous)
            _write_data(data)
            revision = hashlib.sha256(DATA_PATH.read_bytes()).hexdigest()
        except ValueError as exc:
            self._json(400, {"ok": False, "error": str(exc)})
            return
        except (RuntimeError, OSError) as exc:
            self._json(500, {"ok": False, "error": str(exc)})
            return
        finally:
            lock.rmdir()
        self._json(200, {
            "ok": True,
            "data": data,
            "revision": revision,
        })

    def log_message(self, fmt: str, *args: Any) -> None:
        sys.stderr.write("  %s\n" % (fmt % args))


def main() -> int:
    global DATA_PATH
    parser = argparse.ArgumentParser(description="TouHou mid-stage wave editor")
    parser.add_argument("--port", type=int, default=DEFAULT_PORT)
    parser.add_argument("--open", action="store_true", help="open the browser")
    parser.add_argument("--data", type=Path, default=DATA_PATH, help="override the JSON data file")
    args = parser.parse_args()
    DATA_PATH = args.data.resolve()

    with ThreadingHTTPServer(("127.0.0.1", args.port), Handler) as server:
        url = f"http://127.0.0.1:{server.server_port}/"
        print(f"Wave editor: {url}", flush=True)
        print(f"Data file: {DATA_PATH}")
        print("Press Ctrl+C to stop.")
        if args.open:
            webbrowser.open(url, new=1)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            print("\nStopped.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
