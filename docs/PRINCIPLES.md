# Engineering Principles

These principles govern engineering decisions and agentic
development within MetricGate.

## Software Engineering

### Simplicity First
Prefer the simplest solution that satisfies all requirements.
Introduce abstractions only when they solve a concrete problem.

### YAGNI
Implement only what the current requirements demand.
Do not introduce speculative features, infrastructure,
or extension points.

### Explicit over Implicit
Make dependencies, state transitions, and side effects
explicit. Avoid hidden coupling and implicit behaviour.

### Single Source of Truth
Assign each business responsibility and data model
a single authoritative owner.
Do not duplicate business logic across Rails and .NET services.

### Security by Design
Treat tenant isolation, authentication, and authorization
as fundamental system requirements.
Enforce security boundaries server-side.

### Observability by Design
Design components so that their behaviour, failures,
and state transitions can be observed and diagnosed.

### Evidence-driven Optimization
Base performance optimizations on measurable evidence.
Establish a baseline before optimizing and verify the outcome.

## Agentic Engineering

### Repository as Source of Truth
Maintain project knowledge, architectural decisions,
and specifications as versioned repository content.

### Enforce Invariants
Translate verifiable constraints into automated checks.
Prefer mechanical enforcement over instructions alone.

### Evidence over Assertion
Support completion claims with reproducible verification
results. Do not equate implementation with correctness.

### Incremental Changes
Implement changes in small, cohesive, and independently
verifiable increments. Avoid unrelated modifications.

### Continuous Harness Improvement
Treat recurring agent failures as opportunities to
improve repository guidance, tooling, and verification.
Address the underlying cause instead of repeatedly
correcting the same symptoms.