# MetricGate Harness Runbook

## Start one coding agent

From the repository root, start Codex with the [installed MetricGate profile](safety/README.md#codex).

```bash
codex --profile metricgate
```

To use Claude Code for the issue, start it with the restricted launcher.

```bash
./harness/safety/launch-claude
```

After setup or a policy change, run `./harness/safety/probe` inside the chosen agent session and inspect the effective permissions as described in [safety](safety/README.md#validate-the-boundary).
Give the agent the issue, its acceptance criteria and relevant project context.

## Work the issue

The same agent implements, verifies, diagnoses and corrects defects.
Select checks using [verification scope](../docs/QUALITY.md#verification-scope) and record actual results.
For .NET application changes, run `./harness/verify --agent` from the repository root.
Use the printed `.agent-results/` path to read `report.json`, check logs and any TRX or maintainability diagnostics.
Fix ordinary defects directly and rerun the affected verification.
A separate reviewer is optional for complex, architectural or security-sensitive changes and can use existing evidence.

## Finish verification

Check the diff, the issue’s acceptance criteria and the applicable CI results.
For .NET application changes, the owner reviews the diff and runs `./harness/verify` in the trusted test environment with Testcontainers support.
The full run writes to `harness/results/`.
The agent can use locally available diagnostics to resolve failures in the same issue.
Checks blocked by missing tools, permissions or runtime capabilities remain unresolved and must be reported with their evidence.

## Setup and troubleshooting

- See [safety](safety/README.md) for the Codex profile, Claude dependencies and the native boundary checks.
- Use the SDK pinned in [global.json](../global.json) and the [pinned analysis tools](maintainability/README.md#setup).
- Restore dependencies in the owner-reviewed environment before using the offline .NET checks.
- Read the first failed check in `report.json` for prerequisites that blocked downstream checks.
- Inspect gate details before attributing a policy-context mismatch to code changes.
- Keep the existing policy baseline when resolving tool or environment failures.
