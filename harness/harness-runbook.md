# MetricGate Harness Runbook

This is the operational guide for developing MetricGate with Codex or Claude Code.
One agent owns each issue; the owner reviews the result and ships it, and the CI Gate provides full acceptance.
The [quality policy](../docs/QUALITY.md#verification-scope) defines which verification applies to a change; the [harness README](README.md) lists the commands and report semantics.

## 1. Daily workflow

| Step | Who | Command |
|---|---|---|
| Start | Owner | `./harness/start <issue> [--agent codex]` |
| Implement, verify, fix | Agent | `./harness/verify --agent` inside the session |
| Review | Owner | `./harness/finish`, then `git diff` |
| Ship | Owner | `./harness/finish --ship -m "<commit message>"` |
| Accept | CI | CI Gate on the PR |

An independent review is optional, not part of every issue (see [section 4](#4-optional-independent-review)).

### Start

```bash
./harness/start 241                 # Claude Code
./harness/start 241 --agent codex   # Codex
./harness/start 241 --print         # show the prompt only
```

`start` runs in the normal owner terminal, outside the sandbox.
It reads the issue with `gh`, requires a clean working tree, creates or reuses the branch `issue-<number>-<slug>` from `origin/main`, restores NuGet packages for the offline agent and launches the restricted session with the [implementation prompt](prompts/implement.txt).
For Codex it refuses to start when the installed profile differs from the repository profile (see [section 5](#install-or-update-the-codex-profile)).
If a criterion requires a commit, PR or real CI run, the agent reports it as pending owner action.

### Agent session

The agent implements the issue, runs the verification that the quality policy requires and fixes ordinary defects in the same session.
A stop gate checks the agent's first attempt to finish: when .NET-relevant files changed and no passing report matches the working tree, it sends the agent back to run `./harness/verify --agent`.
A second attempt is allowed, so a genuine sandbox blocker is reported instead of looping.

### Review and ship

```bash
./harness/finish
git diff "$(git merge-base HEAD main)"
./harness/finish --ship -m "feat(plans): <summary> (#241)"
```

`finish` lists the changed files, review flags and the evidence status, and exits 0 only when the change is ready.
A change with .NET-relevant files is ready only with a passing report that matches the current working tree; documentation-only changes need no report.
Review f./harness/finish --ship -m "lags point at changes that deserve a deliberate look: build configuration, CI, harness and policy files, infrastructure, contracts, migrations, security-sensitive paths, deleted or fewer tests, skipped tests, warning suppressions, analyzer severity changes, anonymous access, antiforgery changes and package references.
Flags do not block; read the diff for every flagged area.

`--ship` asks for confirmation, then commits all listed files, pushes the branch and opens a PR that links the issue and lists the flags.
The CI Gate on the PR runs the full catalogue, including the integration tests, harness self-tests and maintainability gates.
If CI finds a defect, give the implementing agent the actual failure evidence and let it apply the correction, then run `finish` again.
Run `./harness/verify` locally only to diagnose a failure with Testcontainers support.

## 2. Interpret results and resolve blockers

### Status and action

| Result | Meaning | Next action |
|---|---|---|
| `AGENT_ACCEPTED` | All checks in the agent scope passed for the recorded working tree. | Review and ship; CI completes full acceptance. |
| `AGENT_REJECTED` with a code defect | A check failed or could not run because of the change. | The same agent diagnoses the evidence, fixes the defect and repeats affected checks. |
| `AGENT_REJECTED` with a capability blocker | An applicable check could not complete because of the execution environment. | Record the exact blocked check and evidence; do not retry an unchanged restriction or alter code to work around it. |
| `ACCEPTED` | Every check in the full registered catalogue passed. | Complete any remaining issue-specific or CI acceptance steps. |
| `REJECTED` / interrupted run | Full verification did not succeed. | Diagnose the actual failure and resolve it before acceptance. |
| `NOT_RUN` | An applicable mandatory check was not executed. | Record the reason and complete the missing verification. |
| `NOT_APPLICABLE` | A check is outside the affected scope. | Record the justification; no unrelated check is required. |

No result proves an unrelated acceptance criterion.
A build or code inspection is not evidence that a required CI run or integration test has passed.

### Evidence locations

| Artifact | Location |
|---|---|
| Agent evidence | `.agent-results/<run-id>/report.json` |
| Full-run evidence | `harness/results/<run-id>/report.json` |
| Command output | `<check-id>.log` within the run directory |
| .NET test evidence | `<check-id>.trx` within the run directory |
| Maintainability diagnostics | `gate.json` and raw measurements at the path reported in `maintainability-gates.log` |

Both result directories are Git-ignored and keep the newest 30 run directories.
Use the printed path, not a guessed run identifier.
Read the first failed check, then its log and referenced artifacts.

### Common problems

| Problem | Resolution |
|---|---|
| `finish` reports the evidence as `STALE` | The working tree changed after the run. Let the agent rerun `./harness/verify --agent` on the final state. |
| `dotnet test` fails with a socket or pipe permission error in an agent session | Use `./harness/verify --agent`, which runs the test applications directly. Do not weaken the sandbox. |
| `Source changed during verification` | A file changed while the checks ran, for example a tracked file regenerated by the build. Commit the intended regenerated file or fix its generation, then rerun. |
| `start` refuses because of the Codex profile | Update the installed profile (see [section 5](#install-or-update-the-codex-profile)). |
| A normal project path is unexpectedly read-only | Inspect the effective installed policy and confirm that the session was restarted after a policy update. Do not request elevated access. |
| Missing NuGet packages / offline build fails | Owner reviews the dependency change and restores packages outside the sandbox with `dotnet restore MetricGate.slnx`; the same agent retries. |
| Maintainability gate fails | Read the actual `gate.json` and raw measurements; fix confirmed code issues without changing thresholds, analyzer rules or the baseline. |
| Maintainability logs show `ADVISORY duplication` | Read `checks.duplication.new_fingerprints` in `gate.json`. The findings are advisory everywhere. |
| Tool version or policy-context mismatch | Compare the expected and actual tool versions and analysis settings; restore the pinned environment. |
| Docker/Testcontainers fails locally | Inspect `docker info` and the integration-test log. Do not grant the agent the host Docker socket. |
| A protected policy change is genuinely required | Report the specific change and why it is necessary; obtain owner approval for the policy change. |
| Safety probe fails | Stop using the affected session until the effective profile and protected boundaries have been validated. |

## 3. Choose the applicable verification

The [verification scope](../docs/QUALITY.md#verification-scope) in the quality policy is authoritative.
Classify a change by the affected components, not by its label: a change to .NET behaviour or build inputs needs .NET verification even when it also touches CI or documentation.
The stop gate and `finish` treat `src/` (except `src/Web/`), `tests/`, C# and project files, `global.json`, `Directory.*`, NuGet configuration and `.editorconfig` as .NET-relevant.
Task-specific acceptance criteria always apply.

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

`./harness/start <issue> --print` prints the implementation prompt, including the issue content.

### Correction prompt (only if an independent review found defects)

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

## 5. One-time setup and profile updates

These instructions are for first-time setup, recovery, or intentional policy changes; they are not daily steps.
See the [Safety README](safety/README.md) for permissions and boundary checks, and the [maintainability setup](maintainability/README.md#setup) for tool requirements.

### Owner prerequisites

Use the SDK pinned in `global.json`, Python 3.11 or later and the GitHub CLI (`gh`) for `start` and `finish`.
A local full run additionally requires the pinned maintainability tools and a Docker-compatible runtime for Testcontainers:

```bash
uv tool install --python /usr/bin/python3 --no-managed-python 'lizard==1.26.1'
uv tool install 'jscpd==5.4.2'
```

Do not reinitialise the existing versioned maintainability baseline to solve setup errors or failing gates.

### Install or update the Codex profile

The repository profile is `harness/safety/metricgate.config.toml`; Codex reads its installed copy under the effective `CODEX_HOME`.
Updating the repository copy alone does not update an installed profile or an already running session.

```bash
profile="${CODEX_HOME:-$HOME/.codex}/metricgate.config.toml"
if [ -e "$profile" ]; then
  diff -u "$profile" harness/safety/metricgate.config.toml
else
  install -Dm600 harness/safety/metricgate.config.toml "$profile"
fi
```

For an existing profile, review the differences and take over the repository's settings while retaining unrelated local settings such as the model and project trust.
`./harness/start --agent codex` compares every top-level key of the repository profile with the installed copy.
Close the previous session and start a new one.
Codex runs new or changed hooks only after review: open `/hooks` once and trust the MetricGate stop gate.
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
Inspect settings with `./harness/safety/launch-claude --print-settings`; check `/sandbox`, `/permissions` and `/hooks` in the new session.

### Verify after setup or a security-policy change

In the chosen agent session, run `./harness/safety/probe` and the checks in [Validate the boundary](safety/README.md#validate-the-boundary).
For changes to the harness itself, run the self-tests:

```bash
python3 -m unittest discover -s harness/tests -v
```

Do not treat passing self-tests as proof that an untested native sandbox configuration is effective.
