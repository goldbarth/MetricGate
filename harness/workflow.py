"""Shared helpers for the owner workflow scripts and the agent stop gate."""
from __future__ import annotations

import fnmatch
import importlib.machinery
import os
import importlib.util
import json
import re
import subprocess
from pathlib import Path

HARNESS = Path(__file__).resolve().parent
ROOT = HARNESS.parent
EVIDENCE_DIRS = (".agent-results", "harness/results")

# Paths whose change requires .NET verification (docs/QUALITY.md, verification
# scope). The Angular client under src/Web is not part of the .NET build.
DOTNET_PATHS = ("src/*", "tests/*", "*.cs", "*.csproj", "*.slnx", "global.json",
                "Directory.Build.*", "Directory.Packages.props", "nuget.config",
                "NuGet.config", "NuGet.Config", ".editorconfig")
NON_DOTNET_PATHS = ("src/Web/*",)


def load_verify():
    loader = importlib.machinery.SourceFileLoader("metricgate_verify", str(HARNESS / "verify"))
    spec = importlib.util.spec_from_loader(loader.name, loader)
    module = importlib.util.module_from_spec(spec)
    loader.exec_module(module)
    return module


def git(root: Path, *args: str, check: bool = True) -> str:
    result = subprocess.run(["git", *args], cwd=root, check=check, capture_output=True,
                            text=True, env={**os.environ, "GIT_OPTIONAL_LOCKS": "0"})
    return result.stdout


def matches(path: str, patterns) -> bool:
    return any(fnmatch.fnmatch(path, pattern) for pattern in patterns)


def dotnet_relevant(path: str) -> bool:
    return matches(path, DOTNET_PATHS) and not matches(path, NON_DOTNET_PATHS)


def base_commit(root: Path) -> str:
    """Fork point of the current branch from main; HEAD when there is none."""
    for ref in ("main", "origin/main"):
        result = subprocess.run(["git", "merge-base", "HEAD", ref], cwd=root,
                                capture_output=True, text=True)
        if result.returncode == 0:
            return result.stdout.strip()
    return git(root, "rev-parse", "HEAD").strip()


def changed_paths(root: Path, base: str) -> dict[str, str]:
    """Path to status letter (A, M, D, ... or ? for untracked) since the base."""
    changes = {}
    fields = git(root, "diff", "--name-status", "--no-renames", "--no-ext-diff", "-z",
                 base).split("\0")
    for status, path in zip(fields[0::2], fields[1::2]):
        if path:
            changes[path] = status[:1]
    for path in git(root, "ls-files", "-z", "--others", "--exclude-standard").split("\0"):
        if path:
            changes[path] = "?"
    return changes


def reports(root: Path) -> list[Path]:
    found = [p for d in EVIDENCE_DIRS for p in (root / d).glob("*/report.json")]
    return sorted(found, key=lambda p: p.stat().st_mtime, reverse=True)


def find_evidence(root: Path, verify=None) -> tuple[dict | None, dict | None]:
    """Return (newest passing current report, newest report) as evidence states."""
    verify = verify or load_verify()
    newest = None
    for path in reports(root):
        try:
            state = verify.evidence_state(path, root)
        except (OSError, ValueError, subprocess.CalledProcessError, json.JSONDecodeError):
            continue
        newest = newest or state
        if state["passed"] and state["fresh"]:
            return state, newest
    return None, newest


def issue_from_branch(branch: str) -> int | None:
    match = re.match(r"issue-(\d+)-", branch)
    return int(match.group(1)) if match else None


# Review flags for the owner: paths and added or removed lines that deserve a
# deliberate look. Flags inform the review; they do not block.
PATH_FLAGS = (
    ("build configuration", ("*.csproj", "*.slnx", "Directory.Build.*", "Directory.Packages.props",
                             "global.json", "nuget.config", "NuGet.config", ".editorconfig")),
    ("CI or deployment", (".github/*", "azure-pipelines*.yml")),
    ("harness or policy", ("harness/*", "AGENTS.md", "CLAUDE.md", "ARCHITECTURE.md",
                           "docs/QUALITY.md", "docs/PRINCIPLES.md", "docs/adrs/*")),
    ("infrastructure", ("docker-compose*.yml", "infra/*")),
    ("API contract", ("contracts/*",)),
    ("database migration", ("*/Migrations/*",)),
    ("security-sensitive", ("*/Auth/*", "*Auth*.cs", "*Authoriz*", "*Security*", "*Jwt*",
                            "*ApiKey*", "*Tenant*Handler*")),
)
ADDED_FLAGS = (
    ("skipped test", re.compile(r"\bSkip\s*=")),
    ("warning suppression", re.compile(r"#pragma\s+warning\s+disable|SuppressMessage|<NoWarn>")),
    ("analyzer severity change", re.compile(r"dotnet_diagnostic\.|TreatWarningsAsErrors>\s*false")),
    ("anonymous access", re.compile(r"AllowAnonymous")),
    ("antiforgery disabled", re.compile(r"IgnoreAntiforgeryToken|DisableAntiforgery")),
    ("package reference", re.compile(r"<PackageReference\b")),
)
TEST_ATTRIBUTE = re.compile(r"\[(Fact|Theory)\b")


def diff_lines(root: Path, base: str, changes: dict[str, str]):
    """Yield (path, sign, text) for changed lines, untracked files included."""
    path = None
    # Explicit prefixes: user settings such as diff.mnemonicPrefix change them.
    for line in git(root, "diff", "--unified=0", "--no-color", "--no-renames", "--no-ext-diff",
                    "--src-prefix=a/", "--dst-prefix=b/", base).splitlines():
        if line.startswith("+++ "):
            path = line[6:] if line.startswith("+++ b/") else None
        elif line.startswith("--- "):
            continue
        elif path and line[:1] in "+-":
            yield path, line[:1], line[1:]
    for name, status in changes.items():
        file = root / name
        if status == "?" and file.is_file() and file.stat().st_size < 1_000_000:
            for text in file.read_text(encoding="utf-8", errors="replace").splitlines():
                yield name, "+", text


def review_flags(root: Path, base: str, changes: dict[str, str]) -> list[tuple[str, str]]:
    flags = []
    for label, patterns in PATH_FLAGS:
        hits = sorted(p for p in changes if matches(p, patterns))
        if hits:
            flags.append((label, ", ".join(hits[:6]) + (f" (+{len(hits) - 6})" if len(hits) > 6 else "")))
    deleted_tests = sorted(p for p, s in changes.items() if s == "D" and p.startswith("tests/"))
    if deleted_tests:
        flags.append(("deleted test file", ", ".join(deleted_tests)))
    hits: dict[str, set[str]] = {}
    tests_added = tests_removed = 0
    for path, sign, text in diff_lines(root, base, changes):
        if TEST_ATTRIBUTE.search(text):
            if sign == "+":
                tests_added += 1
            else:
                tests_removed += 1
        if sign == "+" and not path.startswith("harness/"):  # flagged as a path above
            for label, pattern in ADDED_FLAGS:
                if pattern.search(text):
                    hits.setdefault(label, set()).add(path)
    for label, _ in ADDED_FLAGS:
        if label in hits:
            flags.append((label, ", ".join(sorted(hits[label]))))
    if tests_removed > tests_added:
        flags.append(("fewer test methods", f"{tests_removed} removed, {tests_added} added"))
    return flags
