# Quality Roadmap

This document lists quality checks that are planned but not yet implemented.
It is an index into the GitHub issues, which hold the requirements and acceptance criteria.
The binding rules live in [QUALITY.md](QUALITY.md); implemented checks are defined by the [check catalogue](../harness/checks.json) and the [CI workflow](../.github/workflows/ci.yml).

## Maintenance

Remove a row in the change that implements the check.
Every planned check has an issue; create the issue before adding the row.
Agents may update this file; it carries no policy.

## Maintainability

| Check | Issue |
|---|---|
| Unused and obsolete code detection | #289 |
| Rails linting through RuboCop | #255 |

## Architecture Fitness

| Check | Issue |
|---|---|
| Rails dependency and persistence boundary checks | #290 |
| Rails controller authorization coverage (`verify_authorized`, route enumeration) | #257 |

## Functional Behaviour (Rails)

| Check | Issue |
|---|---|
| Unit, request, component and system tests in CI | #255 |
| Client fixtures validated against committed OpenAPI specs | #254, feature issues #265 to #272, #275 |
| Authorization test parity with the existing BFF until cutover | #258 |
| End-to-end tests against the Docker Compose stack | #273 |

## Security

| Check | Issue |
|---|---|
| Dependency vulnerability scanning (.NET) | #291 |
| Secret scanning | #292 |
| Rails static security analysis through Brakeman | #255 |
| Rails dependency auditing through Bundler-Audit | #255 |
