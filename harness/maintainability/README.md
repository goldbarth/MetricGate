# Maintainability baseline

This additive layer measures existing quality before introducing thresholds.
The existing mandatory `./harness/verify` command and check catalogue
remain unchanged. Do not interpret a complete measurement as a pass
against the quality policy.

## Setup

.NET SDK `11.0.101` must be available to match the recorded maintainability policy.
Restore the MetricGate solution before running the baseline (the existing verify command restores and builds the solution).

Install the two pinned CLI tools as the owner, from reviewed package sources.
On the supported Linux host, select the system Python explicitly so the Lizard entry point can run in the agent sandbox.

```bash
uv tool install --python /usr/bin/python3 --no-managed-python 'lizard==1.26.1'
uv tool install 'jscpd==5.4.2'
```

An existing Lizard installation can still point to a uv-managed interpreter under `~/.local/share/uv/python`.
If that target is unavailable, the launcher fails with `ENOENT` even though the Lizard script itself is visible.
Recreate the tool environment outside the sandbox to update both its interpreter and installed dependencies.

```bash
uv tool install --force --python /usr/bin/python3 --no-managed-python 'lizard==1.26.1'
readlink -e ~/.local/share/uv/tools/lizard/bin/python
~/.local/share/uv/tools/lizard/bin/lizard --version
~/.local/share/uv/tools/jscpd/bin/jscpd --version
```

The resolved interpreter should be under `/usr/bin`.
The installed Linux jscpd entry point is a native binary and does not use its uv environment's Python symlink at runtime.

The baseline runner does not install tools or change source configuration.

From the repository root:

```bash
chmod +x harness/maintainability/baseline
./harness/maintainability/baseline
```

The runner writes a fresh `harness/results/maintainability-*/baseline.json`
with links by relative path to the raw analyzer SARIF reports, formatting
JSON, function metrics CSV, clone report and a native clone-fingerprint snapshot.
The snapshot in results is measurement evidence, not the committed policy.
The output also records tool
versions, Git commit, dirty state and source fingerprints. The results
directory is ignored by the existing harness configuration.

Exit 0 means every requested measurement was successfully collected.
Exit 1 means at least one measurement or source-integrity check failed.
Exit 2 means prerequisites are missing or invalid. Existing findings are
not failures. Incomplete evidence must not be used to set a baseline.

## Scope and measurement decisions

* Roslyn: rebuild the complete current .NET solution without restore.
  Run the `10.0-recommended` analyzer rules and enable build-time
  code-style analysis. A temporary MSBuild import writes a separate
  SARIF 2.1 log per C# project; regular builds are unchanged.
  The summary counts diagnostic occurrences, not unique defects.
* Whitespace, complexity and duplication: inspect the durable backend
  source in Plans, Enforcement and Usage, not the outgoing BFF or tests.
  Include tracked and non-ignored untracked C# sources, excluding build
  outputs, migration directories and common generated filename patterns.
  Format verification uses the repository's existing editorconfig settings
  or the SDK defaults if none are present; it never applies fixes.
* Lizard: record per-function cyclomatic complexity and NLOC. Report
  median, nearest-rank p95, max and the top 20 functions, with locations.
  Lizard's `*global*` pseudo-function rows are excluded from function metrics;
  their raw records are preserved in the CSV and counted in
  `excluded_global_rows`.
  The parser is heuristic; inspect flagged functions rather than assuming
  that high complexity always means poor design.
* jscpd: weak token matching with a minimum 5 lines and 50 tokens.
  These are detection settings, not acceptance thresholds. Keep the
  full clone report, including both locations and source fragments.
  Its denominator includes files/tokens accepted by jscpd's detection
  settings, not all code in the repository.

No new blocking thresholds, analyzer suppressions, formatting changes
or runtime/production access are introduced. A build may update ignored
build artifacts. Run only on trusted code: the .NET build executes the
project's build logic and analyzers. Reports can include snippets of
private source, so review before sharing externally.

