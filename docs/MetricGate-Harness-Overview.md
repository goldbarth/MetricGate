# MetricGate – Agentic Engineering Harness

**Technical overview · As of 2026-12-18**  
Implementation reference: [`ca275ff`](https://github.com/goldbarth/MetricGate/commit/ca275ff9de47854e053fccbcada7e8ef47140f4f), PR [#278](https://github.com/goldbarth/MetricGate/pull/278)

## 1. Objective

MetricGate uses a project-specific harness to enable continued development of the existing system with Codex and Claude Code.
The harness translates architectural rules, code quality requirements, tests, and safety boundaries into a traceable workflow.
Agents can implement tasks and fix defects autonomously while the developer retains control over changes and their final acceptance.

The harness is development infrastructure within the repository, not a component of the production MetricGate services.

## 2. Architecture

```mermaid
flowchart TB
    ISSUE[Issue and acceptance criteria] --> AGENT[Coding agent<br/>Codex or Claude Code]
    GUIDE[Guide Layer<br/>AGENTS.md, architecture, principles, conventions] --> AGENT
    AGENT --> CHANGE[Implementation and tests]
    CHANGE --> VERIFY[Sensor Layer<br/>harness/verify]
    VERIFY --> TESTS[Build, architecture<br/>and functional tests]
    VERIFY --> QUALITY[Quality Gates<br/>Roslyn, formatting, CCN, duplication]
    BASE[Versioned maintainability policy] --> QUALITY
    TESTS --> EVIDENCE[Verification Evidence<br/>report.json, logs, TRX]
    QUALITY --> EVIDENCE
    EVIDENCE --> AGENT
    EVIDENCE --> OWNER[Repository owner<br/>Review and full verification]
    SAFETY[Safety Layer<br/>Sandbox and protected files] -. restricts .-> AGENT
    SAFETY -. protects .-> BASE
    classDef control fill:#EAF0FF,stroke:#4166AB,color:#142744
    classDef evidence fill:#E5F5EA,stroke:#328452,color:#153F2A
    classDef actor fill:#FFF2DC,stroke:#B78035,color:#4E3213
    class GUIDE,VERIFY,QUALITY,BASE,SAFETY control
    class EVIDENCE evidence
    class AGENT,OWNER actor
```

| Component | Responsibility | Implementation |
|---|---|---|
| Guide Layer | Supplies the agent with project-specific context and rules | `AGENTS.md`, `ARCHITECTURE.md`, `docs/` |
| Sensor Layer | Executes registered checks and collects evidence | `harness/verify`, `harness/checks.json` |
| Maintainability Baseline | Measures the existing quality state and records measurement data | `harness/maintainability/baseline` |
| Quality Gates & Ratchet | Prevents new quality regressions and permits controlled removal of resolved technical debt allowances | `harness/maintainability/gate`, `policy-baseline.json` |
| Safety Layer | Restricts the permissions available to agents | `harness/safety/`, `harness/AGENTS.md` |

## 3. From issue to verified change

```mermaid
flowchart TD
    A[Owner assigns issue] --> B[Agent reads relevant guides]
    B --> C[Agent implements code and tests]
    C --> D[Agent runs --agent verification]
    D --> E{Agent checks passed?}
    E -->|Yes| F[Agent reports results and evidence]
    E -->|Fixable defect| C
    E -->|Sandbox or owner blocker| G[Agent reports blocker]
    G --> F
    F --> H[Owner reviews diff and test logic]
    H --> I[Owner runs harness/verify]
    I --> J{All 12 checks passed?}
    J -->|No| K[Return failure details to agent]
    K --> C
    J -->|Yes| L[Verify issue acceptance criteria and CI]
    L --> M[Accept change]
    classDef done fill:#E5F5EA,stroke:#328452,color:#153F2A
    classDef owner fill:#FFF2DC,stroke:#B78035,color:#4E3213
    class M done
    class A,H,I,L owner
```

The agent operates in a feedback loop: implement, verify, locate defects, and fix them.
The owner does not have to start each individual test or analyse every error message manually.
In the current implementation, full acceptance remains separate from the restricted agent session.

## 4. Central verification runner

`harness/verify` is the existing Python runner that executes checks from the versioned `harness/checks.json` catalogue.
It is not a new test suite: it orchestrates existing build, test, and analysis commands and evaluates their results.

### Verification scope

| Registered check | Agent | Owner |
|---|:---:|:---:|
| `harness-self-test` | ✓ | ✓ |
| `dotnet-build` | ✓ | ✓ |
| `architecture` | ✓ | ✓ |
| `plans-unit` | ✓ | ✓ |
| `plans-integration` | — | ✓ |
| `enforcement-unit` | ✓ | ✓ |
| `enforcement-integration` | — | ✓ |
| `usage-unit` | ✓ | ✓ |
| `usage-integration` | — | ✓ |
| `bff-unit` | ✓ | ✓ |
| `bff-integration` | — | ✓ |
| `maintainability-gates` | ✓ | ✓ |
| **Registered checks** | **8** | **12** |

These figures refer to catalogue entries, not the number of individual tests in the test suites.
The agent build runs without restore; the full owner build uses the regular restore and build process.
The four integration checks use Testcontainers and are explicitly excluded from agent verification.

```mermaid
flowchart LR
    START[Harness self-tests] --> BUILD[.NET Release Build]
    BUILD --> A[Architecture Fitness]
    BUILD --> U[Unit Tests: 4 projects]
    BUILD --> I[Integration Tests: 4 projects]
    BUILD --> Q[Maintainability Gates]
    A --> REPORT[report.json]
    U --> REPORT
    I --> REPORT
    Q --> REPORT
    classDef ownerOnly fill:#FFF2DC,stroke:#B78035,color:#4E3213
    classDef output fill:#E5F5EA,stroke:#328452,color:#153F2A
    class I ownerOnly
    class REPORT output
```

Orange indicates the additional owner-only scope.
The dependency graph describes prerequisites, not parallel execution; the current runner processes catalogue entries sequentially.
Failed self-tests block the build, and a failed build blocks downstream checks.
This prevents tests from passing on the basis of stale build artifacts.

### Evidence and fail-closed behaviour

- Each run uses a new result directory.
- `report.json` contains the scope, overall status, checks, commands, exit codes, and artifact references.
- .NET test checks require fresh, valid TRX files recording actual, successful test executions.
- Missing or invalid evidence, failed checks, and interrupted runs cannot produce a successful acceptance result.
- Skipped tests remain visible in the TRX counters.

| Mode | Command | Success status |
|---|---|---|
| Agent | `./harness/verify --agent` | `AGENT_ACCEPTED` |
| Owner | `./harness/verify` | `ACCEPTED` |

## 5. Quality: baseline, gates, and ratchet

Maintainability measurements capture existing technical debt.
The versioned policy contains accepted occurrences of existing Roslyn warnings and duplication fingerprints, along with defined tools and analysis parameters.
This allows new regressions to be detected without requiring every existing finding to be resolved before productive development begins.

| Gate | Tool | Blocking rule |
|---|---|---|
| Static analysis | Roslyn | No errors and no additional warning occurrences per diagnostic identity |
| Formatting | .NET formatting | No affected files in the defined backend scope |
| Complexity | Lizard | Cyclomatic Complexity Number (CCN) of at most 10 per measured regular function |
| Duplication | jscpd | No additional occurrences of clone fingerprints |

Roslyn analyses the current .NET solution.
Formatting, complexity, and duplication measurements cover the defined C# scope of Plans, Enforcement, and Usage; the BFF, tests, migrations, and generated files excluded by the respective rules are not measured in that scope.

```mermaid
flowchart LR
    A[Fresh measurement] --> B{Check against versioned<br/>policy}
    P[Policy: accepted warnings<br/>and clone occurrences] --> B
    B -->|New regression| C[FAIL: fix code]
    B -->|No regression| D[PASS]
    D --> E{Owner approves<br/>pruning?}
    E -->|No| F[Policy unchanged]
    E -->|Yes| G[Remove resolved allowances only]
    G --> P
    classDef pass fill:#E5F5EA,stroke:#328452,color:#153F2A
    classDef fail fill:#FDE8E7,stroke:#B94A48,color:#592221
    class D,G pass
    class C fail
```

The ratchet only reduces existing allowances for resolved findings and does not accept new ones.
A regular verification run does not change the policy.

According to the maintainability documentation, the initial measurement recorded 356 warnings, 18 notes, zero formatting findings, a maximum CCN of 9, and 28 clones.
These initial figures are reference values; for warnings and duplication, the identity or fingerprint of each occurrence determines acceptance, rather than the aggregate count alone.

## 6. Safety and trust boundaries

```mermaid
flowchart LR
    subgraph HOST[Development host]
        subgraph SBOX[Agent sandbox]
            AG[Codex / Claude Code]
            SRC[src, tests, benchmarks]
            V[Agent verification: 8 checks]
            AG -->|write within permitted scope| SRC
            AG --> V
        end
        P[Harness, policy and protected metadata]
        C[Host credentials and Docker socket]
        O[Owner terminal]
        F[Full verification: 12 checks]
        DOCKER[Host Docker for Testcontainers]
        AG -->|read where permitted| P
        O -->|controlled changes| P
        O -->|after diff review| F
        F --> DOCKER
    end
    AG -. write access denied .-> P
    AG -. access denied .-> C
    classDef protected fill:#FDE8E7,stroke:#B94A48,color:#592221
    classDef owner fill:#FFF2DC,stroke:#B78035,color:#4E3213
    class P,C protected
    class O,F,DOCKER owner
```

The native sandbox profiles restrict agents to permitted source and test areas and necessary temporary paths and tools.
The harness, policy, root configuration, and other protected repository metadata remain under owner control.
The profiles deny, among other things, access to the host Docker daemon, general network access from the agent shell, and access to defined credential paths.
The safety probe checks the effective boundaries before agentic development begins.

These Stage 1 safety measures reduce accidental access; they are not proof of complete isolation against arbitrary malicious code.
Owner verification can execute build and test code on the host and therefore requires a prior review of changes.
A separate, isolated execution environment has not been implemented.

## 7. Validated state and known limitations

The following validation results were documented in implementation commit [`ca275ff`](https://github.com/goldbarth/MetricGate/commit/ca275ff9de47854e053fccbcada7e8ef47140f4f) on 2026-12-17.
They describe this specific implementation, not necessarily subsequent working trees or tool versions.

| Verification | Documented result |
|---|---|
| Harness self-tests | 72 |
| Full owner verification | 12/12 checks passed |
| Claude Code agent verification | 8/8 checks passed |
| Codex agent verification | VSTest IPC blocked by the sandbox |

The current check catalogue does not include Rails-specific tests and analysis, OpenAPI contract drift, standalone security scanners, Compose E2E, or performance benchmarks, among other future checks.
An `ACCEPTED` result means the currently registered checks have passed, not that every future task or security requirement is automatically satisfied.
Issue-specific acceptance criteria and CI still apply.

## References

- [Implementation commit](https://github.com/goldbarth/MetricGate/commit/ca275ff9de47854e053fccbcada7e8ef47140f4f)
- [Repository Instructions](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/AGENTS.md)
- [Check catalogue](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/checks.json)
- [Verification Runner](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/verify)
- [Maintainability policy and measurement process](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/maintainability/README.md)
- [Safety Layer](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/harness/safety/README.md)
- [Quality Policy](https://github.com/goldbarth/MetricGate/blob/ca275ff9de47854e053fccbcada7e8ef47140f4f/docs/QUALITY.md)
