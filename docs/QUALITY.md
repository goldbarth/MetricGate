# Quality Policy

This document defines the mandatory verification
requirements and completion criteria for MetricGate.

## Definition of Done

A change is complete only when:

- All task-specific acceptance criteria are satisfied.
- All applicable mandatory quality checks have passed.
- New or modified behaviour is covered by tests.
- Existing architectural invariants remain intact.
- Existing security guarantees remain intact.
- Relevant documentation reflects the implementation.
- Verification results are recorded and reproducible.

Implementation alone does not constitute completion.

## Verification Scope

Scope verification by affected components and their dependencies.
Keep every task-specific acceptance criterion.

| Change | Required verification |
|---|---|
| Documentation only | Check affected claims, links, examples and diagrams. |
| CI only | Validate workflow syntax and relevant job, filter and gate behaviour. |
| .NET application | Run the existing harness and applicable CI checks. |
| Rails only | Run the relevant Rails checks when available, including affected contracts. |
| Cross-component | Verify affected components and dependencies using the applicable methods above. |

Use the [check catalogue](../harness/checks.json) and [CI workflow](../.github/workflows/ci.yml) for currently implemented checks.
Run harness self-tests and validate the affected native settings when changing the harness or sandbox.

## Maintainability

Roslyn warnings above the baseline, Roslyn errors, formatting violations, and complexity violations are blocking.
New duplication fingerprints are advisory and reported against the existing baseline.
Missing or invalid maintainability evidence still blocks verification.

### Planned Checks

- Unused and obsolete code detection.
- Rails linting through RuboCop (#255).

Establish measurable baselines before introducing
mandatory complexity or coverage thresholds.

Do not introduce arbitrary quality thresholds without
establishing their relevance to maintainability.

## Architecture Fitness

### Planned Checks

- Rails dependency and persistence boundary checks.
- Rails controller authorization coverage (#257).

Changes to architectural invariants require an
accepted ADR and corresponding verification updates.

## Functional Behaviour

### Backend

- Run unit tests for affected domain and application logic.
- Run integration tests for affected infrastructure,
  service communication, and persistence behaviour.
- Preserve documented dependency-failure behaviour.
- Verify affected API and event contracts.

### Existing BFF

- Run BFF unit and integration tests when its behaviour,
  authentication, authorization, or contracts are affected.

### Rails (Planned)

- Run unit, request, component, and system tests.
- Validate API fixtures against committed OpenAPI
  specifications.
- Maintain authorization test parity with the existing
  BFF until cutover (#258).
- Run end-to-end integration tests against the actual
  Docker Compose stack (#273).

## Security

Security-sensitive changes require positive and
negative test cases.

Verify applicable guarantees:

- Tenant isolation.
- Role-based and resource-based authorization.
- Separation of user and service identities.
- Authentication and session lifecycle.
- Rejection of unauthorized backend operations.
- Absence of credentials in logs and rendered HTML.

### Planned Automated Security Checks

- Dependency vulnerability scanning.
- Secret scanning.
- Rails static security analysis using Brakeman (#255).
- Rails dependency auditing using Bundler-Audit (#255).

Security controls must not be bypassed to satisfy
functional acceptance criteria.

## Performance

Changes affecting the Enforcement hot path require
performance verification.

- Preserve the p95 latency target below 10 ms.
- Establish a baseline before modifying performance-
  critical code.
- Compare results under equivalent conditions.
- Record latency, throughput, and relevant allocations.

Evaluate benchmark results within their documented
measurement scope.

Microbenchmarks do not replace end-to-end performance
verification when changes affect the complete request path.

Reference: docs/benchmarks.md.

## Verification Status

Every check must report one of:

- PASS: executed successfully.
- FAIL: executed and returned a failure.
- NOT_RUN: applicable but not executed.
- NOT_APPLICABLE: outside the verification scope,
  with a documented reason.

A mandatory check in FAIL or NOT_RUN state blocks
task completion.

A check may be marked NOT_APPLICABLE only when
its exclusion is justified by the verification scope.

## Verification Evidence

Record the following for each applicable check:

- Check name.
- Executed command or verification method.
- Result and exit code, where applicable.
- Relevant output or artifact location.
- Explanation of failures or exclusions.

Verification claims must be supported by actual
execution results.

Do not infer a successful test result from code
inspection or previous unrelated executions.

## Quality Gate Integrity

Do not weaken verification to make failing checks pass.

Prohibited actions include:

- Removing or disabling relevant tests.
- Reducing assertion strength without justification.
- Changing expected results to accommodate incorrect
  behaviour.
- Suppressing lint or security findings without review.
- Excluding affected components from verification.
- Modifying acceptance criteria to conceal failures.

Changes to quality policies, security checks, and
acceptance criteria require explicit maintainer approval.

## Continuous Integration

The CI pipeline is the final automated verification
boundary.

- Run all checks applicable to the change.
- Aggregate verification results through the CI Gate.
- Fail the gate if a mandatory check fails, is cancelled,
  or is unexpectedly skipped.
- Treat failed scope detection as a gate failure.
- Publish test results and relevant diagnostic artifacts.

Local verification complements CI but does not replace it.

## Harness Integration

For .NET application changes, run `./harness/verify --agent` in the restricted session and diagnose failures from the generated evidence.
Full acceptance requires a passing CI Gate, which runs every registered check, including the integration tests, harness self-tests and maintainability gates.
`./harness/verify` runs the full catalogue locally to diagnose failures.
Agent results cover only the reported scope.
Each report records the verified source state.
`./harness/verify --check-evidence <report>` confirms that a passing report matches the current working tree.
Any required checks that remain unexecuted are `NOT_RUN` and block completion.
See the [harness README](../harness/README.md) for commands, scope and evidence.

## References

- ARCHITECTURE.md
- docs/PRINCIPLES.md
- docs/CONVENTIONS.md
- docs/failure-modes.md
- docs/benchmarks.md
- docs/plan-rails-frontend-en.md
- .github/workflows/ci.yml
