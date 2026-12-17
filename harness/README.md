# MetricGate sensor layer — initial implementation

## Usage

Copy this directory into the MetricGate repository root as `harness/`.

Requires Python 3.10+ (standard library only), .NET SDK `11.0.101`, and Docker for Testcontainers integration tests.

From the repository root:

```bash
chmod +x harness/verify
./harness/verify --list
./harness/verify
```

The runner executes all registered sensors, not a path-filtered subset.
A failing build blocks tests so they cannot pass using stale binaries.
Each test suite must produce a fresh, valid TRX result with passing
executions. Skipped test counts remain visible in the report.

Evidence is stored in a unique, Git-ignored directory beneath
`harness/results/`: one log per executed check, TRX files for .NET
tests, and a machine-readable `report.json`. The exit code is zero only
if every registered check passes. A rejected or interrupted run never
produces an accepted final report.

`checks.json` is the explicit check catalogue. Entries are mandatory,
and prerequisites must appear earlier in the catalogue. Test projects
are named explicitly; a missing expected project is a failure of
verification, not an accepted skip.

## Initial catalogue

- Harness self-tests.
- .NET Release solution build.
- NetArchTest architecture checks.
- Unit and integration suites for Plans, Enforcement and Usage.
- Existing BFF unit and integration suites until the planned cutover.

Remove BFF catalogue entries alongside the other BFF removal work in
issue #274.

The first version does not yet include C# linting, standalone security
scanning, OpenAPI drift, Rails checks, Compose application E2E, or
performance benchmarks. These are separate future catalogue entries
after their prerequisites and baselines are available. An ACCEPTED
report describes the registered sensors only, not the entire future
quality policy or task-specific acceptance criteria.

## Runner self-tests

```bash
python3 -m unittest discover -s harness/tests -v
```

## Trust boundary

The runner records observed execution results. It does not sandbox agents,
authenticate the evidence, or mechanically protect the catalogue, tests,
or policy files from modifications. Run trusted checks in an isolated
environment and restrict changes to verification controls through review
and CI permissions. No secrets or production configuration are required.
