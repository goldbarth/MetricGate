"""Contract tests for the owner-only build configuration preflight."""
import contextlib
import importlib.util
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SAFETY = Path(__file__).resolve().parent.parent / "safety"
spec = importlib.util.spec_from_file_location("prepare_build_config",
                                              SAFETY / "prepare_build_config.py")
config = importlib.util.module_from_spec(spec)
spec.loader.exec_module(config)


class BuildConfigTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.parent = Path(temp.name)
        self.root = self.parent / "repo"
        self.root.mkdir()

    def prepare(self, apply=False):
        with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            return config.prepare(self.root, apply=apply)

    def test_check_is_non_mutating_and_apply_preserves_existing_files(self):
        existing = self.root / "Directory.Build.props"
        original = b"<Project><PropertyGroup><Example>yes</Example></PropertyGroup></Project>\n"
        existing.write_bytes(original)
        self.assertEqual(self.prepare(), 1)
        self.assertEqual(list(self.root.iterdir()), [existing])
        self.assertEqual(self.prepare(apply=True), 0)
        self.assertEqual(existing.read_bytes(), original)
        self.assertEqual({p.name for p in self.root.iterdir()}, set(config.DEFAULTS))
        sdk = json.loads((self.root / "global.json").read_text())["sdk"]
        self.assertEqual(sdk, {"version": "11.0.101",
                               "rollForward": "disable",
                               "allowPrerelease": False})
        self.assertEqual(config.inspect(self.root), ([], []))
        self.assertEqual(self.prepare(apply=True), 0)
        self.assertEqual(existing.read_bytes(), original)

    def git(self, *args):
        env = {key: value for key, value in os.environ.items()
               if not key.startswith("GIT_")}
        env.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull)
        subprocess.run(["git", *args], cwd=self.root, env=env,
                       check=True, capture_output=True)

    def test_missing_gitmodules_created_as_valid_empty_git_config(self):
        self.git("init", "--template=", "-q")
        self.assertEqual(self.prepare(apply=True), 0)
        self.assertEqual(config.git_read(self.root, "config", "--file", ".gitmodules",
                                        "--no-includes", "--list"), b"")

    def test_existing_gitmodules_preserved(self):
        self.git("init", "--template=", "-q")
        gitmodules = self.root / ".gitmodules"
        original = b'[submodule "example"]\n path = example\n url = ../example.git\n'
        gitmodules.write_bytes(original)
        self.assertEqual(self.prepare(apply=True), 0)
        self.assertEqual(gitmodules.read_bytes(), original)

    def test_missing_gitmodules_with_gitlink_is_blocked(self):
        self.git("init", "--template=", "-q")
        self.git("update-index", "--add", "--cacheinfo",
                 "160000,1111111111111111111111111111111111111111,example")
        self.assertEqual(self.prepare(apply=True), 2)
        self.assertFalse((self.root / ".gitmodules").exists())

    def test_deleted_tracked_gitmodules_is_not_recreated(self):
        self.git("init", "--template=", "-q")
        path = self.root / ".gitmodules"
        path.write_text("# Tracked configuration\n")
        self.git("add", ".gitmodules")
        path.unlink()
        self.assertEqual(self.prepare(apply=True), 2)
        self.assertFalse(path.exists())

    def test_inherited_msbuild_settings_are_not_shadowed(self):
        parent_config = self.parent / "Directory.Build.targets"
        parent_config.write_text("<Project />\n")
        _, errors = config.inspect(self.root)
        self.assertTrue(any("inherited configuration" in error for error in errors))
        self.assertEqual(self.prepare(apply=True), 2)
        self.assertFalse(any(self.root.iterdir()))

    def test_existing_nuget_variant_is_not_shadowed_or_renamed(self):
        old = self.root / "NuGet.Config"
        old.write_text("<configuration />\n")
        self.assertEqual(self.prepare(apply=True), 2)
        self.assertTrue(old.is_file())
        self.assertFalse((self.root / "nuget.config").exists())

    def test_special_file_and_leftover_mask_are_rejected(self):
        (self.root / "Directory.Build.props").symlink_to("/dev/null")
        stale = self.root / "Directory.Build.targets"
        stale.touch()
        stale.chmod(0o444)
        _, errors = config.inspect(self.root)
        self.assertTrue(any("special file" in error for error in errors))
        self.assertTrue(any("placeholder" in error for error in errors))
        self.assertEqual(self.prepare(apply=True), 2)
        self.assertFalse((self.root / "Directory.Packages.props").exists())

    def test_launcher_refuses_incomplete_configuration_before_launch(self):
        safety = self.root / "harness/safety"
        safety.mkdir(parents=True)
        for name in ("launch-claude", "prepare_build_config.py"):
            shutil.copy2(SAFETY / name, safety)
        result = subprocess.run([sys.executable, str(safety / "launch-claude")],
                                capture_output=True, text=True, cwd=self.root)
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("MISSING   Directory.Build.props", result.stderr)
        self.assertIn("Claude launch refused", result.stderr)
        self.assertFalse((self.root / "Directory.Build.props").exists())


if __name__ == "__main__":
    unittest.main()
