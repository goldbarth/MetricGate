# MetricGate development harness

Use one coding agent per issue to implement, verify and fix defects.
Choose checks using the [quality policy](../docs/QUALITY.md#verification-scope).
Start either agent from the repository root using the [runbook](MetricGate-Harness-Runbook.md).

## .NET verification

| Command | Scope | Success status |
|---|---|---|
| `./harness/verify --list` | List the registered checks | |
| `./harness/verify --agent` | Offline checks permitted in the restricted session | `AGENT_ACCEPTED` |
| `./harness/verify` | Entire catalogue in the owner-reviewed environment | `ACCEPTED` |

The [check catalogue](checks.json) defines the registered checks and their prerequisites.
The [CI workflow](../.github/workflows/ci.yml) defines CI checks and their scope.
Agent mode uses previously restored dependencies and omits the Docker-backed suites listed in its report.
Full mode requires the SDK pinned by [global.json](../global.json), the pinned analysis tools and a Docker-compatible runtime for Testcontainers.

Agent evidence is stored under `.agent-results/` and full-run evidence under `harness/results/`.
Both are Git-ignored and each run gets a private directory with a `report.json`, logs and any generated TRX files.
Inspect the printed path for diagnoses.
Missing prerequisites and invalid or missing test evidence prevent acceptance.
The maintainability report includes new duplication fingerprints as advisory findings.
The report and task-specific verification together document which criteria have been met.

## Harness maintenance

Run self-tests with `python3 -m unittest discover -s harness/tests -v`.
See [safety](safety/README.md) for native sandbox validation and the [maintainability guide](maintainability/README.md) for pinned tools and policy maintenance.
Treat agent-generated reports as development evidence.
The trusted acceptance boundary includes the owner's reviewed full run where required and CI.
