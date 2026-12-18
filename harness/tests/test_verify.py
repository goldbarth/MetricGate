"""Contract tests for the sensor runner; no .NET runtime or Docker needed."""
import json
import os
import runpy
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

VERIFY = Path(__file__).resolve().parents[1] / "verify"
module = runpy.run_path(str(VERIFY))
load_checks = module["load_checks"]
trx_counters = module["trx_counters"]
run_check = module["run_check"]
source_state = module["source_state"]
check_evidence = module["check_evidence"]
write_report = module["write_report"]
prune_runs = module["prune_runs"]


def git(repo, *args):
    return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid",
                           *args], cwd=repo, check=True, capture_output=True, text=True).stdout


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

    def test_prune_keeps_newest_runs_and_foreign_entries(self):
        names = [f"20261218T1000{i:02d}Z-run{i}" for i in range(5)]
        names += ["maintainability-gate-20261218T100000Z-old", "maintainability-20261218T100001Z-b"]
        for offset, name in enumerate(names):
            path = self.root / name
            path.mkdir()
            os.utime(path, (1000 + offset, 1000 + offset))
        (self.root / "keep-me").mkdir()
        (self.root / "20261218T100000Z-file").write_text("not a run directory")
        prune_runs(self.root, keep=3)
        remaining = sorted(p.name for p in self.root.iterdir())
        self.assertEqual(remaining, sorted([
            "20261218T100004Z-run4", "maintainability-gate-20261218T100000Z-old",
            "maintainability-20261218T100001Z-b", "keep-me", "results",
            "20261218T100000Z-file"]))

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


class SourceStateTests(unittest.TestCase):
    """Evidence must identify one working tree, by content only."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.repo = Path(self.temp.name)
        git(self.repo, "init", "-q")
        (self.repo / ".gitignore").write_text("ignored/\n")
        (self.repo / "a.txt").write_text("one\n")
        git(self.repo, "add", "-A")
        git(self.repo, "commit", "-q", "-m", "init")

    def digest(self):
        return source_state(self.repo)["worktree_sha256"]

    def test_clean_tree(self):
        state = source_state(self.repo)
        self.assertFalse(state["dirty"])
        self.assertEqual(state["head"], git(self.repo, "rev-parse", "HEAD").strip())

    def test_content_changes_alter_the_digest(self):
        clean = self.digest()
        (self.repo / "a.txt").write_text("two\n")
        self.assertNotEqual(self.digest(), clean)
        (self.repo / "a.txt").write_text("one\n")
        self.assertEqual(self.digest(), clean)
        (self.repo / "new.txt").write_text("x")
        self.assertNotEqual(self.digest(), clean)
        (self.repo / "new.txt").unlink()
        (self.repo / "a.txt").unlink()
        self.assertNotEqual(self.digest(), clean)

    def test_mode_change_alters_the_digest(self):
        clean = self.digest()
        (self.repo / "a.txt").chmod(0o755)
        self.assertNotEqual(self.digest(), clean)

    def test_digest_is_independent_of_index_and_commits(self):
        (self.repo / "a.txt").write_text("two\n")
        (self.repo / "b.txt").write_text("new\n")
        dirty = self.digest()
        git(self.repo, "add", "-A")
        self.assertEqual(self.digest(), dirty)
        git(self.repo, "commit", "-q", "-m", "change")
        self.assertEqual(self.digest(), dirty)
        self.assertFalse(source_state(self.repo)["dirty"])

    def test_ignored_and_empty_untracked_files_are_excluded(self):
        clean = self.digest()
        (self.repo / "ignored").mkdir()
        (self.repo / "ignored/build.out").write_text("artifact")
        (self.repo / ".mcp.json").write_text("")  # sandbox placeholder
        self.assertEqual(self.digest(), clean)

    @unittest.skipIf(os.geteuid() == 0, "root bypasses file permissions")
    def test_read_denied_tracked_file_keeps_its_index_entry(self):
        clean = self.digest()
        path = self.repo / "a.txt"
        path.write_text("")  # sandbox mask: empty and unreadable
        path.chmod(0)
        self.addCleanup(path.chmod, 0o644)
        self.assertEqual(self.digest(), clean)

    def test_outside_a_repository_fails(self):
        with tempfile.TemporaryDirectory() as other:
            with self.assertRaises(subprocess.CalledProcessError):
                source_state(Path(other))

    def report(self, status="AGENT_ACCEPTED", unchanged=True):
        out = self.repo / "ignored"
        out.mkdir(exist_ok=True)
        write_report(out, [], status, True, [], source_state(self.repo), unchanged)
        return out / "report.json"

    def test_check_evidence(self):
        path = self.report()
        self.assertEqual(check_evidence(path, self.repo), 0)
        (self.repo / "a.txt").write_text("two\n")
        self.assertEqual(check_evidence(path, self.repo), 1)

    def test_check_evidence_rejects_failed_or_unbound_reports(self):
        self.assertEqual(check_evidence(self.report("AGENT_REJECTED"), self.repo), 1)
        self.assertEqual(check_evidence(self.report(unchanged=False), self.repo), 2)
        legacy = self.repo / "ignored/legacy.json"
        legacy.write_text(json.dumps({"schema_version": 1, "status": "ACCEPTED"}))
        self.assertEqual(check_evidence(legacy, self.repo), 2)
        self.assertEqual(check_evidence(self.repo / "missing.json", self.repo), 2)


if __name__ == "__main__":
    unittest.main()
