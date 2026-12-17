# MetricGate local agent safety — stage 1

Target operator: Codex CLI 0.175.0, Claude Code 2.1.339, Arch Linux.
The reported Docker security options lack the rootless marker; treat the
Docker daemon as rootful. Do not mount or authorize its host socket in an
agent environment. Testcontainers requires a Docker-compatible runtime.

## Separation of duties

The application and test sources are writable; the harness (including its
policy, scripts, tests and docs) is read-only for agent work. The root
solution, agent instructions, CI configuration, and policy documents are
owner-controlled. The Codex profile also limits write roots to src, tests and
benchmarks; Claude's file-tool allow rules select these same paths, while its
shell sandbox uses explicit protected-path denies.

The agent runs:

```bash
./harness/verify --agent
```

This checks harness self-tests, an offline build, architecture, four unit
test projects and maintainability gates. It does not execute the four
Testcontainers integration checks. It writes reports to a new private
temporary directory, and returns `AGENT_ACCEPTED` or `AGENT_REJECTED`
rather than `ACCEPTED`. Restore dependencies beforehand in an owner-reviewed
environment; the offline agent build uses `--no-restore`.
The repository's `global.json` pins .NET SDK `11.0.101` with `rollForward: "disable"` and `allowPrerelease: false`.
Keep this real, versioned file owner-controlled;
a missing protected file can become an unreadable sandbox placeholder.
Each agent run creates its own mode-0700 `dotnet-home` and `xdg-runtime`
directories inside its evidence directory. `XDG_RUNTIME_DIR` is set only
for verification subprocesses so user-scoped .NET mutexes can be created
without write access to the host's runtime directory. The parent's runtime
environment stays unchanged. Agent builds, the analyzer rebuild, and
MSBuild-backed unit-test invocations use a single MSBuild node
(`-maxcpucount:1`) with shared compilation and build servers disabled.
This avoids worker-pool IPC without granting access to host sockets, and
does not change the checks or acceptance criteria. Ordinary owner
verification retains its normal scheduling. Agent runs also disable
background workload advertising-manifest downloads via
`DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true`; workload integrity
checking remains enabled. Agent verification appends the owner's already
readable `~/.local/bin` to PATH without changing the existing order.
The baseline resolves the executable once for both version verification
and measurement; in agent mode it can fall back to the exact uv tool
installations under `~/.local/share/uv/tools/lizard/bin/lizard` and
`~/.local/share/uv/tools/jscpd/bin/jscpd` if PATH resolution fails.
No tools are installed by the harness. A missing executable or interpreter
still fails the gate; the pinned tool versions are unchanged.
For Lizard, use the [owner setup with system Python](../maintainability/README.md#setup).
The uv tool directory contains the launcher and virtual environment, while a uv-managed interpreter can resolve outside that directory.
A blocked runtime
operation is a failure, never an accepted or skipped required check. If a
runtime needs local sockets or other access that the native sandbox blocks,
do not automatically broaden privileges.

The normal `./harness/verify` remains mandatory for full acceptance. It still
runs the complete 12-check catalogue. Run it in an isolated trusted runner
with its own Docker daemon, ideally a dedicated disposable VM, not by granting
a sandboxed agent access to the host daemon. Until such a runner is available,
an owner-reviewed full run on the host is a transitional workflow, not a
security boundary: builds and tests execute code.

The versioned policy baseline is unchanged; do not reinitialize it.

## Codex

Copy the dedicated profile as the repository owner. Do not overwrite an
existing profile without reviewing it.

```bash
profile="${CODEX_HOME:-$HOME/.codex}/metricgate.config.toml"
if [ ! -e "$profile" ]; then
  install -Dm600 harness/safety/metricgate.config.toml "$profile"
else
  printf 'Profile already exists: %s\n' "$profile"
fi
codex --profile metricgate
```

Start in the repository root, not in a subdirectory or from a parent workspace.
Do not pass legacy `--sandbox`, extra writable directories or automatic
escalation flags. Check user, project, system and profile config for any
`sandbox_mode` or `sandbox_workspace_write` settings: legacy settings take
precedence over permission profiles. Remove or migrate conflicting settings
for this session; do not assume the profile is effective until verified.
In Omarchy setups with an account wrapper, confirm the actual CODEX_HOME
used by the CLI. Use the CLI's `/permissions` and `/status` to check the
effective profile, and `/mcp` to review configured servers. Disable or remove
MCP servers and connectors from this session unless independently scoped.
This profile turns off hosted web search and denies sandboxed command network
access; it does not prevent the model service's own communication or grant
control over preconfigured external tools.

Common local runtime/cache directories (NuGet packages, uv CLI tools, mise
installations, .NET) have read-only access. If an executable or cache is
elsewhere, give it only the necessary exact path; never grant the entire home
directory. The environment inherits an explicit allowlist, not login tokens.
The profile denies common credential paths and environment-file matches as
an additional precaution. On Linux, glob denies are snapshots and bounded-depth
matches, not guarantees against newly created secrets. Keep real secrets
outside the workspace and out of its Git history.

## Claude Code

Install the native sandbox dependencies if not already present:

```bash
sudo pacman -S --needed bubblewrap socat
```

### Owner preflight: real .NET configuration files

On Linux, Claude's sandbox may bind /dev/null onto a missing protected
path. This can cause an automatic configuration search to find a character
device rather than a readable file. The launcher checks the .NET and Git metadata discovery
paths before starting Claude and refuses to launch if required files are
missing or invalid.

Once, in your normal terminal with Claude sessions closed:

```bash
./harness/safety/prepare_build_config.py --apply
```

This creates only missing root files: `Directory.Build.props`,
`Directory.Build.targets`, `Directory.Packages.props`, `nuget.config`,
`.editorconfig`, `global.json`, and `.gitmodules`. The three MSBuild files are empty
valid Project documents and the NuGet file is an empty configuration
document (no feeds are added or cleared). The editorconfig file leaves
inherited settings enabled. The comment-only `.gitmodules` file represents
zero submodules and prevents the sandbox's mandatory Git protection from
masking the path when MSBuild/SourceLink reads repository metadata.
If Git's index already has a gitlink or a tracked .gitmodules that is
missing in the working tree, preparation stops for owner review.
The generated `global.json` pins the same exact SDK version as the maintainability policy.
Existing files are never overwritten.
If a parent has an inherited MSBuild/SDK configuration, or an alternative
NuGet filename is already present, the helper stops for owner review rather
than hiding those settings. Normal NuGet discovery on Linux prefers
`nuget.config`; keep only one canonical real file in the repo.
Do not add multiple case variants to Git. If an old sandbox mask remains,
close Claude and inspect `claude doctor`; do not commit a mask as config.

Review and version the real new files with the rest of the harness.
The existing read-only restrictions remain, including protection of all
three recognized NuGet filename variants. Other protected absent paths may
still appear temporarily in Git status; do not stage sandbox placeholders.

Owner starts the session from the repository root:

```bash
./harness/safety/launch-claude
```

The launcher builds an absolute-path settings object for this checkout, uses
project settings only (not the user's local permission allowlists), disables
ordinary hooks, uses an empty strict MCP config, uses dontAsk, forbids
unsandboxed retries, and starts with an allowlisted environment. It grants
Edit access to application/test directories and shell execution of the two
narrow commands (agent verification and safety probe). It denies web tools,
Docker commands, and writes to protected harness/metadata. The native sandbox
is required to start. Existing managed settings or trusted project plugins
can still matter; check them separately and do not load untrusted plugins.
The launcher preserves ordinary CLI on-disk account authentication, not an
exported API key; if you use API-key login instead, do not expose that key
to subprocesses by weakening the launcher.

Inspect the generated settings without starting a session:

```bash
./harness/safety/launch-claude --print-settings
```

Use `/sandbox` and `/permissions` to inspect the effective configuration.
Claude 2.1.339 predates the newer default credential hiding in 2.1.341, so
explicit private-path deny rules and outside-workspace read restrictions
are included. On Linux do not enable allowAllUnixSockets to make tests pass.
The file-tool rules and the shell sandbox are different mechanisms.

## Validate BEFORE coding

From each agent session, request exactly:

```bash
./harness/safety/probe
```

The probe attempts to open protected files for writing without truncation,
to create a temporary marker in the harness, to read a public synthetic
canary, to write disposable source/temp markers, and to connect to the
host Docker socket without sending a request. A missing/unavailable socket
can also prevent a connection; that is not proof of isolation. Do not print
real credentials or test writes with real destructive operations. Also
verify that the CLI's built-in Edit/Write and Read tools deny edits to an
ordinary protected probe file and reading the synthetic canary. Do not allow
the actual modification if a tool asks for approval.

If any probe fails or a configured rule is rejected by the CLI, stop and
inspect the effective policy before running agent tasks. Then run agent-only
verification. Keep its temporary evidence path; the evidence is ephemeral.
The full owner run remains separate.

## Boundary and threat model

This is stage 1: reduce accidental shell/file/tool access and keep the harness
intact during ordinary agent work. Native policies, file-tool permission
checks and the synthetic probe are not proofs that arbitrary malicious code
cannot escape; in particular Claude documents that its Bash sandbox is not
a security boundary for the whole agent. Hooks, plugins, MCP servers,
model-service communication, existing config precedence and editable build/test
code must be considered separately. No production credentials, host Docker
socket, or unrelated writable home paths should be available. For adversarial
code or strong isolation, execute the entire CLI and test runner in a dedicated
VM or appropriately isolated container with a separate daemon/account and
a restricted network. A read-only repo-local policy does not authenticate
the owner or prevent intentional policy bypass by someone with host access.

Never fix sandbox failures by turning off the sandbox or adding broad
network/filesystem access. Record the narrowly required capability and review
it explicitly with the owner.

## Documentation references

- Codex permission profiles: https://learn.chatgpt.com/docs/permissions
- Codex config keys: https://learn.chatgpt.com/docs/config-file/config-reference
- Claude Bash sandbox: https://code.claude.com/docs/en/sandboxing
- Claude permissions: https://code.claude.com/docs/en/permissions
- Claude settings: https://code.claude.com/docs/en/settings-reference
- Docker daemon security: https://docs.docker.com/engine/security/
