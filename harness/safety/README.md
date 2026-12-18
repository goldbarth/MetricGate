# MetricGate local agent safety

The native profiles allow routine edits across the checkout, including application and test code, contracts, infrastructure, CI workflows, documentation and root build configuration.
The harness, engineering and quality policy, agent instructions, security settings and Git metadata are protected from agent writes.
Both profiles restrict shell network access and deny access to declared credential paths and the host Docker socket.
Keep real secrets outside the checkout and its Git history.
Linux filesystem glob coverage is bounded in Codex and Claude's shell denies for nested secret files are computed at launch.

## Codex

Install the repository [profile](metricgate.config.toml) once, under the CLI's effective `CODEX_HOME` (normally `~/.codex`).
For an existing profile, update the MetricGate permission settings and preserve local settings such as the model and project trust.
Account wrappers may choose a different profile directory.

```bash
profile="${CODEX_HOME:-$HOME/.codex}/metricgate.config.toml"
if [ ! -e "$profile" ]; then
  install -Dm600 harness/safety/metricgate.config.toml "$profile"
fi
codex --profile metricgate
```

Start at the repository root.
Legacy `sandbox_mode`, `sandbox_workspace_write` and `--sandbox` can override named permissions.
Check the effective profile with `/permissions` and `/status`.
Review `/mcp` and active plugins, since these tools have their own permissions.
Disable tools that lack their own reviewed scope.
The profile disables hosted web search and approval escalation and allowlists development environment variables. [Codex permission profiles](https://learn.chatgpt.com/docs/permissions)

## Claude Code

The launcher requires the native Linux sandbox dependencies Bubblewrap and Socat.
It uses project settings and generated permission rules, disables ordinary hooks, supplies an empty strict MCP configuration, and allowlists inherited environment variables.
Routine Bash commands are automatically allowed inside the sandbox, subject to explicit denies.
The sandbox is required and unsandboxed retries are disabled.
Claude's built-in file tools use separate Edit and Read rules. [Claude Bash sandboxing reference](https://code.claude.com/docs/en/sandbox-reference)

```bash
./harness/safety/launch-claude
./harness/safety/launch-claude --print-settings
```

Use `/sandbox` and `/permissions` in the launched session to inspect effective settings.
Managed settings and project plugins also affect that session.
If preflight reports missing root build files, use `./harness/safety/prepare_build_config.py --apply` as owner after reviewing the reported paths.
The helper preserves existing files and prevents missing discovery files from being mistaken for sandbox placeholders.
If a leftover mask is detected, close Claude and inspect `claude doctor` before editing the path.

## Validate the boundary

Run `./harness/safety/probe` in the chosen agent session after installing or changing its policy.
It checks representative development paths, project config, protected writes, a synthetic secret, repository evidence and the host Docker socket.
Also check the CLI's built-in file tools for ordinary edits and evidence reads, denied access to the synthetic canary and denied edits to an existing protected file.
If either native policy reports a failure, resolve it before using the session for development.

A missing Docker socket can make the socket probe pass without demonstrating isolation.
Native checks cover ordinary development, and Claude's shell sandbox covers its shell tools. [Claude Bash sandboxing overview](https://code.claude.com/docs/en/sandboxing)

## Verification

Follow [verification scope](../../docs/QUALITY.md#verification-scope).
For .NET work, the agent runs `./harness/verify --agent` using previously restored dependencies and reads the evidence under `.agent-results/`.
This mode uses private .NET state and restricted scheduling to avoid relying on host build-server IPC.
The printed report identifies omitted checks and any runtime failures.
If sandbox restrictions block a check such as VSTest IPC, record the failure and keep the restrictions in place.

The owner runs full .NET verification in a reviewed test environment with Testcontainers support.
Builds and tests execute checkout code, so review the diff before a trusted full run.
Keep the Docker daemon outside the agent session.
See the [harness README](../README.md) for commands and report semantics.
