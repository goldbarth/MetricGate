# Engineering Conventions

These conventions define how software is implemented
within MetricGate.

## General

- Use consistent domain terminology across all services.
- Prefer existing implementation patterns over introducing
  alternative patterns for equivalent responsibilities.
- Use descriptive names that communicate intent.
- Document the reasoning behind non-obvious decisions.
- Remove obsolete code when replacing an implementation.
- Do not silently suppress exceptions or failed operations.

## .NET Backend

### Code Style

- Use file-scoped namespaces.
- Use primary constructors for straightforward
  dependency injection.
- Use strongly typed identifiers for domain entities.
- Use immutable records for transport contracts.
- Use asynchronous APIs for I/O operations.
- Propagate CancellationToken through asynchronous
  operation chains.

### API Endpoints

- Use ASP.NET Core Minimal APIs.
- Group endpoints by domain resource.
- Keep endpoint handlers focused on transport concerns.
- Delegate use-case execution to application services.
- Define explicit request and response contracts.
- Apply authorization policies at endpoint boundaries.

### Application and Domain

- Inject application services directly.
- Keep business rules independent of transport
  and persistence implementations.
- Express state transitions through named domain operations.
- Keep repository implementations in Infrastructure.
- Avoid exposing persistence entities through API contracts.

### Error Handling

- Use DomainException for domain rule violations.
- Use NotFoundException for missing resources.
- Assign stable, machine-readable domain error codes.
- Map exceptions centrally to HTTP ProblemDetails.
- Do not expose internal exception details to API consumers.

### Persistence

- Use EF Core for PostgreSQL persistence.
- Keep entity configurations separate from domain entities.
- Define database changes through versioned migrations.
- Keep state changes and associated outbox entries
  within the same transaction.
- Apply automatic migrations and development seed data
  only in Development.

### Testing

- Use xUnit, Shouldly, and NSubstitute.
- Name test methods using:
  Operation_Condition_ExpectedResult.
- Keep unit tests independent of external infrastructure.
- Use Testcontainers for infrastructure integration tests.
- Use parameterized tests for equivalent input scenarios.
- Use NetArchTest for architecture dependency rules.

## Ruby on Rails

These conventions apply to the planned Rails application
under src/Web/Rails.

### Framework and Dependencies

- Pin Ruby and Rails versions.
- Follow rubocop-rails-omakase conventions.
- Use Hotwire, Importmap, and Propshaft.
- Use Tailwind CSS for styling.
- Do not introduce ActiveRecord or Solid* components.

### Controllers and Authorization

- Keep controllers focused on HTTP request handling
  and presentation orchestration.
- Use Pundit policies for resource authorization.
- Apply verify_authorized by default.
- Allow authorization skips only for explicitly
  documented endpoints.
- Reject unauthorized actions before forwarding
  the protected operation to a backend service.

### Service Clients

- Use the shared Faraday-based client foundation.
- Configure connection and read timeouts explicitly.
- Retry idempotent GET requests only.
- Forward trace context and request identifiers.
- Return immutable Data.define value objects.
- Do not pass raw backend response hashes to views.

### Error Handling

- Map backend ProblemDetails responses centrally.
- Use the established application exception hierarchy.
- Render explicit UI states for failed operations.
- Map validation errors to their associated form fields.

### Presentation

- Prefer server-rendered HTML with Turbo and Stimulus.
- Use ViewComponent for reusable UI components.
- Maintain Lookbook previews for shared components.
- Use semantic design tokens instead of raw colors.
- Represent states through text and visual indicators,
  not through color alone.
- Respect reduced-motion preferences.

### Testing

- Use Minitest for application and component tests.
- Use WebMock for HTTP client isolation.
- Use Capybara with Cuprite for system tests.
- Validate API fixtures against committed OpenAPI
  specifications using json_schemer.
- Verify frontend authorization against the existing
  BFF authorization test cases until cutover.

## Observability

- Use structured logging.
- Preserve trace context across service boundaries.
- Propagate trace context through asynchronous messaging.
- Include request and trace identifiers where available.
- Use OpenTelemetry and the existing Jaeger infrastructure.

## Security

- Never log tokens, API keys, session identifiers,
  signing keys, or other credentials.
- Keep authentication tokens outside browser-accessible
  application data.
- Enforce authorization on the server.
- Store secrets outside version-controlled source code.
- Preserve existing tenant isolation guarantees.

## References

- ARCHITECTURE.md
- docs/PRINCIPLES.md
- docs/adrs/
- docs/observability.md
- docs/plan-rails-frontend-en.md