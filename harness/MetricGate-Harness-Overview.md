# MetricGate – Agentic Engineering Harness

## 1. Objective

MetricGate uses a project-specific harness to enable continued development of the existing system with Codex and Claude Code.
The harness translates architectural rules, code quality requirements, tests, and safety boundaries into a traceable workflow.
Agents can implement tasks and fix defects autonomously while the developer retains control over changes and their final acceptance.

The harness is repository development infrastructure.

## 2. Architecture

Figures follow the Goldbarth Design System v2 dark-theme tokens: neutral ground and surfaces, teal project surfaces and connector lines, bright teal technical labels, IBM Plex Sans for content, and IBM Plex Mono for edge labels.
The illustrations use the 4px surface radius, 1px standard stroke, 2px accent stroke, and 16/24/48px spacing tokens.
Dashed outlines and explicit labels distinguish roles and outcomes without using amber or red/green status colours.

```mermaid
---
config:
  theme: base
  themeVariables:
    darkMode: true
    background: "#141718"
    mainBkg: "#1a1e1f"
    primaryColor: "#1a1e1f"
    primaryTextColor: "#f5f5f5"
    primaryBorderColor: "#46514e"
    secondaryColor: "#0e3c36"
    secondaryTextColor: "#f5f5f5"
    secondaryBorderColor: "#397d6e"
    tertiaryColor: "#141718"
    tertiaryTextColor: "#cecece"
    tertiaryBorderColor: "#46514e"
    textColor: "#f5f5f5"
    lineColor: "#397d6e"
    clusterBkg: "#141718"
    clusterBorder: "#46514e"
    edgeLabelBackground: "#141718"
    fontFamily: "IBM Plex Sans, system-ui, sans-serif"
    fontSize: "14px"
  flowchart:
    nodeSpacing: 24
    rankSpacing: 48
    padding: 16
    diagramPadding: 16
    curve: linear
  themeCSS: |
    .node rect, .cluster rect { rx: 4px; ry: 4px; }
    .nodeLabel { font-weight: 400; }
    .edgeLabel { font-family: 'IBM Plex Mono', ui-monospace, monospace; font-size: 12px; font-weight: 400; color: #71e2ca; }
    .edgeLabel p { color: #71e2ca; }
    .edgeLabel text { fill: #71e2ca; }
---
flowchart TB
    ISSUE[Issue and acceptance criteria] --> AGENT[Coding agent<br/>Codex or Claude Code]
    GUIDE[Guide Layer<br/>AGENTS.md, architecture, principles, conventions] --> AGENT
    AGENT --> CHANGE[Implementation and tests]
    CHANGE --> VERIFY[Checks for the affected scope]
    VERIFY --> TESTS[Project and CI checks]
    VERIFY --> QUALITY[.NET harness and quality gates]
    BASE[Versioned maintainability policy] --> QUALITY
    TESTS --> EVIDENCE[Verification evidence]
    QUALITY --> EVIDENCE
    EVIDENCE --> AGENT
    EVIDENCE --> OWNER[Repository owner<br/>Review and acceptance]
    SAFETY[Safety Layer<br/>Sandbox and protected files] -. restricts .-> AGENT
    SAFETY -. protects .-> BASE
    classDef control fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    classDef evidence fill:#0e3c36,stroke:#397d6e,stroke-width:2px,color:#f5f5f5;
    classDef actor fill:#1a1e1f,stroke:#397d6e,stroke-width:1px,color:#f5f5f5,stroke-dasharray:4 4;
    class GUIDE,VERIFY,QUALITY,BASE,SAFETY control
    class EVIDENCE evidence
    class AGENT,OWNER actor
    classDef default fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    linkStyle default stroke:#397d6e,stroke-width:1px;
```

| Component | Responsibility | Implementation |
|---|---|---|
| Guide Layer | Supplies the agent with project-specific context and rules | `AGENTS.md`, `ARCHITECTURE.md`, `docs/` |
| Sensor Layer | Executes registered checks and collects evidence | `harness/verify`, `harness/checks.json` |
| Maintainability Baseline | Measures the existing quality state and records measurement data | `harness/maintainability/baseline` |
| Quality Gates & Ratchet | Enforces Roslyn, formatting and complexity rules, reports duplication, and permits controlled removal of resolved allowances | `harness/maintainability/gate`, `policy-baseline.json` |
| Safety Layer | Restricts the permissions available to agents | `harness/safety/`, `harness/AGENTS.md` |
| Owner Workflow | Starts an agent per issue, sends it back without current evidence, and prepares review and PR | `harness/start`, `harness/safety/stop-gate`, `harness/finish` |

