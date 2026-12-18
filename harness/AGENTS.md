# Harness ownership

The harness and the versioned maintainability policy are repository-owner-controlled
quality infrastructure, not ordinary implementation files.

- Follow [verification scope](../docs/QUALITY.md#verification-scope) and inspect the evidence on failure.
- Do not initialize, prune, expand, replace or delete
  `maintainability/policy-baseline.json` without explicit repository-owner direction.
- Do not edit the registered checks, analysis settings, thresholds, or gate
  implementation to make an implementation pass.
- Do not suppress new diagnostics or exclude new sources to bypass a gate.
- Escalate legitimate policy exceptions and required tool upgrades to the owner.

See `maintainability/README.md` for owner-only setup and maintenance.

## Agent execution scope

- For .NET application work in a restricted Codex or Claude session, run `./harness/verify --agent`.
- Read the report and diagnostics in `.agent-results/` and fix ordinary defects in the same session.
- `AGENT_ACCEPTED` is partial evidence only; it is not full acceptance.
- Run verification on the final state: the stop gate sends you back when .NET-relevant files
  changed and no passing report matches the working tree. If the sandbox blocks a check,
  report the blocked check and its evidence instead of retrying.
- Never grant or access the host Docker socket, request unsandboxed execution,
  disable restrictions, install dependencies, or run privileged commands to
  satisfy a check.
- Report checks blocked by the sandbox and any missing capabilities.
- Full .NET verification runs in CI after the owner has reviewed and pushed the change.
- Do not modify the safety configuration or launchers. See `safety/README.md`.
