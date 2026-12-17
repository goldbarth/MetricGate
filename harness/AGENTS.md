# Harness ownership

The harness and the versioned maintainability policy are repository-owner-controlled
quality infrastructure, not ordinary implementation files.

- Run `./harness/verify` to validate changes; inspect the evidence on failure.
- Do not initialize, prune, expand, replace or delete
  `maintainability/policy-baseline.json` without explicit repository-owner direction.
- Do not edit the registered checks, analysis settings, thresholds, or gate
  implementation to make an implementation pass.
- Do not suppress new diagnostics or exclude new sources to bypass a gate.
- Escalate legitimate policy exceptions and required tool upgrades to the owner.

See `maintainability/README.md` for owner-only setup and maintenance.

## Agent execution scope

- In a restricted Codex or Claude session, run `./harness/verify --agent`.
- `AGENT_ACCEPTED` is partial evidence only; it is not full acceptance.
- Never grant or access the host Docker socket, request unsandboxed execution,
  disable restrictions, install dependencies, or run privileged commands to
  satisfy a check.
- Report missing capabilities and failed checks to the owner. The owner
  completes `./harness/verify` in a separately reviewed test environment.
- Do not modify the safety configuration or launchers. See `safety/README.md`.
