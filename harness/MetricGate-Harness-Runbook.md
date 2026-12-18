# MetricGate – Harness Runbook

**As of:** 2026-12-18 · Commit [`ca275ff`](https://github.com/goldbarth/MetricGate/commit/ca275ff9de47854e053fccbcada7e8ef47140f4f)

## 1. Purpose and daily workflow

The harness enables continued development of MetricGate with Codex and Claude Code without requiring the developer to manage every build, analysis, and test individually.
Codex implements the task and fixes defects; Claude Code independently reviews the implementation and executes the agent verification.
The repository owner reviews the changes and starts full automated verification.

| Who | Responsibility |
|---|---|
| Owner | Select an issue and provide its contents to Codex |
| Codex — Implementer | Read context, implement the issue, write tests, run permitted checks, and resolve defects |
| Claude Code — Reviewer | Independently review the diff, verify acceptance criteria, run agent checks, and report findings without editing the implementation |
| Codex — Implementer | Resolve review findings and return the updated working tree to Claude Code for review |
| Owner | Review the diff, start full verification, and inspect the results |
| Owner | Commit the changes or create a PR after successful verification |

Both agents use the same working tree and work sequentially on each issue.
Do not run concurrent modifications or verification against a working tree that the other agent is changing.
No separate orchestration layer is required.

**Daily operation does not require additional runners, VMs, or changes to the harness.**

## 2. Start the coding agents

Execute all commands in this document from the MetricGate repository root.
The setup in Section 6 is only required on a new or unconfigured system.

### Claude Code – independent reviewer and verifier

In the regular owner terminal:

```bash
./harness/safety/launch-claude
```

Claude passed all eight agent checks in the most recently documented run.

### Codex – implementer

In the regular owner terminal:

```bash
codex --profile metricgate
```

Codex can implement changes, but the existing sandbox profile blocks VSTest IPC.
The agent must report this blocker and must not circumvent it by obtaining additional permissions.

### Safety preflight

Before starting work, have each agent execute exactly this command in its own session:

```bash
./harness/safety/probe
```

The probe checks, among other things, write boundaries, access to a synthetic canary, and whether the host Docker socket is reachable.
Also verify the effective CLI permissions and the protections provided by the built-in read and edit tools according to the [Safety README](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/safety/README.md#validate-before-coding).
Do not start implementation if the probe fails or the safety configuration is rejected.

An unchanged, previously validated profile does not require reinstallation or relaxed sandbox restrictions.

## 3. Assign an issue to Codex

A GitHub issue defines the objective, scope, and acceptance criteria.
Because the local sandbox does not permit general network access, include the full issue contents in the agent prompt rather than providing only its URL.

### Codex implementation prompt

```text
Implement the following MetricGate issue.

<ISSUE CONTENT INCLUDING ACCEPTANCE CRITERIA>

Follow AGENTS.md and the relevant repository documentation.
Keep the change within the issue scope and preserve unrelated changes.
Cover new or modified behaviour with tests.
After implementation run ./harness/verify --agent.
Inspect actual failures, fix implementation defects and rerun verification.
Never modify the harness, policy baseline, acceptance criteria or safety
configuration to obtain a passing result. Do not request elevated access.
If a protected file or a sandbox capability is required, report the blocker.

Return:
- Implemented changes.
- Acceptance criteria: satisfied, not satisfied, or not verified.
- Verification command and actual check results.
- Evidence path and any unresolved failures or omitted checks.

Do not commit, push or modify GitHub resources.
```

Codex is responsible for implementation, failure analysis, and fixes.
If Codex reports the known VSTest IPC blocker, retain that result and proceed to Claude Code for independent review and agent verification; do not treat the blocked Codex checks as passed.
The owner does not have to invoke individual unit tests, architecture tests, or analysis tools manually.

## 4. Review the results and complete the change

### Claude Code review and verification

After Codex finishes altering the working tree, hand the original issue, including its acceptance criteria, to Claude Code in a separate agent session.
Claude Code reviews the same working tree without applying fixes and performs the agent verification.

```text
Review the current MetricGate implementation against the following issue:

<ISSUE CONTENT INCLUDING ACCEPTANCE CRITERIA>

Follow AGENTS.md and the relevant repository documentation.
Inspect the current working-tree changes, including new files.
Review correctness, architecture, security and test coverage.
Check every acceptance criterion independently.
Run ./harness/verify --agent and inspect the actual results.

Report:
- Findings with severity, file locations, and a concise explanation.
- Acceptance criteria: satisfied, not satisfied, or not verified.
- Verification command, check results, evidence path, and omitted checks.
- Any unresolved blockers.

Do not modify the implementation, tests, harness, policy or configuration.
Only normal verification-generated build artifacts and evidence may be written.
Do not commit, push or modify GitHub resources.
```

If Claude Code identifies defects, pass its findings and relevant evidence back to Codex.
Codex fixes the implementation, and Claude Code reviews and verifies the updated working tree again.
Repeat until the review findings are resolved and the permitted checks pass, or report a concrete blocker to the owner.
After a successful review, proceed to owner verification.

### Inspect agent results

Both agents use:

```bash
./harness/verify --agent
```

| Result | Meaning | Action |
|---|---|---|
| `AGENT_ACCEPTED` | All eight registered agent checks passed | Proceed to owner verification after Claude Code completes the review and the owner reviews the diff |
| `AGENT_REJECTED` | At least one agent check failed or did not run | Have Codex fix defects; handle sandbox blockers separately |
| `INCOMPLETE` / interruption | No complete result | Repeat the run after resolving the cause |

The agent verification deliberately excludes the four Testcontainers integration checks.
`AGENT_ACCEPTED` is therefore not a full acceptance result.

### Owner verification

In the regular owner terminal, not the restricted agent session:

```bash
git status --short
git diff --stat
git diff
git diff --cached
```

Review new, untracked files as well.
Pay particular attention to modified build and test logic before running it on the host, as it can contain executable code.
Then start full verification:

```bash
./harness/verify
```

This single command executes all twelve registered checks, including the four Testcontainers integration checks.
The separate, isolated test runner does not currently exist; owner execution on the host is the current workflow for previously reviewed code and is not an isolation boundary.

| Result | Action |
|---|---|
| `ACCEPTED` / exit 0 | All registered checks passed; verify any additional issue-specific acceptance criteria |
| `REJECTED` / non-zero exit | Provide the relevant logs or failures to the agent, have it fix them, and repeat verification |
| Interruption / invalid evidence | Do not treat the change as fully verified |

A successful harness run does not replace the issue's acceptance criteria or the required PR verification in CI.
The change is ready for acceptance only after these requirements are also met.

## 5. Troubleshooting

### Where are the results?

At the end of each run, the runner prints the exact path to `report.json`.
The report contains the overall status, verification scope, and results of individual checks.

| Artifact | Location |
|---|---|
| Full run | `harness/results/<run-id>/report.json` |
| Agent run | Temporary `metricgate-agent-*` directory printed by the runner |
| Log per check | `<check-id>.log` in the corresponding run directory |
| .NET test evidence | `<check-id>.trx` in the corresponding run directory |
| Maintainability | Path to `gate.json` in the `maintainability-gates` log |

Example from the owner terminal to inspect a run report (replace the placeholder with the actual reported path):

```bash
report='/path/to/report.json'
python3 -m json.tool "$report"
```

If the owner run fails, provide the affected check, its actual error output, and relevant log or TRX contents to Codex; repeat Claude Code review and verification after the fix.
Agent reports are temporary; retain the diagnostics you need before leaving the session.
Do not include real credentials or unnecessary private source code in logs shared externally.

### Common causes

| Problem | Resolution |
|---|---|
| Codex: VSTest IPC blocked | Leave the sandbox unchanged; report the blocker and run full verification in the owner terminal; optionally use Claude for local agent verification |
| Missing NuGet packages / offline build fails | The owner reviews the project changes and runs `dotnet restore MetricGate.slnx` outside the sandbox; the agent retries |
| Docker/Testcontainers fails | The owner runs `docker info` in the regular terminal and inspects the integration test log; do not grant the agent access to the host Docker daemon |
| Maintainability gate fails | Inspect `gate.json` and the associated measurements; the agent fixes the code, not the policy |
| Missing tool or wrong version | The owner checks and restores the versioned setup requirements (Section 6) |
| Agent requires a protected file | Refer the specific change to the owner for review; do not extend permissions on demand |
| Safety probe fails | Stop agent work and inspect the effective safety configuration according to the Safety README |

## 6. One-time setup / recovery

This section is not part of every development cycle.
The documented initial environment is Arch Linux with .NET SDK `11.0.101`, Python 3.10+, Docker, Codex CLI `0.175.0`, and Claude Code `2.1.339`.
The CLI versions reflect the documented safety layer validation environment.

### 6.1 Owner: prerequisites

```bash
dotnet --version
python3 --version
docker info
```

The SDK and tool versions must match the versioned maintainability policy.
If required, install the two analysis tools as the owner from reviewed package sources:

```bash
uv tool install --python /usr/bin/python3 --no-managed-python 'lizard==1.26.1'
uv tool install 'jscpd==5.4.2'

dotnet restore MetricGate.slnx
```

For a Lizard path issue involving `ENOENT`, follow the documented recovery procedure in [Maintainability Setup](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/maintainability/README.md#setup).

### 6.2 Owner: install the Codex profile

Only install the dedicated profile if it does not exist; compare and review existing profiles before making changes.

```bash
profile="${CODEX_HOME:-$HOME/.codex}/metricgate.config.toml"
if [ ! -e "$profile" ]; then
  install -Dm600 harness/safety/metricgate.config.toml "$profile"
else
  printf 'Profile already exists: %s\n' "$profile"
fi
```

Inspect `/permissions`, `/status`, and `/mcp` in the Codex CLI.
Do not combine this profile with conflicting legacy sandbox configuration or unrestricted MCP servers.
If an account wrapper is used, verify the actual `CODEX_HOME`.

### 6.3 Owner: prepare Claude

On Arch Linux, if the native sandbox dependencies are missing:

```bash
sudo pacman -S --needed bubblewrap socat
```

With all Claude sessions closed, prepare any missing protected .NET configuration files in the regular terminal only if necessary:

```bash
./harness/safety/prepare_build_config.py --apply
./harness/safety/launch-claude --print-settings
```

The preparation does not overwrite existing files; the owner must review any conflicts.
Inspect `/sandbox` and `/permissions` in Claude and perform the safety preflight in Section 2.

### 6.4 Do not reinitialise the baseline

`harness/maintainability/policy-baseline.json` is already versioned.
Reinitialising it is not a routine setup procedure and must not be used to resolve failing gates.
Policy changes and ratchet pruning are separate owner decisions.

## References

- [AGENTS.md – development workflow](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/AGENTS.md)
- [Quality Policy](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/docs/QUALITY.md)
- [Harness AGENTS.md](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/AGENTS.md)
- [Safety README](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/safety/README.md)
- [Maintainability README](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/maintainability/README.md)
