#!/usr/bin/env python3
"""Owner-only preparation of real files at protected .NET discovery paths."""
import json
import os
import stat
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MSBUILD_NAMES = ("Directory.Build.props", "Directory.Build.targets",
                 "Directory.Packages.props")
NUGET_ALTERNATIVES = ("NuGet.config", "NuGet.Config")
DEFAULTS = {
    **{name: "<Project />\n" for name in MSBUILD_NAMES},
    "nuget.config": '<?xml version="1.0" encoding="utf-8"?>\n<configuration />\n',
    ".editorconfig": "# No repository-wide overrides. Inherited settings remain enabled.\n",
    ".gitmodules": "# This repository has no Git submodules.\n",
    "global.json": json.dumps({"sdk": {"version": "11.0.101",
                                      "rollForward": "disable",
                                      "allowPrerelease": False}}, indent=2) + "\n",
}


def git_read(root, *args):
    """Read the actual checkout/index without inherited Git overrides."""
    env = {key: value for key, value in os.environ.items()
           if not key.startswith("GIT_")}
    env.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull,
               GIT_OPTIONAL_LOCKS="0", GIT_TERMINAL_PROMPT="0")
    result = subprocess.run(["git", *args], cwd=root, env=env,
                            capture_output=True)
    if result.returncode:
        # Do not echo Git config values, remote URLs, etc.
        raise ValueError(f"Git inspection failed (exit {result.returncode})")
    return result.stdout


def check_missing_gitmodules(root):
    # Non-repository disposable fixtures may exercise the config preparation.
    # In a real checkout, never invent a blank file for existing submodules or
    # a tracked .gitmodules file that was removed from the working tree.
    metadata = root / ".git"
    if not metadata.exists() and not metadata.is_symlink():
        return
    for entry in git_read(root, "ls-files", "--stage", "-z").split(b"\0"):
        if not entry:
            continue
        header, _, name = entry.partition(b"\t")
        if header.split()[0] == b"160000" or name == b".gitmodules":
            raise ValueError("the index contains submodules or a tracked .gitmodules; "
                             "restore or review the real file instead of creating an empty one")


def inspect(root):
    """Return missing real files and blocking issues without modifying anything."""
    missing, errors = [], []
    for name in DEFAULTS:
        path = root / name
        try:
            info = path.lstat()
        except FileNotFoundError:
            missing.append(name)
            if name == ".gitmodules":
                try:
                    check_missing_gitmodules(root)
                except (OSError, ValueError) as exc:
                    errors.append(f"{name}: {exc}")
            # Creating a nearest MSBuild/SDK file would hide a parent config.
            if name in (*MSBUILD_NAMES, "global.json"):
                for parent in root.parents:
                    candidate = parent / name
                    if candidate.exists() or candidate.is_symlink():
                        errors.append(f"{name}: inherited configuration exists at {candidate}; "
                                      "review and migrate it before adding a repository-level file.")
                        break
            continue
        except OSError as exc:
            errors.append(f"{name}: cannot inspect path: {exc}")
            continue
        if not stat.S_ISREG(info.st_mode):
            errors.append(f"{name}: expected a regular file, not a symlink or special file.")
            continue
        if info.st_size == 0 and not info.st_mode & 0o222:
            errors.append(f"{name}: empty read-only file; possible leftover sandbox placeholder.")
            continue
        try:
            if name in MSBUILD_NAMES or name == "nuget.config":
                expected = "configuration" if name == "nuget.config" else "Project"
                actual = ET.parse(path).getroot().tag.rsplit("}", 1)[-1]
                if actual != expected:
                    raise ValueError(f"expected XML root {expected}")
            elif name == "global.json":
                if not isinstance(json.loads(path.read_text(encoding="utf-8")).get("sdk"), dict):
                    raise ValueError("expected an SDK configuration object")
            elif name == ".gitmodules":
                git_read(root, "config", "--file", str(path), "--no-includes", "--list")
            else:
                path.read_text(encoding="utf-8-sig")
        except (OSError, UnicodeError, ET.ParseError, ValueError, AttributeError) as exc:
            # Do not echo configuration contents or parser data.
            errors.append(f"{name}: cannot load a valid configuration ({type(exc).__name__}).")
    # On Linux the lowercase spelling wins normal NuGet upward discovery.
    # Do not create a new lower-case file which would shadow existing settings.
    for name in NUGET_ALTERNATIVES:
        variant = root / name
        if variant.exists() or variant.is_symlink():
            errors.append(f"{name}: alternative NuGet file exists; review and consolidate "
                          "its settings as nuget.config before proceeding. No automatic rename.")
    return missing, errors


def print_issues(missing, errors):
    for name in missing:
        print(f"MISSING   {name}", file=sys.stderr)
    for issue in errors:
        print(f"BLOCKED   {issue}", file=sys.stderr)
    if errors:
        print("Resolve blocking issues outside Claude. If paths are leftover sandbox masks, "
              "close the session and use claude doctor. No files have been overwritten.",
              file=sys.stderr)


def prepare(root, apply=False):
    missing, errors = inspect(root)
    if errors:
        print_issues(missing, errors)
        return 2
    if missing and not apply:
        print_issues(missing, errors)
        print("Run ./harness/safety/prepare_build_config.py --apply as owner outside Claude.",
              file=sys.stderr)
        return 1
    for name in missing:
        try:
            # Exclusive create: do not overwrite even if a file appears after inspection.
            with (root / name).open("x", encoding="utf-8") as output:
                output.write(DEFAULTS[name])
        except OSError as exc:
            print(f"BLOCKED   {name}: {exc}", file=sys.stderr)
            return 2
        print(f"CREATED   {name}")
    print("Build configuration preflight: PASS")
    return 0


def main():
    if sys.argv[1:] not in ([], ["--check"], ["--apply"]):
        print("Usage: ./harness/safety/prepare_build_config.py [--check | --apply]",
              file=sys.stderr)
        return 2
    return prepare(ROOT, apply=sys.argv[1:] == ["--apply"])


if __name__ == "__main__":
    sys.exit(main())
