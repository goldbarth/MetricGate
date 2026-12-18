# MetricGate Harness Runbook

**Implementation reference:** [`2a8c7ba`](https://github.com/goldbarth/MetricGate/commit/2a8c7ba052388c9ac0ecf6d98bf46f9222c22ed3), 2026-12-18.

This is the operational guide for developing MetricGate with Codex or Claude Code.
One agent owns each issue by default; the owner reviews the result and performs the required acceptance steps.
The [quality policy](../docs/QUALITY.md#verification-scope), [check catalogue](checks.json), and [CI workflow](../.github/workflows/ci.yml) define the current verification requirements.

## 1. Daily workflow

1. Start **one** coding agent from the repository root.
2. Provide the full issue using the implementation prompt below.
3. Let the agent implement, verify, diagnose, and fix ordinary defects in the same session.
4. Review the result and perform only the remaining applicable owner or CI verification.
5. Commit or create the PR once the relevant acceptance requirements are met.

An independent review is optional, not part of every issue.
Do not repeat checks solely because a second agent is available.

### Start the agent

Choose one command in the normal terminal:

```bash
codex --profile metricgate
```

```bash
./harness/safety/launch-claude
```

After initial setup or a policy change, validate the chosen session with `./harness/safety/probe` and the permission checks described in [Safety: Validate the boundary](safety/README.md#validate-the-boundary).
The probe is not a mandatory per-issue rerun when the validated policy has not changed.

### Provide the issue

Copy the complete issue, including its acceptance criteria and dependencies, into the prompt.
The agent's shell cannot access GitHub directly; if needed, retrieve the issue from the regular owner terminal, replacing `241` with the actual issue number:

```bash
gh issue view 241 --repo goldbarth/MetricGate
```

### Implementation prompt (Codex or Claude Code)

```text
Implement the following MetricGate issue:

<ISSUE CONTENT INCLUDING ACCEPTANCE CRITERIA>

Follow AGENTS.md and the relevant repository documentation.
Keep changes within the issue scope and preserve unrelated changes.
Implement the requirements and cover new or modified behaviour
with appropriate tests.
Select the applicable verification under docs/QUALITY.md.
Run the applicable checks, inspect actual failures, fix confirmed
implementation defects autonomously, and repeat affected checks.
Review your own diff and every acceptance criterion.

Return:
- Implemented changes.
- Acceptance criterion status and supporting evidence.
- Verification commands, actual results and evidence paths.
- Remaining owner actions, CI checks or capability blockers.

Do not change protected policies or weaken verification to obtain
passing results. Do not commit, push or modify GitHub resources.
```

The agent owns the implementation and ordinary correction loop.
If a criterion specifically requires a commit, PR, or real CI execution, the agent reports it as pending owner action until that step actually occurs; it must not claim it has already passed.

## 2. Choose the applicable verification

| Change type | Agent verification | Owner / CI verification |
|---|---|---|
| Documentation only | Check affected claims, links, examples and diagrams. | Review the document and satisfy any issue-specific requirements. |
| CI only | Validate workflow syntax, affected filters, jobs and gate behaviour. | Execute the relevant CI runs required by the issue. |
| .NET application | `./harness/verify --agent`; inspect the evidence and fix defects. | Review the diff, run `./harness/verify` in the trusted test environment, and verify applicable CI. |
| Rails only | Run applicable Rails checks when available, including affected contracts. | Verify applicable CI and any remaining acceptance criteria. |
| Cross-component | Apply the methods for each affected component and its dependencies. | Complete any required full or CI verification. |
| Harness / sandbox maintenance | Relevant harness self-tests and affected native permission checks. | Owner review and validation of changed security boundaries. |

This table summarises the [authoritative verification scope](../docs/QUALITY.md#verification-scope).
Do not start a .NET harness run for an unrelated documentation-only or CI-only change.
If a change affects .NET application behaviour or build inputs in addition to CI or documentation, classify it by the affected components rather than by its label.
Task-specific acceptance criteria always apply.

### .NET verification commands

| Command | Use |
|---|---|
| `./harness/verify --list` | Inspect the live check catalogue. |
| `./harness/verify --agent` | Run the registered restricted, offline .NET checks from an agent session. |
| `./harness/verify` | Run the entire catalogue in the owner-reviewed environment with Testcontainers support. |

Agent mode excludes the Docker-backed suites listed in its report; it does not replace full .NET acceptance.
The owner does not have to run individual suites manually when the central command covers them.

## 3. Interpret results and resolve blockers

### Status and action

| Result | Meaning | Next action |
|---|---|---|
| `AGENT_ACCEPTED` | All checks in the agent scope passed. | Move to any remaining review, owner verification and CI required by the issue. |
| `AGENT_REJECTED` with a code defect | A check failed or could not run because of the change. | The same agent diagnoses the evidence, fixes the defect and repeats affected checks. |
| `AGENT_REJECTED` with a capability blocker | An applicable check could not complete because of the execution environment. | Record the exact blocked check and evidence; do not retry an unchanged restriction or alter code to work around it. Complete the missing check in the appropriate reviewed environment. |
| `ACCEPTED` | Every check in the full registered catalogue passed. | Complete any remaining issue-specific or CI acceptance steps. |
| `REJECTED` / interrupted run | Full verification did not succeed. | Diagnose the actual failure and resolve it before acceptance. |
| `NOT_RUN` | An applicable mandatory check was not executed. | Record the reason and complete the missing verification. |
| `NOT_APPLICABLE` | A check is outside the affected scope. | Record the justification; no unrelated check is required. |

No result proves an unrelated acceptance criterion.
A build or code inspection is not evidence that a required CI run or integration test has passed.

### Evidence locations

The runner prints the exact report location at the end of each run.

| Artifact | Location |
|---|---|
| Agent evidence | `.agent-results/<run-id>/report.json` |
| Full-run evidence | `harness/results/<run-id>/report.json` |
| Command output | `<check-id>.log` within the corresponding run directory |
| .NET test evidence | `<check-id>.trx` within the corresponding run directory, when generated |
| Maintainability diagnostics | `gate.json` and raw measurements at the path reported in `maintainability-gates.log` |

Both result directories are Git-ignored.
Use the actual printed path, not a guessed run identifier.
For example, to inspect the report in the normal terminal:

```bash
python3 -m json.tool '<printed-path-to-report.json>'
```

Read the first failed prerequisite, then its log and referenced artifacts.
If the build fails, subsequent `NOT_RUN` results do not independently establish a test defect.
Do not infer a warning or clone location when the actual diagnostics are available.

### Common problems

| Problem | Resolution |
|---|---|
| Codex reports a VSTest IPC denial | Record the blocked test; do not weaken the sandbox or retry the same restriction. Complete required .NET verification in the reviewed owner environment. |
| A normal project path is unexpectedly read-only | Inspect the effective installed policy and confirm that the session was restarted after a policy update. Do not request elevated access. |
| Missing NuGet packages / offline build fails | Owner reviews the dependency change and restores packages outside the sandbox with `dotnet restore MetricGate.slnx`; the same agent retries when prerequisites are ready. |
| Maintainability gate fails | Read the actual `gate.json` and raw measurements; fix confirmed code issues without changing thresholds, analyzer rules or the baseline. |
| Maintainability logs show `ADVISORY duplication` | Read `checks.duplication.new_fingerprints` in `gate.json`. The findings are advisory for agent verification, full verification and CI. |
| Tool version or policy-context mismatch | Compare the expected and actual tool versions and analysis settings; restore the pinned environment. |
| Docker/Testcontainers fails | Owner inspects `docker info` and the integration-test log in the trusted environment. Do not grant the agent the host Docker socket. |
| CI acceptance requires a real PR run | Report local evidence separately from CI evidence. The owner performs the required PR/CI steps; do not mark the criterion passed by inspection alone. |
| A protected policy change is genuinely required | Report the specific change and why it is necessary; obtain owner approval for the policy change. |
| Safety probe fails | Stop using the affected session until the effective profile and protected boundaries have been validated. |

## 4. Optional independent review

Use a second agent when independent review adds value: complex behaviour, architecture changes, security-sensitive changes, or a specific unresolved concern.
Keep one agent responsible for implementation; do not let two agents modify the same working tree concurrently.
Reuse the implementation agent's verification evidence rather than repeating every passed check.

### Review prompt

```text
Independently review the current MetricGate changes against:

<ISSUE CONTENT INCLUDING ACCEPTANCE CRITERIA>

Follow AGENTS.md and the relevant repository documentation.
Inspect the diff, including new files, and the existing verification evidence.
Check correctness, architecture, security and relevant test coverage.
Run additional verification only where the existing evidence is insufficient.

Report confirmed defects with severity, location and evidence.
Distinguish confirmed defects from suggestions and unresolved checks.
Report any acceptance criteria still pending owner or CI action.
Do not modify the implementation, tests, harness or policies.
Do not commit or push.
```

### Correction prompt (only if an independent review found defects)

Provide the review directly to the implementing agent; no intermediate prompt rewriting is necessary.

```text
Resolve the confirmed defects in the following review:

<REVIEW FINDINGS>

Keep the original issue scope and acceptance criteria.
Inspect the evidence before changing code.
Fix the confirmed defects autonomously and repeat the affected checks.
Do not weaken the tests, quality gates or safety policy.
Report the resolution and any remaining blockers.
Do not commit or push.
```

Repeat the additional review only when needed to establish that a material finding has been resolved.

## 5. Finish and accept the issue

In the normal owner terminal, inspect the current change, including untracked files that belong to the issue:

```bash
git status --short
git diff
git diff --cached
```

Review changes to build scripts, test logic, CI workflows and other executable configuration before a trusted execution or commit.
For .NET application work requiring full verification, run once against the final reviewed state:

```bash
./harness/verify
```

Run any additional verification required by the issue or affected components.
If the trusted run finds a defect, give the implementing agent the actual failure evidence and let it apply the correction.
Repeat affected verification after a correction; do not repeat it solely as a ritual.

Accept the change when its mandatory checks and acceptance criteria are satisfied, including any criteria that explicitly require evidence from CI or a committed artifact.
Commit and PR creation are owner actions unless expressly delegated.

## 6. One-time setup and profile updates

These instructions are for first-time setup, recovery, or intentional policy changes; they are not daily steps.
See the [Safety README](safety/README.md) for detailed permissions and native boundary checks, and the [maintainability setup](maintainability/README.md#setup) for tool requirements.

### Owner prerequisites

Use the SDK pinned in `global.json`.
The full .NET harness additionally requires Python, the pinned maintainability tools and a Docker-compatible runtime for Testcontainers.
For missing analysis tools, install the versions specified by the maintainability setup; for the implementation reference of this runbook these are:

```bash
uv tool install --python /usr/bin/python3 --no-managed-python 'lizard==1.26.1'
uv tool install 'jscpd==5.4.2'
dotnet restore MetricGate.slnx
```

Do not reinitialise the existing versioned maintainability baseline to solve setup errors or failing gates.

### Install or update the Codex profile

The repository profile is `harness/safety/metricgate.config.toml`; Codex reads its installed copy under the effective `CODEX_HOME`.
Updating the repository copy alone does not update an installed profile or an already running session.

Inspect an existing installed profile from the normal terminal (account wrappers may use a different effective `CODEX_HOME`):

```bash
profile="${CODEX_HOME:-$HOME/.codex}/metricgate.config.toml"
if [ -e "$profile" ]; then
  diff -u "$profile" harness/safety/metricgate.config.toml
else
  install -Dm600 harness/safety/metricgate.config.toml "$profile"
fi
```

For an existing profile, review the differences and update the MetricGate permission settings while retaining any unrelated local settings.
If the installed profile has no local customisations and the replacement has been reviewed, synchronise it with:

```bash
install -Dm600 harness/safety/metricgate.config.toml "$profile"
```

Close the previous session and launch `codex --profile metricgate` again.
Inspect `/permissions`, `/status` and `/mcp`; avoid conflicting legacy sandbox settings.

### Prepare or update Claude Code

On Arch Linux, install the native sandbox dependencies only if missing:

```bash
sudo pacman -S --needed bubblewrap socat
```

If the launcher reports missing root build configuration files, review its preflight output and prepare them as owner with Claude sessions closed:

```bash
./harness/safety/prepare_build_config.py --apply
```

The launcher uses the current repository policy each time it starts.
Inspect settings with `./harness/safety/launch-claude --print-settings`; check `/sandbox` and `/permissions` in the new session.

### Verify after setup or a security-policy change

In the chosen agent session:

```bash
./harness/safety/probe
```

Check the effective CLI permissions and representative file-tool operations as specified in [Validate the boundary](safety/README.md#validate-the-boundary).
For changes to the harness itself, run its relevant self-tests; the full self-test suite is available under:

```bash
python3 -m unittest discover -s harness/tests -v
```

Do not treat passing self-tests as proof that an untested native sandbox configuration is effective.

## References

- [Agent instructions](../AGENTS.md)
- [Quality policy](../docs/QUALITY.md)
- [Harness README](README.md)
- [Registered checks](checks.json)
- [Safety](safety/README.md)
- [Maintainability and baseline policy](maintainability/README.md)
- [CI workflow](../.github/workflows/ci.yml)
