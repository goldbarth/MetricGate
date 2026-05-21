# ADR-001: Tenant Hierarchy — Adjacency List with Bounded Depth

**Date:** 2026-05-05  
**Status:** Accepted

---

## Context

MetricGate models a B2B2B platform with three tenant roles: a single `Root` (the platform operator), `Reseller`s that manage end customers, and `Customer`s that consume API quota. Resellers may optionally own a layer of `SubReseller`s for white-label or distributor scenarios.

The hierarchy is read on every enforcement decision and every authorization check, but written infrequently — tenant onboarding, reseller restructuring, plan reassignment. All reads on the hot path are served from Redis; the database is only touched on cache miss.

Three modeling approaches were considered for the storage layer, plus a separate question of whether to bound the maximum depth.

### Storage approaches

1. **Adjacency list** — each row holds a nullable `ParentTenantId`; subtree queries use recursive CTEs
2. **Materialized path** — each row stores its full path as a string; subtree queries use `LIKE`
3. **Closure table** — a separate table holds every ancestor-descendant pair; queries are constant-time

### Depth question

Independently of the storage choice, the model could allow unbounded depth or enforce a hard limit. Real-world B2B2B platforms (AWS Organizations, Microsoft CSP, Stripe Connect) cap at three or four levels in practice; deeper trees occur in taxonomies and org charts but not in commercial reseller hierarchies.

---

## Decision

We use an **adjacency list** with a hard depth limit of **three levels**:

```
Root (depth 0)
  └── Reseller (depth 1)
        └── SubReseller (depth 2, optional)
              └── Customer (depth 3)
```

Each `Tenant` row has a nullable `ParentTenantId`. Subtree resolution uses PostgreSQL recursive CTEs at the data layer; resolved subtrees and parent chains are cached in Redis at the service layer.

A `MaxHierarchyDepth = 3` invariant is enforced in the domain layer on every parent assignment. Violations produce `DomainException("tenant.depth_exceeded")` before reaching the database.

### Schema

```sql
CREATE TABLE tenants (
    id              UUID PRIMARY KEY,
    parent_id       UUID NULL REFERENCES tenants(id) ON DELETE RESTRICT,
    type            SMALLINT NOT NULL,  -- Root=0, Reseller=1, SubReseller=2, Customer=3
    name            TEXT NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL,
    CONSTRAINT chk_root_has_no_parent
        CHECK ((type = 0 AND parent_id IS NULL) OR (type <> 0 AND parent_id IS NOT NULL))
);

CREATE INDEX ix_tenants_parent_id ON tenants(parent_id);
```

`ON DELETE RESTRICT` is intentional. Tenant deletion with descendants is a domain operation that must explicitly handle the subtree, not an implicit DB-level cascade.

### Domain invariants on parent assignment

| Invariant | Check |
|---|---|
| Depth limit | Resolved depth of new parent + 1 ≤ 3 |
| Cycle prevention | New parent is not in the descendant chain of the moved tenant |
| Type consistency | Root has no parent; Customer cannot have Customer parent |
| Plan constraint | See [ADR-002](002-plan-inheritance.md) |

The first three checks run in the same transaction with `SELECT ... FOR UPDATE` on the affected subtree to prevent concurrent reorganization races. The plan constraint is described separately because it has its own non-trivial trade-offs that do not belong in this ADR.

---

## Consequences

### Benefits

- **Write operations are simple.** Moving a tenant is a single row update on `parent_id`. Materialized path would require updating every descendant's path string in the same transaction; closure table would require multiple inserts and deletes scaling with subtree size. The chosen model puts no work on the write path beyond the move itself plus the cache invalidation cascade described in [ADR-003](003-cache-invalidation.md).

- **The depth limit makes invariants tractable.** Cycle detection is bounded (at most three lookups). Cascade cost has a known upper bound. Recursive CTE depth is predictable. None of this is true with unbounded depth, where pathological cases require explicit defensive logic.

- **Cache strategy aligns with the data model.** Redis holds resolved subtrees and parent chains; the database stores raw parent references. Each layer does what it is good at. Materialized path would put denormalized data in the database that the cache already provides — two representations to keep consistent.

- **Real-world fit.** Three levels matches the hierarchy depths used by AWS Organizations OUs, Microsoft CSP Indirect Reseller, and Stripe Connect. The model does not force artificial constraints that would diverge from how comparable platforms operate.

### Trade-offs

- **Recursive CTEs on cache miss.** Cold cache subtree resolution requires `WITH RECURSIVE` against PostgreSQL. This is acceptable because cache misses are rare under normal operation (TTL plus pub/sub-driven warming) and tree depth is bounded, but it means PostgreSQL must support recursive CTE performance — which it does, but the dependency is real.

- **Depth limit lives in code, not schema.** PostgreSQL has no native way to constrain hierarchy depth via schema constraints. The invariant is enforced in the domain layer (`TenantHierarchyService.Validate`) and verified by integration tests. Database-level corruption (manual `UPDATE` outside the application) could violate the invariant; this is treated as out-of-scope, like any other domain rule that the database cannot enforce.

- **Raising the limit is a deliberate code change.** Changing `MaxHierarchyDepth` requires a code change, not a configuration toggle. This is intentional — depth changes have implications for cache cost, authorization performance, and UI representation that should be reviewed deliberately. Configuration-driven depth would invite changes that bypass that review.

- **Subtree queries cannot be answered from the database alone in constant time.** A closure table would offer constant-time ancestor checks. The chosen model offers them only via cache. If Redis is unavailable, hot-path latency degrades to recursive CTE performance. [ADR-003](003-cache-invalidation.md) covers the degradation strategy; the trade-off is accepted because Redis is a hard dependency for counters and rate-limiting anyway.

### When to revisit

- If the hierarchy needs to support distributor models with more than three levels of intermediation, the depth limit can be raised. The domain check is the single point of change; cache TTLs and cascade invalidation costs would need re-evaluation at the new depth.
- If recursive CTE performance becomes a bottleneck — e.g. during cold-start scenarios where many tenants resolve simultaneously — a denormalized parent-chain column could be added as a read-side optimization without changing the conceptual model.
- If business needs change to require frequent subtree counts or aggregations directly against the database (bypassing the cache), the closure table approach should be reconsidered.
