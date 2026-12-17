"""Contract tests for the sensor runner; no .NET runtime or Docker needed."""
import json
import runpy
import sys
import tempfile
import unittest
from pathlib import Path

VERIFY = Path(__file__).resolve().parents[1] / "verify"
module = runpy.run_path(str(VERIFY))
load_checks = module["load_checks"]
trx_counters = module["trx_counters"]
run_check = module["run_check"]


class SensorRunnerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.dir = self.root / "results"
        self.dir.mkdir()

    def trx(self, counters):
        path = self.dir / "test.trx"
        fields = " ".join(f'{key}="{value}"' for key, value in counters.items())
        path.write_text(
            '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
            f'<ResultSummary><Counters {fields}/></ResultSummary></TestRun>'
        )
        return path

    def test_passing_trx(self):
        path = self.trx(dict(total=3, executed=3, passed=3, failed=0))
        self.assertEqual(trx_counters(path)["passed"], 3)

    def test_no_tests_is_rejected(self):
        path = self.trx(dict(total=0, executed=0, passed=0, failed=0))
        with self.assertRaises(ValueError):
            trx_counters(path)

    def test_all_skipped_is_rejected(self):
        path = self.trx(dict(total=3, executed=0, passed=0, failed=0, notExecuted=3))
        with self.assertRaises(ValueError):
            trx_counters(path)

    def test_failed_tests_are_rejected(self):
        path = self.trx(dict(total=3, executed=3, passed=2, failed=1))
        with self.assertRaises(ValueError):
            trx_counters(path)

    def test_missing_trx_is_rejected(self):
        with self.assertRaises(OSError):
            trx_counters(self.dir / "missing.trx")

    def test_malformed_trx_is_rejected(self):
        path = self.dir / "invalid.trx"
        path.write_text("<TestRun>")
        with self.assertRaises(module["ET"].ParseError):
            trx_counters(path)

    def test_nonzero_command_is_fail(self):
        check = {"id": "test-command", "category": "maintainability",
                 "kind": "command", "argv": [sys.executable, "-c", "raise SystemExit(7)"]}
        result = run_check(check, {}, self.dir, self.root)
        self.assertEqual(result["status"], "FAIL")
        self.assertEqual(result["exit_code"], 7)
        self.assertTrue((self.dir / "test-command.log").is_file())

    def test_zero_command_is_pass(self):
        check = {"id": "test-command", "category": "maintainability",
                 "kind": "command", "argv": [sys.executable, "-c", "print('done')"]}
        result = run_check(check, {}, self.dir, self.root)
        self.assertEqual(result["status"], "PASS")

    def test_missing_prerequisite_is_not_run(self):
        check = {"id": "test-command", "category": "behaviour", "kind": "command",
                 "argv": [sys.executable, "-c", "raise SystemExit(0)"], "requires": ["build"]}
        result = run_check(check, {"build": "FAIL"}, self.dir, self.root)
        self.assertEqual(result["status"], "NOT_RUN")
        self.assertFalse((self.dir / "test-command.log").exists())

    def test_missing_required_test_project_is_not_run(self):
        check = {"id": "test-suite", "category": "behaviour", "kind": "dotnet-test",
                 "project": "tests/Missing.csproj"}
        result = run_check(check, {}, self.dir, self.root)
        self.assertEqual(result["status"], "NOT_RUN")

    def test_missing_executable_is_not_run(self):
        check = {"id": "test-command", "category": "maintainability",
                 "kind": "command", "argv": [str(self.root / "missing-program")]}
        result = run_check(check, {}, self.dir, self.root)
        self.assertEqual(result["status"], "NOT_RUN")

    def test_catalogue_rejects_duplicate_ids(self):
        check = {"id": "test", "kind": "command", "category": "maintainability", "argv": ["true"]}
        path = self.root / "checks.json"
        path.write_text(json.dumps([check, check]))
        with self.assertRaises(ValueError):
            load_checks(path)

    def test_catalogue_rejects_missing_prerequisite(self):
        check = {"id": "test", "kind": "command", "category": "maintainability",
                 "argv": ["true"], "requires": ["absent"]}
        path = self.root / "checks.json"
        path.write_text(json.dumps([check]))
        with self.assertRaises(ValueError):
            load_checks(path)


if __name__ == "__main__":
    unittest.main()
