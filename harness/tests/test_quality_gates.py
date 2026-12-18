"""Regression and command-level tests for quality policy; no external tools."""
import hashlib
import importlib.machinery
import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import test_maintainability as fixtures

HERE = Path(__file__).resolve().parent
GATE = HERE.parent / "maintainability" / "gate"
loader = importlib.machinery.SourceFileLoader("quality_gate", str(GATE))
spec = importlib.util.spec_from_loader(loader.name, loader)
gate = importlib.util.module_from_spec(spec)
loader.exec_module(gate)


class DiagnosticIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.sarif = self.root / "sarif"
        self.sarif.mkdir()

    def snapshot(self, line=1, filename="Example.cs", message="warning", count=1,
                 project="Plans", rule="CA1000", severity="warning"):
        item = {"ruleId": rule, "level": severity, "message": {"text": message},
                "locations": [{"physicalLocation": {
                    "artifactLocation": {"uri": (self.root / filename).as_uri()},
                    "region": {"startLine": line}}}]}
        (self.sarif / (project + ".sarif")).write_text(json.dumps({
            "version": "2.1.0", "runs": [{"results": [item] * count}]}))
        return gate.diagnostic_snapshot(self.sarif, self.root)

    def test_line_shifts_are_stable(self):
        initial, _ = self.snapshot(line=1)
        later, _ = self.snapshot(line=99)
        self.assertEqual(initial, later)
        self.assertEqual(next(iter(later.values()))["identity"]["locations"], ["Example.cs"])

    def test_message_file_and_rule_are_independent(self):
        initial, _ = self.snapshot()
        different, _ = self.snapshot(message="different")
        self.assertNotEqual(set(initial), set(different))
        different, _ = self.snapshot(filename="Other.cs")
        self.assertNotEqual(set(initial), set(different))
        different, _ = self.snapshot(rule="CA1001")
        self.assertNotEqual(set(initial), set(different))

    def test_duplicate_occurrences_are_counted(self):
        records, severities = self.snapshot(count=2)
        self.assertEqual(severities, {"warning": 2})
        self.assertEqual(next(iter(records.values()))["count"], 2)

    def test_notes_are_advisory(self):
        records, severities = self.snapshot(severity="note")
        self.assertEqual(records, {})
        self.assertEqual(severities, {"note": 1})


