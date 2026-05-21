# ADR-005: Direct Service Injection over MediatR

**Date:** 2026-05-21
**Status:** Accepted

---

## Context

CQRS-oriented .NET projects commonly use MediatR to decouple request dispatch from handler implementation. The pattern inserts a mediator object between callers and services: callers publish `IRequest<T>` objects; MediatR resolves the registered `IRequestHandler<TRequest, TResponse>` at runtime and invokes it.

MetricGate's Plans service was designed from the start without MediatR. This ADR records why.

### MediatR license change

In version 12 (released 2023), MediatR moved to a dual-license model. Free use is restricted to non-commercial open-source projects; commercial use requires a paid license. MetricGate is a commercial infrastructure product. This change made MediatR a non-starter for the dependency list regardless of its technical merits.

### What MediatR actually provides

MediatR solves three problems:

1. **Decoupled dispatch** — callers do not hold a reference to the handler type.
2. **Pipeline behaviors** — cross-cutting concerns (logging, validation, transactions) can be inserted into the dispatch chain via `IPipelineBehavior<TRequest, TResponse>`.
3. **Notification fanout** — one `INotification` can be handled by multiple registered `INotificationHandler`s.

In MetricGate's Plans service, all three problems are either absent or solved more simply:

1. Application services (`TenantService`, `PlanAssignmentService`, etc.) are registered as scoped and injected directly into Minimal API endpoint handlers. The endpoint delegates to the service; there is no dispatch indirection needed.
2. Pipeline behaviors in this service are limited to exception handling and logging, both of which are handled at the ASP.NET middleware layer (`UseExceptionHandler`, structured logging via `ILogger<T>`). There is no cross-cutting pre/post processing that benefits from a pipeline abstraction.
3. Domain event fanout is handled manually in application services via `DispatchEvents`. The number of domain event types is small and bounded; there is no runtime-polymorphic fanout requirement.

### Alternative considered: in-house minimal mediator

An in-house `IMediator` interface (a dictionary of `Type → Func<object, Task<object>>` delegates, resolved from DI) was briefly considered as a MediatR replacement. This would preserve the decoupled-dispatch property while eliminating the external dependency and license concern.

It was rejected because it provides decoupling without a concrete benefit in this codebase. The endpoint handlers are already the boundary between caller and service. Adding a mediator between the endpoint and the service introduces a layer of indirection whose only effect is to make the call chain harder to trace without adding testability (services are already injected as interfaces) or cross-cutting behavior that isn't already present.

---

## Decision

Application services are injected directly into Minimal API endpoint handlers. No mediator library or in-house mediator abstraction is used.

```
Endpoint handler
    └── injects → IApplicationService (scoped, registered in DI)
                      └── injects → IRepository (scoped)
```

Domain events raised during service execution are dispatched manually before the service method returns.

---

## Consequences

### Benefits

- **No external dependency on a core dispatch mechanism.** The call path from endpoint to service is a direct method call. It is visible in the debugger, traceable in profilers, and requires no understanding of a dispatch framework to follow.

- **No license risk.** Direct injection has no licensing considerations.

- **Trivial complexity.** Adding a new operation means: add a service method, register the service in DI if new, inject it into the endpoint. No command class, no handler class, no registration in a mediator configuration.

- **Pipeline behaviors are unnecessary here.** The cross-cutting concerns that pipeline behaviors typically handle — logging, validation, transactions — are already addressed at layers where they belong: middleware (exceptions), DI lifetime (transactions via scoped DbContext), and constructors (dependencies validated at startup).

### Trade-offs

- **No built-in pipeline extensibility.** If a cross-cutting concern needs to wrap every service call (e.g., a per-request audit trace that must fire regardless of which service is called), there is no plug-in point. This must be handled at the ASP.NET middleware layer or added to each service explicitly. In practice, audit logging is structured per-operation in each service rather than via a generic interceptor, so this trade-off has not materialized.

- **Endpoint handlers hold direct service references.** A handler that needs three services lists three parameters. With a mediator, the handler would have one parameter (the mediator). This is a cosmetic difference — the handler still has the same transitive dependencies — but it makes the dependency list more explicit at the handler level.

- **No notification fanout infrastructure.** Domain events are dispatched manually. If the number of domain event types and handlers grows significantly, the manual dispatch approach becomes verbose. At current scale (fewer than ten domain event types, each with one handler) this is not a concern. If the service grows to the scale where this becomes maintenance-heavy, a typed event dispatcher (`IEventDispatcher`) can be introduced without disturbing the command/query path.

### When to revisit

- If pipeline behaviors become necessary (e.g., a cross-cutting validation pass that must run before every write operation and cannot be expressed cleanly in middleware), an in-house `IPipelineBehavior` abstraction is the first candidate — not MediatR.
- If the domain event dispatch becomes unwieldy (more than ~20 event types with multiple handlers each), introduce a typed `IEventDispatcher` that resolves handlers from DI without requiring a full mediator for the command path.
