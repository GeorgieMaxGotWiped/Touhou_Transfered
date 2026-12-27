"""python -m unittest discover -s tests"""
import argparse
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import run_all_checks as checks


class RegressionChecks(unittest.TestCase):
    def test_daily_contracts_and_single_stage6(self):
        args = argparse.Namespace(quick=False, selftest_only=False, only=None, legacy_parity=False)
        self.assertEqual([s.key for s in checks._select_suites(args)], [
            "player", "bullets", "behaviors", "player_shots", "collision",
            "enemies", "boss", "stage", "items", "battlefx",
        ])
        args.legacy_parity = True
        stages = [s for s in checks._select_suites(args) if s.key.startswith("stage6")]
        self.assertEqual([s.key for s in stages], ["stage6_bullets"])
        self.assertIn("--bullet-audit", stages[0].collect_args)
        self.assertEqual((stages[0].collect_timeout, stages[0].replay_timeout), (1800, 2400))
        args.only = "stage6-bullets,stage6_bullets"
        self.assertEqual(checks._select_suites(args), stages)

    def test_exit_code_and_unique_marker_are_both_required(self):
        marker = "CHECK_RESULT parity PASS"
        for code, lines, expected in [
            (0, [marker], True), (1, [marker], False), (0, [marker, marker], False),
            (0, [marker, "CHECK_RESULT parity FAIL"], False), (0, ["[Parity] 判定：通过"], False),
            (0, ["CHECK_RESULT selftest PASS"], False),
        ]:
            with self.subTest(code=code, lines=lines):
                result = checks.CommandResult(code, 0, lines, "")
                self.assertEqual(checks._passed(result, "parity"), expected)

    def test_cache_integrity_and_failed_refresh_preserve_last_good_capture(self):
        suite = checks.SUITES[0]
        with tempfile.TemporaryDirectory() as tmp, patch.object(checks, "CHECKS_DIR", Path(tmp)):
            data = Path(tmp) / "player.jsonl"
            data.write_text('{"kind":"meta","scenario":"player_move","frames":600}\n', encoding="utf-8")
            self.assertFalse(checks._cache_hit(data, suite, None))
            with data.open("a", encoding="utf-8") as stream:
                for f in range(600):
                    stream.write(json.dumps(dict(f=f, k=0, s=0, x=0, y=0, vx=0, vy=0, cd=0, inv=0)) + "\n")
            self.assertTrue(checks._cache_hit(data, suite, None))
            stamp = {"sha256": checks._digest(data), "source": "v1",
                     "collector": checks._collector_version(suite)}
            data.with_suffix(".meta.json").write_text(json.dumps(stamp), encoding="utf-8")
            self.assertTrue(checks._cache_hit(data, suite, "v1"))
            self.assertTrue(checks._cache_hit(data, suite, None))
            self.assertFalse(checks._cache_hit(data, suite, "v2"))
            with patch.object(checks, "run_cmd", return_value=checks.CommandResult(1, 0, [], "")):
                self.assertTrue(checks._collect(data, suite, sys.executable, "v2"))
            self.assertEqual(checks._digest(data), stamp["sha256"])
            data.write_bytes(b"{")
            self.assertFalse(checks._cache_hit(data, suite, "v1"))

    def test_event_only_stage6_is_never_a_bullet_cache(self):
        suite = next(s for s in checks.SUITES if s.key == "stage6_bullets")
        with tempfile.TemporaryDirectory() as tmp:
            data = Path(tmp) / "stage6_bullets.jsonl"
            data.write_text('{"kind":"meta","stage":6,"frames":1,"bullet_rows":0}\n'
                            '["phase",1,"cleared"]\n', encoding="utf-8")
            self.assertFalse(checks._cache_hit(data, suite, None))