## Maintainability checks

The catalogue runs these checks through a single `maintainability-gates` check in `./harness/verify`.
Verification collects fresh evidence and reads the committed policy.

| Check | Rule |
| --- | --- |
| Roslyn | No new warning occurrences by diagnostic identity; no errors. Notes are advisory. |
| Formatting | Zero affected files in the selected backend sources. |
| Complexity | CCN <= 10 for every measured regular function. |
| Duplication | Advisory. Report additional jscpd clone fingerprint occurrences against the existing baseline. |

The initial MetricGate measurement was 356 warnings, 18 notes, zero formatting
findings, CCN max 9, and 28 clones. These numbers are reference information,
not interchangeable budgets. Diagnostic identities include project, rule,
severity, location(s) relative to the repository where possible, and message.
Source line numbers are intentionally excluded: moving a line does not create
a new warning. Duplicate occurrences of the same identity are counted. A
warning replacement with precisely the same identity and count is not
distinguishable. External paths or different compiler message text can require
review. jscpd's own content fingerprint counts detect additional clone
occurrences even when the percentage decreases; location-only changes to
identical content need not create new fingerprints. Raw reports remain available
for investigating findings. The scope remains unchanged from the measurement
layer, including its limitations (Lizard's heuristic parsing, jscpd's detection
settings, and enabled analyzer rules).

### One-time, owner-only initialization

From the repository root, with the same source state and tools as the approved
baseline:

```bash
./harness/maintainability/gate init --owner-approved
```

This runs a fresh baseline measurement to obtain the native jscpd fingerprint
snapshot and records individual existing warning and clone allowances in
`harness/maintainability/policy-baseline.json`. Initialization refuses to
overwrite an existing policy and refuses to initialize when an absolute gate
fails. Review the initial counts against the previously approved baseline, and
commit the policy with the harness changes. If the measured source differs from
the previously approved state, review the new findings before committing.

Run the entire harness:

```bash
./harness/verify
```

Or run the maintainability gates independently:

```bash
./harness/maintainability/gate verify
```

A missing/invalid policy, missing raw evidence, measurement error, or change in
recorded tool versions or analysis settings fails closed. Tool upgrades require
an explicit owner-reviewed policy migration; there is no automated rebaseline.
Context mismatches list each differing field with its expected policy value and actual measurement value in stderr and `gate.json`.
The full gate report is saved under
`harness/results/maintainability-gate-*/gate.json`.
The registered check log contains the exact path, and raw evidence is in the `measurement/` subdirectory.
The duplication entry has status `ADVISORY` and records both the occurrence count and the fingerprint deltas.
For `verify`, exit 0 means the blocking gates passed, 1 means a blocking quality violation, and 2 means invalid configuration or incomplete evidence.
The parent verify command rejects any nonzero exit code.

### Ratchet: remove resolved debt

After code changes have passed the gates, the repository owner can remove
resolved allowances with:

```bash
./harness/maintainability/gate prune --owner-approved
```

Prune measures fresh evidence and only decreases the recorded occurrence counts.
It requires passing blocking gates and zero new clone occurrences before writing the policy.
Review and commit the diff.
Until an allowance is pruned, the fingerprinted occurrence remains part of the baseline.

Agents may execute verify, baseline measurement, and read the reports. Agents
must not initialize, prune, replace, expand or delete the committed policy,
alter the gate implementation, change analyzer/detection settings, or suppress
findings to obtain a passing result, unless the repository owner explicitly
requests a separate policy change. If a valid code change needs a policy
exception or analyzer migration, report it and await owner review.

The owner approval flag is a deliberate command-line confirmation, not an
authentication or sandbox boundary. Enforce ownership independently through
review, protected branches or a read-only harness in agent execution
environments. Local repository files alone cannot protect a gate from an agent
with unrestricted write access.
