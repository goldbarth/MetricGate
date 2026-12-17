"""Contract tests for the maintainability baseline (no .NET or third-party tools)."""
import importlib.machinery
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from pathlib import Path

HERE = Path(__file__).resolve().parent
RUNNER = HERE.parent / "maintainability" / "baseline"
loader = importlib.machinery.SourceFileLoader("maintainability_baseline", str(RUNNER))
spec = importlib.util.spec_from_loader(loader.name, loader)
baseline = importlib.util.module_from_spec(spec)
loader.exec_module(baseline)


def copy_fixture_tools(source, target):
    """Copy only executable test dependencies, never the owner's policy or state."""
    target.mkdir(parents=True)
    for name in ("baseline", "gate", "analyzers.targets", "jscpd.json"):
        shutil.copy2(source / name, target / name)


def fixture_git_environment():
    # A disposable fixture must never inherit the owner's signing, hooks,
    # aliases, templates, repository paths, or injected Git configuration.
    env = {key: value for key, value in os.environ.items()
           if not key.startswith("GIT_")}
    env.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull,
               GIT_ATTR_NOSYSTEM="1", GIT_TERMINAL_PROMPT="0")
    return env


class MeasurementTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def json(self, name, data):
        p = self.root / name
        p.write_text(json.dumps(data))
        return p

    def sarif(self, name, results):
        return self.json(name + ".sarif", {"version": "2.1.0", "runs": [
            {"tool": {"driver": {"name": "Microsoft compiler"}}, "results": results}]})

    def test_sarif_counts_findings(self):
        self.sarif("Foo", [{"ruleId": "CA1000", "level": "warning"}] * 2)
        self.sarif("Bar", [])
        result = baseline.analyze_sarif(self.root, ["Foo", "Bar"])
        self.assertEqual(result["diagnostic_occurrences"], 2)
        self.assertEqual(result["by_project"], {"Foo": 2, "Bar": 0})

    def test_sarif_missing_project_is_error(self):
        self.sarif("Foo", [])
        with self.assertRaises(ValueError):
            baseline.analyze_sarif(self.root, ["Foo", "Bar"])

    def test_format_findings_are_measurements(self):
        p = self.json("report.json", [{"FilePath": str(self.root / "Foo.cs"),
                                       "FileChanges": [{"LineNumber": 1}]}])
        result = baseline.analyze_format(p, 2, self.root, {"Foo.cs"})
        self.assertEqual(result["affected_files"], 1)
        self.assertEqual(result["files"], ["Foo.cs"])
        with self.assertRaises(ValueError):
            baseline.analyze_format(p, 0)
        with self.assertRaises(ValueError):
            baseline.analyze_format(p, 2, self.root, {"Bar.cs"})

    def test_clean_format_report(self):
        p = self.json("report.json", [])
        self.assertEqual(baseline.analyze_format(p, 0)["reported_changes"], 0)
        with self.assertRaises(ValueError):
            baseline.analyze_format(p, 2)

    def test_complexity_statistics(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n"
                     "4,1,A.cs,First,1,4\n"
                     "11,3,A.cs,Second,6,16\n"
                     "45,20,B.cs,Third,1,45\n")
        result = baseline.analyze_complexity(p, {"A.cs", "B.cs"}, self.root)
        self.assertEqual(result["functions"], 3)
        self.assertEqual(result["ccn_p95_nearest_rank"], 20)
        self.assertEqual(result["ccn_median"], 3)
        self.assertEqual(result["highest_complexity"][0]["function"], "Third")

    def test_complexity_excludes_global_pseudofunctions(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n"
                     "6,1,A.cs,*global*,0,41\n"
                     "6,1,A.cs,*global*,0,41\n"
                     "10,8,A.cs,RealFunction,4,14\n")
        result = baseline.analyze_complexity(p, {"A.cs"}, self.root)
        self.assertEqual(result["functions"], 1)
        self.assertEqual(result["excluded_global_rows"], 2)
        self.assertEqual(result["ccn_mean"], 8)
        self.assertEqual(result["ccn_max"], 8)
        self.assertEqual(result["highest_complexity"][0]["function"], "RealFunction")

    def test_complexity_rejects_zero_start_of_real_function(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n"
                     "6,1,A.cs,RealFunction,0,41\n")
        with self.assertRaises(ValueError):
            baseline.analyze_complexity(p)

    def test_global_row_outside_selected_sources_is_error(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n"
                     "6,1,Outside.cs,*global*,0,41\n"
                     "6,1,A.cs,RealFunction,1,6\n")
        with self.assertRaises(ValueError):
            baseline.analyze_complexity(p, {"A.cs"}, self.root)

    def test_global_rows_only_are_not_function_measurements(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n"
                     "6,1,A.cs,*global*,0,41\n")
        with self.assertRaises(ValueError):
            baseline.analyze_complexity(p)

    def test_empty_complexity_is_error(self):
        p = self.root / "complexity.csv"
        p.write_text("NLOC,CCN,file,function,start,end\n")
        with self.assertRaises(ValueError):
            baseline.analyze_complexity(p)

    def test_fixture_does_not_copy_owner_policy_or_other_state(self):
        source = self.root / "source"
        source.mkdir()
        target = self.root / "fixture"
        allowed = {"baseline", "gate", "analyzers.targets", "jscpd.json"}
        for name in allowed | {"policy-baseline.json", "other-state.json"}:
            (source / name).write_text(name)
        (source / "__pycache__").mkdir()
        copy_fixture_tools(source, target)
        self.assertEqual({p.name for p in target.iterdir()}, allowed)
        self.assertEqual((source / "policy-baseline.json").read_text(), "policy-baseline.json")

    def test_fixture_git_ignores_owner_config(self):
        config = self.root / "owner.gitconfig"
        config.write_text("[commit]\n    gpgsign = true\n")
        with patch.dict(os.environ, {"GIT_CONFIG_GLOBAL": str(config),
                                     "GIT_CONFIG_COUNT": "1",
                                     "GIT_CONFIG_KEY_0": "commit.gpgsign",
                                     "GIT_CONFIG_VALUE_0": "true",
                                     "GIT_DIR": str(self.root / "wrong-repo")}):
            env = fixture_git_environment()
        self.assertNotIn("GIT_CONFIG_COUNT", env)
        self.assertNotIn("GIT_DIR", env)
        result = subprocess.run(["git", "config", "--global", "--get", "commit.gpgsign"],
                                cwd=self.root, env=env, capture_output=True, text=True)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)

    def test_missing_tool_and_missing_interpreter_are_distinct(self):
        with patch.object(baseline, "ENV", {"PATH": str(self.root), "METRICGATE_AGENT_VERIFY": "0"}):
            with self.assertRaisesRegex(ValueError, "executable not found on PATH"):
                baseline.resolve_tool("lizard")
            tool = self.root / "lizard"
            tool.write_text("#!/nonexistent-fixture-interpreter\n")
            tool.chmod(0o755)
            resolved = baseline.resolve_tool("lizard")
            self.assertEqual(resolved, str(tool))
            with self.assertRaisesRegex(ValueError, "Script interpreter: '/nonexistent-fixture-interpreter'"):
                baseline.version(resolved, "1.26.1")

    def test_clone_metrics(self):
        data = {"statistics": {"total": {"sources": 2, "lines": 100, "tokens": 400,
                  "clones": 1, "duplicatedLines": 10, "duplicatedTokens": 80,
                  "percentage": 10}}, "duplicates": [{}]}
        p = self.json("jscpd.json", data)
        self.assertEqual(baseline.analyze_duplicates(p)["percentage"], 10)
        data["statistics"]["total"]["sources"] = 0
        self.json("jscpd.json", data)
        with self.assertRaises(ValueError):
            baseline.analyze_duplicates(p)


class RunnerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name) / "repo"
        self.root.mkdir()
        target = self.root / "harness" / "maintainability"
        copy_fixture_tools(RUNNER.parent, target)
        self.runner = target / "baseline"
        for service in baseline.SERVICES:
            folder = self.root / service
            folder.mkdir(parents=True)
            name = Path(service).name
            (folder / f"{name}.csproj").write_text("<Project />")
            (folder / "Example.cs").write_text("class Example {}\n")
        (self.root / "MetricGate.slnx").write_text("<Solution>" + "".join(
            f'<Project Path="{s}/{Path(s).name}.csproj" />' for s in baseline.SERVICES)
            + "</Solution>")
        (self.root / ".gitignore").write_text("harness/results/\nobj/\n")
        git = shutil.which("git")
        self.assertIsNotNone(git, "The fixture requires Git")
        self.bin = Path(self.temp.name) / "bin"
        self.bin.mkdir()
        (self.bin / "git").symlink_to(Path(git).absolute())
        self.env = fixture_git_environment()
        # Expose only Git and the fixture tools to the baseline subprocess.
        self.env["PATH"] = str(self.bin)
        self.git("init", "-q", "--template=")
        self.git("config", "--local", "core.hooksPath", os.devnull)
        self.git("add", ".")
        self.git("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid",
                 "commit", "--no-gpg-sign", "-qm", "fixture")
        self.install_mock_tools()

    def git(self, *args):
        result = subprocess.run(["git", *args], cwd=self.root, env=self.env,
                                capture_output=True, text=True)
        if result.returncode:
            raise RuntimeError(f"Fixture git {args!r} exited with {result.returncode}:\n"
                               f"{result.stderr.strip()}\n{result.stdout.strip()}")

    def install_mock_tools(self):
        mock = self.bin / "fake"
        mock.write_text("#!" + sys.executable + "\n" + r'''
import json, os, sys
from pathlib import Path
tool = Path(sys.argv[0]).name
args = sys.argv[1:]
def write(path, data):
    path.write_text(json.dumps(data))
if args == ["--version"]:
    print({"dotnet":"11.0.101","lizard":"1.26.1","jscpd":"5.4.2"}[tool])
elif tool == "dotnet" and args[0] == "build":
    out = Path(next(x.split("=", 1)[1] for x in args
                    if x.startswith("-p:BaselineSarifDirectory=")))
    for p in Path("src").rglob("*.csproj"):
        warning = {"ruleId":"CA1000", "level":"warning", "message":{"text":"Existing warning"},
                   "locations":[{"physicalLocation":{"artifactLocation":{
                       "uri": str((p.parent / "Example.cs").resolve().as_uri())},
                       "region":{"startLine":1}}}]}
        warnings = [] if os.environ.get("REMOVE_FINDINGS") else [warning]
        if os.environ.get("NEW_WARNING"):
            warnings.append({**warning, "message":{"text":"New warning"}})
        write(out / (p.stem + ".sarif"), {"version":"2.1.0", "runs":[
            {"tool":{"driver":{"name":"Mock"}}, "results":warnings}]})
elif tool == "dotnet" and args[0] == "format":
    out = Path(args[args.index("--report") + 1])
    filename = args[args.index("--include") + 1]
    clean = bool(os.environ.get("CLEAN_FORMAT"))
    if not os.environ.get("OMIT_FORMAT_REPORT"):
        write(out / "format-report.json", [] if clean else
              [{"FilePath": str(Path(filename).resolve()), "FileChanges":[{"LineNumber":1}]}])
    if os.environ.get("MUTATE_SOURCE"):
        Path(filename).write_text("unexpected edit")
    sys.exit(0 if clean else 2)
elif tool == "lizard":
    print("NLOC,CCN,file,function,start,end")
    for p in args:
        if p.endswith(".cs"):
            ccn = 11 if os.environ.get("HIGH_COMPLEXITY") else 4
            print(f"10,{ccn},{p},Example,1,10")
elif tool == "jscpd":
    out = Path(args[args.index("--output") + 1])
    fingerprints = {} if os.environ.get("REMOVE_FINDINGS") else {"abcdef":1}
    if os.environ.get("NEW_CLONE"):
        fingerprints["abcdef"] = fingerprints.get("abcdef", 0) + 1
    if os.environ.get("REPLACE_CLONE"):
        fingerprints = {"other": 1}
    count = sum(fingerprints.values())
    write(out / "jscpd-report.json", {"statistics":{"total":{
        "sources":3,"lines":100,"tokens":1000,"clones":count,
        "duplicatedLines":10*count,"duplicatedTokens":100*count,"percentage":10*count}},
        "duplicates":[{}]*count})
    if not os.environ.get("MISSING_FINGERPRINT"):
        write(Path(args[args.index("--baseline") + 1]),
              {"version":1,"fingerprints":fingerprints})
else:
    sys.exit(99)
''')
        mock.chmod(0o755)
        for name in ("dotnet", "lizard", "jscpd"):
            shutil.copyfile(mock, self.bin / name)
            (self.bin / name).chmod(0o755)

    def run_baseline(self, **overrides):
        result = subprocess.run([sys.executable, str(self.runner)], cwd=self.root,
                                env=dict(self.env, **overrides), capture_output=True, text=True)
        reports = list((self.root / "harness" / "results").glob("*/baseline.json"))
        self.assertEqual(len(reports), 1, result.stdout + result.stderr)
        return result, json.loads(reports[0].read_text())

    def test_scope(self):
        for relative in ("src/Plans/Migrations/001.cs", "src/Plans/obj/Generated.cs",
                         "src/Plans/D.generated.cs", "src/BFF/Legacy.cs", "tests/X.cs",
                         "src/Plans/New.cs"):
            p = self.root / relative
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_text("class X{}")
        with patch.object(baseline, "ENV", self.env):
            self.assertEqual(baseline.source_files(self.root),
                             ["src/Enforcement/Example.cs", "src/Plans/Example.cs",
                              "src/Plans/New.cs", "src/Usage/Example.cs"])

    def test_findings_do_not_fail_baseline(self):
        result, report = self.run_baseline()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(report["status"], "COMPLETE")
        self.assertEqual([x["status"] for x in report["measurements"]], ["MEASURED"] * 4)
        self.assertTrue(report["source_files_unchanged"])

    def test_agent_tools_fall_back_to_owner_uv_installation(self):
        fake_home = Path(self.temp.name) / "owner-home"
        for name in ("lizard", "jscpd"):
            target = fake_home / ".local/share/uv/tools" / name / "bin" / name
            target.parent.mkdir(parents=True)
            shutil.move(str(self.bin / name), target)
        result, report = self.run_baseline(METRICGATE_AGENT_VERIFY="1", HOME=str(fake_home))
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(report["status"], "COMPLETE")
        for name, measurement_index in (("lizard", 2), ("jscpd", 3)):
            self.assertEqual(report["measurements"][measurement_index]["command"][0],
                             str(fake_home / ".local/share/uv/tools" / name / "bin" / name))

    def test_agent_rebuild_keeps_analyzers_with_single_node(self):
        result, report = self.run_baseline(METRICGATE_AGENT_VERIFY="1")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        command = report["measurements"][0]["command"]
        for flag in ("-t:Rebuild", "-p:RunAnalyzers=true", "-maxcpucount:1",
                     "-p:UseSharedCompilation=false", "--disable-build-servers"):
            self.assertIn(flag, command)
        self.assertEqual([x["status"] for x in report["measurements"]], ["MEASURED"] * 4)

    def test_owner_rebuild_preserves_normal_scheduling(self):
        result, report = self.run_baseline(METRICGATE_AGENT_VERIFY="0")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        command = report["measurements"][0]["command"]
        self.assertIn("-t:Rebuild", command)
        self.assertNotIn("-maxcpucount:1", command)

    def test_missing_report_fails_baseline(self):
        result, report = self.run_baseline(OMIT_FORMAT_REPORT="1")
        self.assertEqual(result.returncode, 1)
        self.assertEqual(report["status"], "INCOMPLETE")
        self.assertEqual(report["measurements"][1]["status"], "ERROR")
        self.assertEqual(report["measurements"][3]["status"], "MEASURED")

    def test_modified_source_fails_baseline(self):
        result, report = self.run_baseline(MUTATE_SOURCE="1")
        self.assertEqual(result.returncode, 1)
        self.assertFalse(report["source_files_unchanged"])


if __name__ == "__main__":
    unittest.main()