## 3. From issue to verified change

```mermaid
---
config:
  theme: base
  themeVariables:
    darkMode: true
    background: "#141718"
    mainBkg: "#1a1e1f"
    primaryColor: "#1a1e1f"
    primaryTextColor: "#f5f5f5"
    primaryBorderColor: "#46514e"
    secondaryColor: "#0e3c36"
    secondaryTextColor: "#f5f5f5"
    secondaryBorderColor: "#397d6e"
    tertiaryColor: "#141718"
    tertiaryTextColor: "#cecece"
    tertiaryBorderColor: "#46514e"
    textColor: "#f5f5f5"
    lineColor: "#397d6e"
    clusterBkg: "#141718"
    clusterBorder: "#46514e"
    edgeLabelBackground: "#141718"
    fontFamily: "IBM Plex Sans, system-ui, sans-serif"
    fontSize: "14px"
  flowchart:
    nodeSpacing: 24
    rankSpacing: 48
    padding: 16
    diagramPadding: 16
    curve: linear
  themeCSS: |
    .node rect, .cluster rect { rx: 4px; ry: 4px; }
    .nodeLabel { font-weight: 400; }
    .edgeLabel { font-family: 'IBM Plex Mono', ui-monospace, monospace; font-size: 12px; font-weight: 400; color: #71e2ca; }
    .edgeLabel p { color: #71e2ca; }
    .edgeLabel text { fill: #71e2ca; }
---
flowchart TD
    A[Owner: harness/start] --> B[One coding agent implements the change]
    B --> D[Agent runs checks for the affected scope]
    D -->|Fixable defect| B
    D --> G[Stop gate: current evidence?]
    G -->|missing or stale| D
    G -->|current or blocker reported| F[Agent reports evidence]
    F -. complex or sensitive change .-> R[Optional independent review]
    F --> H[Owner: harness/finish<br/>review flags and diff]
    R --> H
    H --> I[harness/finish --ship<br/>PR and CI Gate]
    I -->|Diagnostics available| B
    I -->|Criteria met| M[Accept change]
    classDef done fill:#0e3c36,stroke:#397d6e,stroke-width:2px,color:#f5f5f5;
    classDef owner fill:#1a1e1f,stroke:#397d6e,stroke-width:1px,color:#f5f5f5,stroke-dasharray:4 4;
    class M done
    class A,H,I,R owner
    classDef default fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    linkStyle default stroke:#397d6e,stroke-width:1px;
```

One agent handles the issue from implementation through diagnosis and correction.
The stop gate sends the agent back once when .NET-relevant files changed and no passing report matches the working tree.
Optional review uses existing evidence and focuses on the relevant design or security questions.

## 4. Verification

