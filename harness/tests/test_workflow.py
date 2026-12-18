"""Contract tests for the owner workflow scripts and the agent stop gate."""
import importlib.machinery
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

HARNESS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(HARNESS))
import workflow  # noqa: E402


def load(path, name):
    loader = importlib.machinery.SourceFileLoader(name, str(path))
    spec = importlib.util.spec_from_loader(loader.name, loader)
    module = importlib.util.module_from_spec(spec)
    loader.exec_module(module)
    return module


verify = workflow.load_verify()
stop_gate = load(HARNESS / "safety/stop-gate", "stop_gate")
finish = load(HARNESS / "finish", "finish")
start = load(HARNESS / "start", "start")


def git(repo, *args):
    return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid",
                           *args], cwd=repo, check=True, capture_output=True, text=True).stdout


class RepoTestCase(unittest.TestCase):
    """A repository with main and a feature branch, as the scripts see it."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.repo = Path(self.temp.name)
        git(self.repo, "init", "-q", "-b", "main")
        git(self.repo, "config", "diff.mnemonicPrefix", "true")  # owner setting seen in the wild
        self.write(".gitignore", ".agent-results/\n")
        self.write("README.md", "docs\n")
        self.write("src/Plans/Service.cs", "class Service {}\n")
        self.write("tests/Plans/ServiceTests.cs", "[Fact] public void A() {}\n[Fact] public void B() {}\n")
        git(self.repo, "add", "-A")
        git(self.repo, "commit", "-q", "-m", "init")
        git(self.repo, "switch", "-q", "-c", "issue-7-feature")

    def write(self, name, text):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def report(self, status="AGENT_ACCEPTED"):
        out = self.repo / ".agent-results" / f"20261218T10000{len(workflow.reports(self.repo))}Z-run"
        out.mkdir(parents=True)
        verify.write_report(out, [], status, True, [], verify.source_state(self.repo), True)
        return out / "report.json"


class ChangeDetectionTests(RepoTestCase):
    def test_dotnet_relevance(self):
        for path in ("src/Plans/A.cs", "tests/X/Y.csproj", "global.json", "Directory.Build.props",
                     ".editorconfig", "MetricGate.slnx"):
            self.assertTrue(workflow.dotnet_relevant(path), path)
        for path in ("README.md", "docs/QUALITY.md", "src/Web/Admin/app.ts", ".github/workflows/ci.yml"):
            self.assertFalse(workflow.dotnet_relevant(path), path)

    def test_changed_paths_cover_commits_working_tree_and_untracked(self):
        self.write("src/Plans/Service.cs", "class Service { }\n")
        git(self.repo, "commit", "-qam", "branch commit")
        self.write("README.md", "changed\n")
        (self.repo / "tests/Plans/ServiceTests.cs").unlink()
        self.write("src/Plans/New.cs", "class New {}\n")
        self.write(".agent-results/ignored.txt", "x")
        changes = workflow.changed_paths(self.repo, workflow.base_commit(self.repo))
        self.assertEqual(changes, {"src/Plans/Service.cs": "M", "README.md": "M",
                                   "tests/Plans/ServiceTests.cs": "D", "src/Plans/New.cs": "?"})

    def flags(self):
        base = workflow.base_commit(self.repo)
        return dict(workflow.review_flags(self.repo, base, workflow.changed_paths(self.repo, base)))

    def test_review_flags(self):
        self.write("tests/Plans/ServiceTests.cs", '[Fact(Skip = "later")] public void A() {}\n')
        self.write("src/Plans/Auth/Policy.cs", "#pragma warning disable CS0168\n[AllowAnonymous]\n")
        self.write("src/Plans/Plans.csproj", '<PackageReference Include="X" Version="1" />\n')
        self.write(".github/workflows/ci.yml", "on: push\n")
        self.write("harness/verify", "Skip = 1\n")
        flags = self.flags()
        self.assertIn("tests/Plans/ServiceTests.cs", flags["skipped test"])
        self.assertIn("src/Plans/Auth/Policy.cs", flags["warning suppression"])
        self.assertIn("src/Plans/Auth/Policy.cs", flags["anonymous access"])
        self.assertIn("src/Plans/Auth/Policy.cs", flags["security-sensitive"])
        self.assertIn("src/Plans/Plans.csproj", flags["package reference"])
        self.assertIn("src/Plans/Plans.csproj", flags["build configuration"])
        self.assertIn(".github/workflows/ci.yml", flags["CI or deployment"])
        self.assertEqual(flags["harness or policy"], "harness/verify")
        self.assertNotIn("harness/verify", flags["skipped test"])
        self.assertEqual(flags["fewer test methods"], "2 removed, 1 added")

    def test_deleted_test_file_is_flagged(self):
        (self.repo / "tests/Plans/ServiceTests.cs").unlink()
        self.assertEqual(self.flags()["deleted test file"], "tests/Plans/ServiceTests.cs")

    def test_no_flags_for_plain_changes(self):
        self.write("README.md", "more docs\n")
        self.assertEqual(self.flags(), {})


class StopGateTests(RepoTestCase):
    def decide(self, **event):
        return stop_gate.decide(event, self.repo)

    def test_allows_without_relevant_changes(self):
        self.write("README.md", "docs only\n")
        self.assertEqual(self.decide(), {})

    def test_blocks_relevant_change_without_report(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        result = self.decide()
        self.assertEqual(result["decision"], "block")
        self.assertIn("No verification report exists", result["reason"])
        self.assertIn("./harness/verify --agent", result["reason"])

    def test_allows_with_current_passing_report(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        self.report()
        self.assertEqual(self.decide(), {})

    def test_blocks_stale_or_failed_report(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        self.report()
        self.write("src/Plans/Service.cs", "class Service { int y; }\n")
        self.assertIn("stale", self.decide()["reason"])
        self.report("AGENT_REJECTED")
        self.assertIn("AGENT_REJECTED", self.decide()["reason"])

    def test_second_attempt_is_allowed(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        self.assertEqual(self.decide(stop_hook_active=True), {})

    def test_cli_always_prints_json(self):
        result = subprocess.run([str(HARNESS / "safety/stop-gate")], input="not json",
                                capture_output=True, text=True, check=True)
        self.assertIn(json.loads(result.stdout).get("decision", "allow"), {"allow", "block"})


class FinishTests(RepoTestCase):
    def test_ready_only_with_current_evidence(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        self.assertFalse(finish.assess(self.repo)["ready"])
        self.report()
        result = finish.assess(self.repo)
        self.assertTrue(result["ready"])
        self.assertIn("AGENT_ACCEPTED", finish.evidence_line(result))

    def test_docs_only_needs_no_evidence_but_needs_changes(self):
        self.assertFalse(finish.assess(self.repo)["ready"])
        self.write("README.md", "docs only\n")
        result = finish.assess(self.repo)
        self.assertTrue(result["ready"])
        self.assertIn("not required", finish.evidence_line(result))

    def test_pr_body_links_issue_and_lists_flags(self):
        self.write("src/Plans/Plans.csproj", '<PackageReference Include="X" Version="1" />\n')
        self.report()
        body = finish.pr_body(finish.assess(self.repo))
        self.assertTrue(body.startswith("Closes #7\n"))
        self.assertIn("`AGENT_ACCEPTED`", body)
        self.assertIn("- package reference: src/Plans/Plans.csproj", body)
        self.assertNotIn("Co-Authored-By", body)

    def test_ship_refuses_main_and_unready_states(self):
        self.write("src/Plans/Service.cs", "class Service { int x; }\n")
        result = finish.assess(self.repo)
        self.assertEqual(finish.ship(result, "msg"), 1)  # not ready
        self.report()
        result = dict(finish.assess(self.repo), branch="main")
        self.assertEqual(finish.ship(result, "msg"), 1)
        with patch.object(sys.stdin, "isatty", return_value=False):
            self.assertEqual(finish.ship(finish.assess(self.repo), "msg"), 1)


class StartTests(unittest.TestCase):
    issue = {"number": 241, "title": "CI drift check: OpenAPI specs!", "url": "https://x/241",
             "body": "Do it.\n"}

    def test_prompt_contains_issue_and_template_rules(self):
        prompt = start.build_prompt(self.issue)
        self.assertIn("<issue>\n#241 CI drift check: OpenAPI specs!\nhttps://x/241\n\nDo it.\n</issue>",
                      prompt)
        self.assertIn("Do not commit, push or modify GitHub resources.", prompt)
        self.assertNotIn("{issue}", prompt)

    def test_branch_name(self):
        self.assertEqual(start.branch_name(self.issue), "issue-241-ci-drift-check-openapi-specs")
        self.assertEqual(start.branch_name(dict(self.issue, title="!!!")), "issue-241-work")
        self.assertEqual(workflow.issue_from_branch("issue-241-ci-drift"), 241)
        self.assertIsNone(workflow.issue_from_branch("main"))

    def test_codex_profile_drift(self):
        with tempfile.TemporaryDirectory() as home:
            with patch.dict(os.environ, {"CODEX_HOME": home}):
                self.assertTrue(start.codex_profile_drift())
                profile = (HARNESS / "safety/metricgate.config.toml").read_text()
                installed = Path(home) / "metricgate.config.toml"
                installed.write_text('model = "local-choice"\n' + profile)
                self.assertEqual(start.codex_profile_drift(), [])
                installed.write_text(profile.replace("hooks = true", "hooks = false"))
                self.assertEqual(start.codex_profile_drift(), ["features"])


if __name__ == "__main__":
    unittest.main()
