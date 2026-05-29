# Enforcement Service — Hot-Path Benchmarks

## How to run

```bash
dotnet run --project benchmarks/Enforcement/Benchmarks.Enforcement/Benchmarks.Enforcement.csproj -c Release -- --filter "*"
```

Redis must be reachable at `localhost:6379` (start with `docker compose up -d`).

BenchmarkDotNet artifacts land in `BenchmarkDotNet.Artifacts/results/`.

---

## Environment

```
BenchmarkDotNet v0.14.0, Ubuntu 24.04.4 LTS (Noble Numbat)
AMD Ryzen 7 5800X, 1 CPU, 16 logical and 8 physical cores
.NET SDK 10.0.108 / .NET 10.0.8 (10.0.826.23019), X64 RyuJIT AVX2
Redis 7 on localhost (Docker)
```

---

## Methodology

All benchmarks share the same setup:

- **Warm cache** — the target API key is resolved against Plans (via `FixedResolutionPlansClient`) and written to Redis before any measurement begins. Every measured iteration is a cache hit.
- **Null stubs** — `IRateLimiter` and `IQuotaCounter` are no-ops. This isolates the Redis key-resolution latency as the bottleneck (which it is on the hot path).
- **No P99** — BenchmarkDotNet 0.14.0 / Perfolizer 0.3.17 do not expose a predefined P99 column. P100 (maximum) is reported instead. P95 is the primary SLO column.

---

## 1 — Single-request latency (CheckBenchmarks)

Measures one `CheckAsync` call at a time. Cache hit vs. cold miss (Plans unavailable → returns `null`).

| Method    | Mean      | Error    | StdDev   | P50       | P95      | P100     | Allocated |
|---------- |----------:|---------:|---------:|----------:|---------:|---------:|----------:|
| CacheHit  | 103.57 μs | 2.047 μs | 3.364 μs | 102.29 μs | 109.2 μs | 112.8 μs |   3.15 KB |
| CacheMiss |  98.49 μs | 1.599 μs | 1.711 μs |  98.21 μs | 101.7 μs | 102.7 μs |   1.29 KB |

**p95 target: < 10 ms.** Measured p95 on cache hit: **109 µs** — 91× below target.

CacheMiss latency is similar to CacheHit because both paths end with a `StringGetAsync` (hit) or a failed `PlansClient.ResolveAsync` that returns `null` quickly (the null client does no I/O). The difference between the two is the JSON deserialisation + tag-set writes that only occur on a real cache miss backed by Plans.

---

## 2 — Sustained throughput (SustainedThroughputBenchmarks)

Measures per-request latency when N requests are fired concurrently per iteration (`Task.WhenAll`). `OperationsPerInvoke = N` lets BenchmarkDotNet divide batch time by N to report per-request statistics.

Job: `WarmupCount=3`, `MinIterationCount=15`, `MaxIterationCount=30`.

| Method                 | Mean       | Error     | StdDev    | P50        | P95        | P100       | Ratio | Allocated |
|----------------------- |-----------:|----------:|----------:|-----------:|-----------:|-----------:|------:|----------:|
| CacheHit_Concurrency1  | 106.106 μs | 2.8437 μs | 4.1682 μs | 105.405 μs | 113.836 μs | 114.916 μs |  1.00 |   3.16 KB |
| CacheHit_Concurrency10 |  14.008 μs | 0.5026 μs | 0.7523 μs |  13.824 μs |  15.379 μs |  15.610 μs |  0.13 |   3.17 KB |
| CacheHit_Concurrency50 |   3.988 μs | 0.0345 μs | 0.0306 μs |   3.990 μs |   4.027 μs |   4.055 μs |  0.04 |   3.14 KB |

**Observations:**

- At 10 concurrent callers, per-request latency drops to **14 µs** — Redis pipelines the reads efficiently; StackExchange.Redis multiplexes over a single connection.
- At 50 concurrent callers, per-request latency drops to **4 µs**. This reflects the multiplexer amortising per-request overhead over many in-flight commands.
- Allocation is flat (~3.15 KB per operation) across all concurrency levels — no per-concurrency allocations beyond the task array.
- StdDev at 50 concurrent is 0.031 µs, indicating highly stable results at high load.

**Estimated throughput from a single client:**

| Concurrency | Per-request latency (p50) | Estimated RPS |
|-------------|--------------------------|---------------|
| 1           | 105 µs                   | ~9,500         |
| 10          | 14 µs                    | ~71,000        |
| 50          | 4 µs                     | ~250,000       |

RPS is estimated as `concurrency / (concurrency × mean)`. These are single-client numbers; production throughput scales further with multiple Enforcement replicas.

---

## Summary

The hot path meets its latency budget with significant headroom under both single-request and sustained-load conditions. The binding constraint is the Redis round-trip (~100 µs at concurrency 1), which collapses under concurrent load due to StackExchange.Redis multiplexing. No allocation growth under load was observed.
