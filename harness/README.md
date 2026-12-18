# MetricGate development harness

Use one coding agent per issue to implement, verify and fix defects.
Choose checks using the [quality policy](../docs/QUALITY.md#verification-scope).
The [runbook](MetricGate-Harness-Runbook.md) describes the daily workflow.

## Owner workflow

| Command | Purpose |
|---|---|
| `./harness/start <issue> [--agent codex] [--print]` | Fetch the issue, prepare branch and packages, launch the restricted agent with the [implementation prompt](prompts/implement.txt) |
| `./harness/finish` | List changes, review flags and evidence status; exit 0 when ready |
| `./harness/finish --ship -m <message>` | After confirmation: commit, push and open the PR |

Both scripts run in the normal owner terminal and share [workflow.py](workflow.py).
The [stop gate](safety/stop-gate) runs as a Stop hook in both agents: it sends the agent back once when .NET-relevant files changed and no passing report matches the working tree.

## .NET verification

| Command | Scope | Success status |
|---|---|---|
| `./harness/verify --list` | List the registered checks | |
| `./harness/verify --agent` | Offline checks permitted in the restricted session | `AGENT_ACCEPTED` |
| `./harness/verify` | Entire catalogue locally, to diagnose failures | `ACCEPTED` |
| `./harness/verify --check-evidence <report>` | Confirm that a passing report matches the current working tree | exit 0 |

The [check catalogue](checks.json) defines the registered checks and their prerequisites.
The [CI workflow](../.github/workflows/ci.yml) defines CI checks and their scope.
Agent mode uses previously restored dependencies and omits the Docker-backed suites listed in its report.
Test projects are xunit v3 applications on Microsoft.Testing.Platform.
The harness starts them with `dotnet run`, not `dotnet test`, because `dotnet test` talks to test hosts over sockets or pipes that the restricted sessions deny.
Full mode requires the SDK pinned by [global.json](../global.json), the pinned analysis tools and a Docker-compatible runtime for Testcontainers.

Agent evidence is stored under `.agent-results/` and full-run evidence under `harness/results/`.
Both are Git-ignored and each run gets a private directory with a `report.json`, logs and any generated TRX files.
Each results directory keeps the newest 30 run directories.
Inspect the printed path for diagnoses.
Each report records the Git `HEAD`, the dirty state and a digest of the working tree content (path, mode and blob ID of every tracked and non-ignored file).
A source change during the run rejects the result.
`--check-evidence` accepts a report only when it passed and its digest still matches.
Every check records its duration.
Missing prerequisites and invalid or missing test evidence prevent acceptance.
Harness self-tests run as a separate check and do not block the build; a failure still rejects the run.
The maintainability report includes new duplication fingerprints as advisory findings.
The report and task-specific verification together document which criteria have been met.

## Harness maintenance

Run self-tests with `python3 -m unittest discover -s harness/tests -v`.
See [safety](safety/README.md) for native sandbox validation and the [maintainability guide](maintainability/README.md) for pinned tools and policy maintenance.
Treat agent-generated reports as development evidence.
The trusted acceptance boundary is the CI Gate, which runs the harness self-tests and maintainability gates in addition to the test suites.
