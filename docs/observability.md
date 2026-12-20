# Observability — Distributed Tracing

End-to-end OpenTelemetry trace propagation across the three services (#53). A single
consumer request produces one trace in Jaeger that spans Enforcement, Plans, and Usage.

## Stack

- **SDK:** OpenTelemetry .NET, wired per service in `*.Api/Observability/ObservabilityExtensions.cs`
  via `AddObservability(configuration)`.
- **Auto-instrumentation:** ASP.NET Core (inbound HTTP), HttpClient (outbound HTTP), Npgsql (database).
- **Manual instrumentation:** Kafka producer/consumer spans (Confluent.Kafka has no built-in OTel).
- **Exporter:** OTLP → Jaeger. Endpoint from `Otlp:Endpoint` (Development: `http://localhost:4317`).
- **Jaeger UI:** `http://localhost:16686`.

## Propagation hops

| Hop | Transport | Mechanism |
|---|---|---|
| Enforcement → Plans | HTTP (cache-miss resolve) | Automatic — the HttpClient/ASP.NET Core instrumentations inject and read the W3C `traceparent` header. |
| Enforcement → Usage | Kafka `usage.events` | Manual — producer injects `traceparent` into message headers; consumer extracts it and continues the trace. |
| Plans → Usage | Kafka `plans.changes` | Manual — same producer/consumer mechanism. |

The W3C context is carried in standard `traceparent` / `tracestate` Kafka message headers, so
the chain interoperates with any OTel-compliant consumer.

## Outbox and trace context

Both Kafka producers write through a transactional **outbox**: the event is persisted during the
request and published later by a background worker on a different thread. To keep the asynchronous
publish on the originating request's trace, `OutboxEntry` captures `Activity.Current?.Id` (the
`traceparent`) at construction and persists it in the `TraceParent` column. At publish time the
worker starts the producer span parented on that stored `traceparent`, then injects it into the
message headers. Inline (non-buffered) publishes parent on the ambient activity instead.

Capturing in the `OutboxEntry` constructor (rather than at each call site) means no producer path
can silently drop the trace context.

## Known gap — Plans → Enforcement invalidation

Plans → Enforcement cache invalidation is **not** a direct Kafka hop. Plans publishes to
`plans.changes`; a planned Kafka→Redis bridge (#64) is meant to republish onto the Redis pub/sub
channel `metricgate:invalidations`, which Enforcement subscribes to. Trace context is **not**
propagated across that Redis pub/sub channel today — the `InvalidationMessage` payload carries no
`traceparent`. When the bridge (#64) lands, the `traceparent` should be added to the invalidation
message and restored on the subscriber side to close the chain.

## Rails frontend (`web-rails`)

- **SDK:** OpenTelemetry Ruby, configured in `src/Web/Rails/config/initializers/opentelemetry.rb`.
- **Instrumentation:** Action Pack with Rack (inbound requests), Action View (rendering), Faraday (outbound HTTP, active once the base client uses Faraday).
- **Exporter:** OTLP over HTTP. Compose sets `OTEL_EXPORTER_OTLP_ENDPOINT=http://jaeger:4318` and
  `OTEL_SERVICE_NAME=web-rails`. Without an endpoint, spans are recorded but not exported.
- **Collector down:** a background batch processor exports spans; an unreachable Jaeger drops spans
  and logs the error, requests keep being served.
- **Request logs:** Lograge writes one JSON line per request with `request_id`, `trace_id`, method, path,
  status, timings and the filtered parameters (`config/initializers/lograge.rb`). `code`, `state` and
  token and secret parameters appear as `[FILTERED]`; headers, cookies and the session are not logged.
  Production silences `/up` in the log; it is still traced. A request that fails in the router (unknown path,
  404) reaches no controller and writes no log line; it is still traced. Unexpected errors (500) also log their backtrace.
  Export errors from OpenTelemetry (`OpenTelemetry error: Unable to export …`) are plain text.

To check: `docker compose --profile rails up -d`, request `https://localhost:7004/up`, and select
service `web-rails` in Jaeger. Forwarding `traceparent` to the .NET services follows with the base client (#251).

## Verifying locally

1. `docker compose up -d` (starts Jaeger with OTLP enabled).
2. Run the three services (`ASPNETCORE_ENVIRONMENT=Development`).
3. Drive a `POST /check` with a valid `X-Api-Key` (cache miss → Plans → usage event → Usage).
4. Open Jaeger (`http://localhost:16686`), select service `enforcement`, and open the trace: it
   spans `POST /check` → `GET /internal/resolve/{keyHash}` (Plans) → `usage.events publish`
   (producer) → `usage.events receive` (consumer) → the Usage `INSERT`.
