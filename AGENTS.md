# MetricGate — Agent Instructions

This file is the entry point for coding agents working
on MetricGate.

## Repository Navigation

| Document | Responsibility |
|---|---|
| `docs/PRINCIPLES.md` | Engineering principles |
| `ARCHITECTURE.md` | System boundaries and invariants |
| `docs/CONVENTIONS.md` | Implementation conventions |
| `docs/QUALITY.md` | Quality gates and completion criteria |
| `docs/adrs/` | Architecture Decision Records |
| `docs/failure-modes.md` | Dependency failure behaviour |
| `docs/observability.md` | Observability and tracing |
| `docs/benchmarks.md` | Performance baselines |
| `docs/plan-rails-frontend-en.md` | Rails migration specification |
| `docs/quality-roadmap.md` | Planned quality checks |

## Context Acquisition

Before implementing changes, read the engineering
principles and quality policy.

Load architecture, conventions, ADRs, specifications,
and issue descriptions relevant to the current task.

Use progressive disclosure rather than loading the
entire repository documentation into context.

Do not infer undocumented requirements or architectural
decisions. Resolve material ambiguities before proceeding.

## Execution Workflow

One coding agent owns each issue by default.
It implements, verifies, diagnoses failures and corrects defects in the same session.
Use a second agent only when an independent review would help with a complex, architectural or security-sensitive change.
Reviewers use the existing evidence and run additional checks only when needed.

### 1. Understand

- Identify the objective and acceptance criteria.
- Inspect the affected implementation.
- Identify applicable architectural constraints.
- Determine the verification scope.

### 2. Implement

- Make the smallest cohesive change that satisfies
  the requirements.
- Follow established architecture and conventions.
- Preserve existing behaviour outside the task scope.
- Do not introduce unrelated refactorings, features,
  dependencies, or architectural changes.

### 3. Verify

- Execute all applicable mandatory quality checks.
- Choose verification by affected components and dependencies, as defined in [docs/QUALITY.md](docs/QUALITY.md#verification-scope).
- Use the central harness for .NET application changes.
- Inspect the actual verification results.
- Correct failures and repeat the affected checks.

Follow docs/QUALITY.md.

### 4. Review

- Inspect the resulting diff.
- Verify every acceptance criterion against the change.
- Check for unintended modifications.
- Update affected documentation.
- Confirm that no architectural or security rules
  have been weakened.

### 5. Report

Provide a concise completion report containing:

- Implemented changes.
- Verification commands and results.
- Acceptance criteria status.
- Unresolved failures or limitations.

Do not claim completion while mandatory checks
or acceptance criteria remain unsatisfied.

## Operational Boundaries

- Preserve unrelated existing changes in the working tree.
- Do not perform destructive operations without approval.
- Do not access production systems or production credentials.
- Do not commit, push, merge, or modify GitHub resources
  unless explicitly requested.
- Do not weaken tests, quality gates, security controls,
  or acceptance criteria without explicit approval.
- Protected files (harness, agent instructions, `docs/QUALITY.md`, `docs/PRINCIPLES.md`) cannot be edited in the agent session.
  If a change makes one of them inaccurate, do not work around the protection.
  Report the affected passage and a proposed replacement under remaining owner actions.

## Continuous Harness Improvement

When recurring failures reveal missing guidance or
verification, identify the underlying cause and propose
an improvement to the relevant guide or sensor.

Changes to harness policies require maintainer approval.
