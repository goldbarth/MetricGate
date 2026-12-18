"""Contract tests for the separate agent scope and native settings generation."""
import importlib.machinery
import importlib.util
import json
import subprocess
import sys
import tempfile
import shutil
import os
import tomllib
import unittest
from unittest.mock import patch
from pathlib import Path

HERE = Path(__file__).resolve().parent
HARNESS = HERE.parent
loader = importlib.machinery.SourceFileLoader("safety_verify", str(HARNESS / "verify"))
spec = importlib.util.spec_from_loader(loader.name, loader)
verify = importlib.util.module_from_spec(spec)
loader.exec_module(verify)


def git_commit_all(repo):
    for args in (["init", "-q"], ["add", "-A"],
                 ["-c", "user.name=t", "-c", "user.email=t@example.invalid",
                  "commit", "-q", "-m", "fixture"]):
        subprocess.run(["git", *args], cwd=repo, check=True, capture_output=True)


class SafetyScopeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.out = Path(self.temp.name)
        self.catalogue = verify.load_checks(HARNESS / "checks.json")

    def test_explicit_agent_scope_and_offline_build(self):
        selected, omitted = verify.agent_checks(self.catalogue, self.out)
        self.assertEqual({x["id"] for x in selected}, verify.AGENT_CHECKS)
        self.assertEqual(set(omitted), {"plans-integration", "usage-integration",
                                       "enforcement-integration", "bff-integration"})
        build = next(x for x in selected if x["id"] == "dotnet-build")
        self.assertIn("--no-restore", build["argv"])
        self.assertIn("--disable-build-servers", build["argv"])
        self.assertIn("-maxcpucount:1", build["argv"])
        self.assertIn("-p:UseSharedCompilation=false", build["argv"])
        # Test applications run directly in both modes: `dotnet test` needs
        # socket or pipe IPC that the restricted sessions deny.
        unit = next(x for x in selected if x["id"] == "plans-unit")
        command, trx = verify.command_for(unit, self.out)
        original_unit = next(x for x in self.catalogue if x["id"] == "plans-unit")
        original_command, _ = verify.command_for(original_unit, self.out)
        self.assertEqual(command, original_command)
        self.assertEqual(command[:2], ["dotnet", "run"])
        self.assertNotIn("test", command)
        self.assertIn("--no-build", command)
        self.assertEqual(command[command.index("-result-trx") + 1], str(trx.resolve()))
        gate = next(x for x in selected if x["id"] == "maintainability-gates")
        self.assertEqual(gate["argv"][-2:], ["--results-root", str(self.out)])
        original = next(x for x in self.catalogue if x["id"] == "dotnet-build")
        self.assertNotIn("--no-restore", original["argv"])

    def test_new_check_not_implicitly_approved(self):
        additional = {"id": "future-integration", "category": "behaviour",
                      "kind": "command", "argv": ["unexpected"]}
        selected, omitted = verify.agent_checks(self.catalogue + [additional], self.out)
        self.assertIn("future-integration", omitted)
        self.assertNotIn(additional, selected)

    def test_missing_required_agent_check_is_rejected(self):
        with self.assertRaises(ValueError):
            verify.agent_checks([x for x in self.catalogue if x["id"] != "architecture"], self.out)

    def test_dependency_on_omitted_check_is_rejected(self):
        checks = [dict(x) for x in self.catalogue]
        next(x for x in checks if x["id"] == "maintainability-gates")["requires"] = ["plans-integration"]
        with self.assertRaises(ValueError):
            verify.agent_checks(checks, self.out)

    def test_reports_distinguish_partial_and_full(self):
        verify.write_report(self.out, [], "AGENT_ACCEPTED", True, ["plans-integration"])
        report = json.loads((self.out / "report.json").read_text())
        self.assertEqual(report["status"], "AGENT_ACCEPTED")
        self.assertFalse(report["full_verification"])
        self.assertEqual(report["omitted_checks"], ["plans-integration"])
        verify.write_report(self.out, [], "ACCEPTED")
        report = json.loads((self.out / "report.json").read_text())
        self.assertTrue(report["full_verification"])

    def test_agent_cli_result_is_not_full_acceptance(self):
        repo = self.out / "repo"
        h = repo / "harness"
        h.mkdir(parents=True)
        shutil.copy2(HARNESS / "verify", h / "verify")
        shutil.copy2(HARNESS / "checks.json", h / "checks.json")
        (h / "tests").mkdir()
        (repo / ".gitignore").write_text(".agent-results/\n__pycache__/\nresults/\n")
        (h / "tests/test_stub.py").write_text(
            "import unittest\nclass Stub(unittest.TestCase):\n"
            "    def test_pass(self): self.assertTrue(True)\n")
        for check in self.catalogue:
            if check["kind"] == "dotnet-test":
                path = repo / check["project"]
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text("<Project />")
        (h / "maintainability").mkdir()
        stub = h / "maintainability/gate"
        stub.write_text("#!/usr/bin/env python3\nimport sys\n"
                        "assert sys.argv[1:3] == ['verify', '--results-root']\n")
        stub.chmod(0o755)
        bin_dir = self.out / "bin"
        bin_dir.mkdir()
        dotnet = bin_dir / "dotnet"
        dotnet.write_text("#!" + sys.executable + "\n" + r"""
import os, sys
from pathlib import Path
runtime = Path(os.environ["XDG_RUNTIME_DIR"])
assert runtime == Path(os.environ["DOTNET_CLI_HOME"]).parent / "xdg-runtime"
assert runtime.stat().st_mode & 0o777 == 0o700
locks = runtime / ".dotnet" / "shm"
locks.mkdir(parents=True, exist_ok=True)
(locks / "fixture-lock").write_text("private fixture mutex")
args = sys.argv[1:]
assert os.environ["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"] == "true"
assert os.environ["METRICGATE_AGENT_VERIFY"] == "1"
if args[0] == "build":
    if os.environ.get("FIXTURE_TOUCH_SOURCE"):
        Path("harness/checks.json").write_text(Path("harness/checks.json").read_text() + " ")
    assert "--no-restore" in args
    assert "-maxcpucount:1" in args
    assert "-p:UseSharedCompilation=false" in args
    assert "--disable-build-servers" in args
elif args[0] == "run":
    assert "Integration" not in args[args.index("--project")+1]
    assert "--no-build" in args
    trx = Path(args[args.index("-result-trx")+1])
    trx.write_text('<TestRun><ResultSummary><Counters total="1" executed="1" passed="1" failed="0" /></ResultSummary></TestRun>')
else:
    sys.exit(99)
""")
        dotnet.chmod(0o755)
        git_commit_all(repo)
        host_runtime = self.out / "host-runtime"
        host_runtime.mkdir(mode=0o700)
        env = dict(os.environ, PATH=str(bin_dir) + os.pathsep + os.environ["PATH"],
                   TMPDIR=str(self.out), XDG_RUNTIME_DIR=str(host_runtime))
        result = subprocess.run([sys.executable, str(h / "verify"), "--agent"],
                                cwd=repo, env=env, text=True, capture_output=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("Registered sensors: AGENT_ACCEPTED", result.stdout)
        paths = list(repo.glob(".agent-results/*/report.json"))
        self.assertEqual(len(paths), 1)
        report = json.loads(paths[0].read_text())
        self.assertFalse(report["full_verification"])
        self.assertEqual(report["status"], "AGENT_ACCEPTED")
        self.assertTrue(report["source_unchanged"])
        self.assertEqual(report["source"], verify.source_state(repo))
        self.assertTrue(all("duration_seconds" in check for check in report["checks"]))
        self.assertEqual(len(report["checks"]), 8)
        self.assertEqual(len(report["omitted_checks"]), 4)
        self.assertTrue((paths[0].parent / "xdg-runtime/.dotnet/shm/fixture-lock").is_file())
        self.assertEqual(list(host_runtime.iterdir()), [])
        self.assertFalse((h / "results").exists())

        # The same entrypoint must return useful diagnostics on failure,
        # without requiring the agent's Read tool to access a temp directory.
        (h / "tests/test_stub.py").write_text(
            "import unittest\nclass Stub(unittest.TestCase):\n"
            "    def test_fail(self): self.fail('fixture failure detail')\n")
        rejected = subprocess.run([sys.executable, str(h / "verify"), "--agent"],
                                  cwd=repo, env=env, text=True, capture_output=True)
        self.assertEqual(rejected.returncode, 1, rejected.stdout + rejected.stderr)
        self.assertIn("Registered sensors: AGENT_REJECTED", rejected.stdout)
        self.assertIn("fixture failure detail", rejected.stdout)
        self.assertIn("harness-self-test: diagnostic log excerpt", rejected.stdout)
        # A failing self-test rejects the run but no longer blocks the build;
        # CI runs the self-tests as their own job.
        self.assertIn("PASS     dotnet-build", rejected.stdout)
        self.assertFalse((h / "results").exists())
        reports = list(repo.glob(".agent-results/*/report.json"))
        self.assertEqual(len(reports), 2)
        rejected_report = next(path for path in reports if path != paths[0])
        self.assertEqual(json.loads(rejected_report.read_text())["status"], "AGENT_REJECTED")
        self.assertIn("fixture failure detail",
                      (rejected_report.parent / "harness-self-test.log").read_text())

        # A source change during the run invalidates otherwise passing evidence.
        (h / "tests/test_stub.py").write_text(
            "import unittest\nclass Stub(unittest.TestCase):\n"
            "    def test_pass(self): self.assertTrue(True)\n")
        moving = subprocess.run([sys.executable, str(h / "verify"), "--agent"], cwd=repo,
                                env=dict(env, FIXTURE_TOUCH_SOURCE="1"),
                                text=True, capture_output=True)
        self.assertEqual(moving.returncode, 1, moving.stdout + moving.stderr)
        self.assertIn("Source changed during verification", moving.stderr)
        newest = max(repo.glob(".agent-results/*/report.json"), key=lambda p: p.stat().st_mtime)
        moving_report = json.loads(newest.read_text())
        self.assertEqual(moving_report["status"], "AGENT_REJECTED")
        self.assertFalse(moving_report["source_unchanged"])
        self.assertTrue(all(c["status"] == "PASS" for c in moving_report["checks"]))

    def test_failure_excerpt_is_bounded_and_strips_control_characters(self):
        log = self.out / "failure.log"
        log.write_bytes(b"discarded prefix" + b"x" * 100 + b"\x1b[31mfailure")
        excerpt = verify.failure_log_excerpt(log, limit=32)
        self.assertNotIn("discarded prefix", excerpt)
        self.assertIn("Earlier output omitted", excerpt)
        self.assertIn("failure", excerpt)
        self.assertNotIn("\x1b", excerpt)
        self.assertLessEqual(len(excerpt), 32 + len("[Earlier output omitted]\n"))

    def test_temp_cli_home(self):
        with patch.dict(os.environ, {"XDG_RUNTIME_DIR": "/run/user/1000"}):
            env = verify.agent_environment(self.out)
            self.assertEqual(os.environ["XDG_RUNTIME_DIR"], "/run/user/1000")
        self.assertEqual(env["DOTNET_CLI_HOME"], str(self.out / "dotnet-home"))
        self.assertTrue(Path(env["DOTNET_CLI_HOME"]).is_dir())
        self.assertEqual(env["XDG_RUNTIME_DIR"], str(self.out / "xdg-runtime"))
        runtime = Path(env["XDG_RUNTIME_DIR"])
        self.assertTrue(runtime.is_dir())
        self.assertEqual(runtime.stat().st_mode & 0o777, 0o700)
        self.assertEqual(env["GIT_OPTIONAL_LOCKS"], "0")
        self.assertEqual(env["METRICGATE_AGENT_VERIFY"], "1")
        self.assertEqual(env["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"], "true")

    def test_agent_path_appends_owner_local_bin_without_reordering(self):
        owner_home = self.out / "owner-home"
        with patch.dict(os.environ, {"HOME": str(owner_home), "PATH": "/usr/bin:/bin"}):
            env = verify.agent_environment(self.out)
            self.assertEqual(os.environ["PATH"], "/usr/bin:/bin")
        self.assertEqual(env["PATH"].split(os.pathsep),
                         ["/usr/bin", "/bin", str(owner_home / ".local/bin")])

    def test_sdk_configuration_pins_exact_stable_version(self):
        config = HARNESS.parent / "global.json"
        self.assertTrue(config.is_file() and not config.is_symlink())
        sdk = json.loads(config.read_text())["sdk"]
        self.assertEqual(sdk, {"version": "11.0.101",
                               "rollForward": "disable",
                               "allowPrerelease": False})


class NativeConfigTests(unittest.TestCase):
    def test_codex_profile_static_contract(self):
        p = tomllib.loads((HARNESS / "safety/metricgate.config.toml").read_text())
        self.assertEqual(p["approval_policy"], "never")
        profile = p["permissions"][p["default_permissions"]]
        self.assertFalse(profile["network"]["enabled"])
        self.assertFalse(profile["network"]["dangerously_allow_all_unix_sockets"])
        self.assertEqual(profile["network"]["unix_sockets"],
                         {"/run/docker.sock": "deny", "/var/run/docker.sock": "deny"})
        paths = profile["filesystem"][":workspace_roots"]
        self.assertEqual(paths["."], "write")
        for name in ("harness", ".git", ".gitmodules", ".agents", ".codex", ".claude",
                     ".mcp.json", "AGENTS.md", "CLAUDE.md", "docs/QUALITY.md",
                     "docs/PRINCIPLES.md", ".aws"):
            self.assertEqual(paths[name], "read")
        for name in (".aws/**", ".env", "**/.env", "**/.env.*", "**/*.pfx", "**/*.p12",
                     "harness/safety/probe-denied.env"):
            self.assertEqual(paths[name], "deny")
        self.assertTrue(p["features"]["hooks"])
        self.assertEqual([h["command"] for group in p["hooks"]["Stop"] for h in group["hooks"]],
                         ["./harness/safety/stop-gate"])
        self.assertEqual(set(p["hooks"]), {"Stop"})
        self.assertFalse(set(paths) & {"src", "tests", "contracts", "infra", ".github",
                                      "docs", "global.json", "Directory.Build.props",
                                      "docker-compose.yml", ".agent-results"})

    def test_claude_settings_static_contract(self):
        result = subprocess.run([sys.executable, str(HARNESS / "safety/launch-claude"),
                                 "--print-settings"], check=True, capture_output=True, text=True)
        s = json.loads(result.stdout)
        self.assertTrue(s["sandbox"]["enabled"])
        self.assertTrue(s["sandbox"]["failIfUnavailable"])
        self.assertFalse(s["sandbox"]["allowUnsandboxedCommands"])
        self.assertTrue(s["sandbox"]["autoAllowBashIfSandboxed"])
        self.assertFalse(s["sandbox"]["network"]["allowAllUnixSockets"])
        self.assertEqual(s["sandbox"]["network"]["allowedDomains"], [])
        self.assertTrue(s["sandbox"]["network"]["strictAllowlist"])
        self.assertIn(str(HARNESS), s["sandbox"]["filesystem"]["denyWrite"])
        for name in (".git", ".gitmodules", ".agents", ".codex", ".claude", ".mcp.json",
                     "AGENTS.md", "CLAUDE.md", "docs/QUALITY.md", "docs/PRINCIPLES.md"):
            path = str(HARNESS.parent / name)
            self.assertIn(path, s["sandbox"]["filesystem"]["denyWrite"])
            self.assertIn(f"Edit(/{path})", s["permissions"]["deny"])
        for name in ("src", "tests", "contracts", "infra", ".github", "docs",
                     "global.json", "Directory.Build.props", "Directory.Build.targets",
                     "Directory.Packages.props", "nuget.config", "NuGet.config", "NuGet.Config",
                     ".editorconfig", "docker-compose.yml", ".agent-results"):
            self.assertNotIn(str(HARNESS.parent / name), s["sandbox"]["filesystem"]["denyWrite"])
        self.assertIn(str(HARNESS / "safety/probe-denied.env"), s["sandbox"]["filesystem"]["denyRead"])
        self.assertIn(f"Edit(/{HARNESS.parent}/**)", s["permissions"]["allow"])
        self.assertIn("Bash(./harness/verify --agent)", s["permissions"]["allow"])
        self.assertIn("Bash(sudo *)", s["permissions"]["deny"])
        self.assertIn("Bash(docker *)", s["permissions"]["deny"])
        self.assertEqual(s["permissions"]["defaultMode"], "dontAsk")
        # Hooks run outside the sandbox: only the reviewed stop gate is configured.
        self.assertFalse(s["disableAllHooks"])
        self.assertEqual(s["hooks"], {"Stop": [{"hooks": [{
            "type": "command", "command": str(HARNESS / "safety/stop-gate"), "timeout": 60}]}]})


if __name__ == "__main__":
    unittest.main()