class GateRunnerTests(unittest.TestCase):
    # Reuse the same isolated fake-tool repository, without inheriting tests.
    setUp = fixtures.RunnerTests.setUp
    git = fixtures.RunnerTests.git
    install_mock_tools = fixtures.RunnerTests.install_mock_tools

    @property
    def policy(self):
        return self.root / "harness" / "maintainability" / "policy-baseline.json"

    def run_gate(self, action, owner=False, expected=0, expected_output=None, **env):
        # The ordinary fixture intentionally reports a formatting difference.
        overrides = {"CLEAN_FORMAT": "1", **env}
        if not overrides["CLEAN_FORMAT"]:
            overrides.pop("CLEAN_FORMAT")
        run_env = {**self.env, **overrides}
        args = [sys.executable, str(self.runner.parent / "gate"), action]
        if owner:
            args.append("--owner-approved")
        result = subprocess.run(args, cwd=self.root, env=run_env,
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, expected, result.stdout + result.stderr)
        if expected_output is not None:
            self.assertIn(expected_output, result.stdout)
        lines = [line for line in result.stdout.splitlines() if line.startswith("Gate evidence: ")]
        if lines:
            report = json.loads(Path(lines[-1].removeprefix("Gate evidence: ")).read_text())
            if report["status"] == "ERROR":
                self.assertIn(f"Quality gates ERROR: {report['reason']}\n", result.stderr)
            return report
        return None

    def init(self):
        result = self.run_gate("init", owner=True)
        self.assertEqual(result["status"], "PASS")
        self.assertTrue(self.policy.is_file())

    def test_initialize_then_verify_read_only(self):
        self.init()
        old = self.policy.read_bytes()
        result = self.run_gate("verify")
        self.assertEqual(result["status"], "PASS")
        self.assertEqual(set(result["checks"]), set(gate.EXPECTED))
        self.assertEqual(old, self.policy.read_bytes())

    def test_no_policy_and_no_owner_approval_fail_closed(self):
        self.run_gate("verify", expected=2)
        self.assertFalse(self.policy.exists())
        self.run_gate("init", expected=2)
        self.assertFalse(self.policy.exists())

    def test_initialization_cannot_overwrite(self):
        self.init()
        old = self.policy.read_bytes()
        self.run_gate("init", owner=True, expected=2)
        self.assertEqual(old, self.policy.read_bytes())

    def test_new_warning_rejected(self):
        self.init()
        old = self.policy.read_bytes()
        result = self.run_gate("verify", expected=1, NEW_WARNING="1")
        self.assertEqual(result["checks"]["roslyn"]["new_warnings"], 3)
        self.assertFalse(result["checks"]["roslyn"]["pass"])
        self.assertEqual(old, self.policy.read_bytes())

    def test_same_total_does_not_hide_replacement_warning(self):
        self.init()
        result = self.run_gate("verify", expected=1, REMOVE_FINDINGS="1", NEW_WARNING="1")
        self.assertEqual(result["checks"]["roslyn"]["new_warnings"], 3)
        self.assertFalse(result["checks"]["roslyn"]["pass"])

    def test_same_total_does_not_hide_replacement_clone(self):
        self.init()
        old = self.policy.read_bytes()
        result = self.run_gate("verify", REPLACE_CLONE="1",
                               expected_output="ADVISORY duplication: 1 new clone occurrence(s)")
        self.assertEqual(result["status"], "PASS")
        self.assertEqual(result["checks"]["duplication"]["status"], "ADVISORY")
        self.assertEqual(result["checks"]["duplication"]["new_clones"], 1)
        self.assertEqual(result["checks"]["duplication"]["new_fingerprints"], {"other": 1})
        self.assertEqual(self.policy.read_bytes(), old)

    def test_configuration_change_requires_review(self):
        self.init()
        original_policy = self.policy.read_bytes()
        hashes = json.loads(original_policy)["context"]["configuration_hashes"]
        differences = []
        for name in ("analyzers.targets", "jscpd.json"):
            cfg = self.runner.parent / name
            cfg.write_text(cfg.read_text() + "\n")
            actual = hashlib.sha256(cfg.read_bytes()).hexdigest()
            differences.append(f'  configuration_hashes.{name}: '
                               f'expected "{hashes[name]}", actual "{actual}"')
        result = self.run_gate("verify", expected=2)
        self.assertEqual(result["status"], "ERROR")
        self.assertEqual(result["reason"].splitlines(), [
            "Tool versions or analysis settings changed; owner review required.",
            *differences,
        ])
        self.assertEqual(self.policy.read_bytes(), original_policy)

    def test_new_clone_occurrence_is_advisory(self):
        self.init()
        result = self.run_gate("verify", NEW_CLONE="1")
        self.assertEqual(result["status"], "PASS")
        self.assertEqual(result["checks"]["duplication"]["status"], "ADVISORY")
        self.assertEqual(result["checks"]["duplication"]["new_clones"], 1)
        self.assertEqual(result["checks"]["duplication"]["new_fingerprints"], {"abcdef": 1})

    def test_absolute_format_and_complexity_reject(self):
        self.init()
        result = self.run_gate("verify", expected=1, CLEAN_FORMAT="", HIGH_COMPLEXITY="1")
        self.assertFalse(result["checks"]["whitespace"]["pass"])
        self.assertFalse(result["checks"]["complexity"]["pass"])
        self.assertEqual(result["checks"]["complexity"]["ccn_max"], 11)

    def test_missing_fingerprint_report_rejected(self):
        self.init()
        result = self.run_gate("verify", expected=2, MISSING_FINGERPRINT="1")
        self.assertEqual(result["status"], "ERROR")

    def test_prune_only_decreases_allowances(self):
        self.init()
        result = self.run_gate("prune", owner=True, REMOVE_FINDINGS="1")
        self.assertEqual(result["removed_warning_allowances"], 3)
        self.assertEqual(result["removed_clone_allowances"], 1)
        policy = json.loads(self.policy.read_text())
        self.assertEqual(policy["diagnostics"], {})
        self.assertEqual(policy["clones"], {})
        # Reintroducing old debt after pruning is a regression.
        result = self.run_gate("verify", expected=1)
        self.assertEqual(result["checks"]["roslyn"]["new_warnings"], 3)
        self.assertEqual(result["checks"]["duplication"]["new_clones"], 1)

    def test_prune_never_accepts_new_findings(self):
        self.init()
        old = self.policy.read_bytes()
        self.run_gate("prune", owner=True, expected=2, NEW_WARNING="1")
        self.run_gate("prune", owner=True, expected=2, NEW_CLONE="1")
        self.assertEqual(old, self.policy.read_bytes())

    def test_invalid_fingerprint_snapshot(self):
        p = self.root / "snapshot.json"
        p.write_text(json.dumps({"version": 1, "fingerprints": {"abc": 1}}))
        with self.assertRaises(ValueError):
            gate.measurement.duplicate_fingerprints(p, 2)


if __name__ == "__main__":
    unittest.main()