The [quality policy](../docs/QUALITY.md#verification-scope) determines which checks apply.
The [check catalogue](checks.json) defines the .NET harness checks and prerequisites.
See the [CI workflow](../.github/workflows/ci.yml) for CI scope and jobs.
The agent runs the offline subset for .NET application changes.
Full .NET acceptance requires the CI Gate, which runs the entire catalogue, including the Testcontainers-backed suites, harness self-tests and maintainability gates.

```mermaid
---
config:
  theme: base
  themeVariables:
    darkMode: true
    background: "#141718"
    mainBkg: "#1a1e1f"
    primaryColor: "#1a1e1f"
    primaryTextColor: "#f5f5f5"
    primaryBorderColor: "#46514e"
    secondaryColor: "#0e3c36"
    secondaryTextColor: "#f5f5f5"
    secondaryBorderColor: "#397d6e"
    tertiaryColor: "#141718"
    tertiaryTextColor: "#cecece"
    tertiaryBorderColor: "#46514e"
    textColor: "#f5f5f5"
    lineColor: "#397d6e"
    clusterBkg: "#141718"
    clusterBorder: "#46514e"
    edgeLabelBackground: "#141718"
    fontFamily: "IBM Plex Sans, system-ui, sans-serif"
    fontSize: "14px"
  flowchart:
    nodeSpacing: 24
    rankSpacing: 48
    padding: 16
    diagramPadding: 16
    curve: linear
  themeCSS: |
    .node rect, .cluster rect { rx: 4px; ry: 4px; }
    .nodeLabel { font-weight: 400; }
    .edgeLabel { font-family: 'IBM Plex Mono', ui-monospace, monospace; font-size: 12px; font-weight: 400; color: #71e2ca; }
    .edgeLabel p { color: #71e2ca; }
    .edgeLabel text { fill: #71e2ca; }
---
flowchart LR
    START[Harness self-tests] --> REPORT
    BUILD[.NET Release Build] --> LOCAL[Registered agent checks after build]
    BUILD --> I[Additional full-run checks]
    LOCAL --> REPORT[report.json]
    I --> REPORT
    classDef ownerOnly fill:#1a1e1f,stroke:#397d6e,stroke-width:2px,color:#f5f5f5,stroke-dasharray:4 4;
    classDef output fill:#0e3c36,stroke:#397d6e,stroke-width:2px,color:#f5f5f5;
    class I ownerOnly
    class REPORT output
    classDef default fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    linkStyle default stroke:#397d6e,stroke-width:1px;
```

A dashed teal outline identifies the additional full-run scope.
The runner processes catalogue entries sequentially.
Harness self-tests are a separate check; a failure rejects the run without blocking the build.
A failed build blocks downstream checks.
This prevents tests from passing on the basis of stale build artifacts.

### Evidence and fail-closed behaviour

- Each run uses a new directory under `.agent-results/` in agent mode or `harness/results/` in full mode.
- `report.json` contains the scope, overall status, verified source state, checks, commands, exit codes, durations, and artifact references.
- A source change during the run rejects the result; `./harness/verify --check-evidence <report>` matches a passing report against the current working tree.
- .NET test checks require fresh, valid TRX files recording actual, successful test executions.
- Missing or invalid evidence, failed checks, and interrupted runs cannot produce a successful acceptance result.
- Skipped tests remain visible in the TRX counters.

| Mode | Command | Success status |
|---|---|---|
| Agent | `./harness/verify --agent` | `AGENT_ACCEPTED` |
| Owner (diagnosis) | `./harness/verify` | `ACCEPTED` |
| CI | CI Gate | passing check |

## 5. Quality: baseline, gates, and ratchet

Maintainability measurements capture existing technical debt.
The versioned policy contains accepted occurrences of existing Roslyn warnings and duplication fingerprints, along with defined tools and analysis parameters.
Roslyn, formatting and complexity violations block verification.
New duplication fingerprints are advisory.

See the [maintainability guide](maintainability/README.md) for gates, thresholds and measurement scope.

```mermaid
---
config:
  theme: base
  themeVariables:
    darkMode: true
    background: "#141718"
    mainBkg: "#1a1e1f"
    primaryColor: "#1a1e1f"
    primaryTextColor: "#f5f5f5"
    primaryBorderColor: "#46514e"
    secondaryColor: "#0e3c36"
    secondaryTextColor: "#f5f5f5"
    secondaryBorderColor: "#397d6e"
    tertiaryColor: "#141718"
    tertiaryTextColor: "#cecece"
    tertiaryBorderColor: "#46514e"
    textColor: "#f5f5f5"
    lineColor: "#397d6e"
    clusterBkg: "#141718"
    clusterBorder: "#46514e"
    edgeLabelBackground: "#141718"
    fontFamily: "IBM Plex Sans, system-ui, sans-serif"
    fontSize: "14px"
  flowchart:
    nodeSpacing: 24
    rankSpacing: 48
    padding: 16
    diagramPadding: 16
    curve: linear
  themeCSS: |
    .node rect, .cluster rect { rx: 4px; ry: 4px; }
    .nodeLabel { font-weight: 400; }
    .edgeLabel { font-family: 'IBM Plex Mono', ui-monospace, monospace; font-size: 12px; font-weight: 400; color: #71e2ca; }
    .edgeLabel p { color: #71e2ca; }
    .edgeLabel text { fill: #71e2ca; }
---
flowchart LR
    A[Fresh measurement] --> B{Check against versioned<br/>policy}
    P[Policy: accepted warnings<br/>and clone occurrences] --> B
    B -->|Blocking violation| C[FAIL: fix code]
    B -->|Blocking gates pass| D[PASS]
    B -->|New clones| H[Report advisory findings]
    D --> E{Owner approves<br/>pruning?}
    E -->|No| F[Policy unchanged]
    E -->|Yes| G[Remove resolved allowances only]
    G --> P
    classDef pass fill:#0e3c36,stroke:#397d6e,stroke-width:2px,color:#f5f5f5;
    classDef fail fill:#1a1e1f,stroke:#63706d,stroke-width:1px,color:#cecece,stroke-dasharray:4 4;
    class D,G pass
    class C fail
    classDef default fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    linkStyle default stroke:#397d6e,stroke-width:1px;
```

The ratchet only reduces existing allowances for resolved findings and requires zero new clone occurrences.
A regular verification run does not change the policy.

## 6. Safety and trust boundaries

```mermaid
---
config:
  theme: base
  themeVariables:
    darkMode: true
    background: "#141718"
    mainBkg: "#1a1e1f"
    primaryColor: "#1a1e1f"
    primaryTextColor: "#f5f5f5"
    primaryBorderColor: "#46514e"
    secondaryColor: "#0e3c36"
    secondaryTextColor: "#f5f5f5"
    secondaryBorderColor: "#397d6e"
    tertiaryColor: "#141718"
    tertiaryTextColor: "#cecece"
    tertiaryBorderColor: "#46514e"
    textColor: "#f5f5f5"
    lineColor: "#397d6e"
    clusterBkg: "#141718"
    clusterBorder: "#46514e"
    edgeLabelBackground: "#141718"
    fontFamily: "IBM Plex Sans, system-ui, sans-serif"
    fontSize: "14px"
  flowchart:
    nodeSpacing: 24
    rankSpacing: 48
    padding: 16
    diagramPadding: 16
    curve: linear
  themeCSS: |
    .node rect, .cluster rect { rx: 4px; ry: 4px; }
    .nodeLabel { font-weight: 400; }
    .edgeLabel { font-family: 'IBM Plex Mono', ui-monospace, monospace; font-size: 12px; font-weight: 400; color: #71e2ca; }
    .edgeLabel p { color: #71e2ca; }
    .edgeLabel text { fill: #71e2ca; }
---
flowchart LR
    subgraph HOST[Development host]
        subgraph SBOX[Agent sandbox]
            AG[Codex / Claude Code]
            SRC[Project files and agent evidence]
            V[Checks for the affected scope]
            AG -->|write within permitted scope| SRC
            AG --> V
        end
        P[Harness, policy and protected metadata]
        C[Host credentials and Docker socket]
        O[Owner terminal]
        F[Local full run for diagnosis]
        DOCKER[Docker for Testcontainers]
        AG -->|read where permitted| P
        O -->|controlled changes| P
        O -->|after diff review| F
        F --> DOCKER
    end
    CI[CI Gate: full verification]
    O -->|harness/finish --ship| CI
    AG -. write access denied .-> P
    AG -. access denied .-> C
    classDef protected fill:#1a1e1f,stroke:#63706d,stroke-width:1px,color:#cecece,stroke-dasharray:4 4;
    classDef owner fill:#1a1e1f,stroke:#397d6e,stroke-width:1px,color:#f5f5f5,stroke-dasharray:4 4;
    class P,C protected
    class O,DOCKER owner
    classDef verification fill:#0e3c36,stroke:#397d6e,stroke-width:2px,color:#f5f5f5;
    class F,CI verification
    classDef default fill:#1a1e1f,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    linkStyle default stroke:#397d6e,stroke-width:1px;
    style HOST fill:#141718,stroke:#46514e,stroke-width:1px,color:#f5f5f5;
    style SBOX fill:#1a1e1f,stroke:#397d6e,stroke-width:1px,color:#f5f5f5;
```

The native profiles allow ordinary project changes across the checkout and keep verification evidence readable in the same session.
The harness, policy, agent instructions, security settings and Git metadata remain under owner control.
The profiles deny, among other things, access to the host Docker daemon, general network access from the agent shell, and access to defined credential paths.
The safety probe checks the effective boundaries before agentic development begins.

Native profiles reduce accidental access within their documented boundaries.
A local full run executes build and test code and requires prior review of changes; CI runs the full catalogue on the pushed branch.
The stop gate runs as an agent hook outside the sandbox and only reads Git state.
See the [safety guide](safety/README.md) for setup, boundary checks and known limits.

## References

- [Daily workflow](MetricGate-Harness-Runbook.md)
- [Owner workflow scripts](README.md#owner-workflow)
- [Repository instructions](../AGENTS.md)
- [Quality policy](../docs/QUALITY.md)
- [Verification runner](verify)
