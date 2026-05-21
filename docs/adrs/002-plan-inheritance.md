# ADR-002: Plan Inheritance and Constraint Validation

**Date:** 2026-05-05  
**Status:** Accepted

---

## Context

[ADR-001](001-tenant-hierarchy.md) establishes a three-level tenant hierarchy in which resellers manage customers (and optionally sub-resellers). Each tenant has a plan that defines its quota and rate limits. The hierarchy raises a question that ADR-001 explicitly defers: how do plan limits interact across parent-child relationships?

Three constraint regimes were considered:

1. **Per-tenant strict inheritance** — every sub-tenant's limit must be ≤ its direct parent's limit, no further constraints
2. **Aggregate validation** — the sum of all sub-tenants' limits must not exceed the parent's limit; no overbooking permitted
3. **Soft limits with warning** — per-tenant strict inheritance is enforced; aggregate overbooking is permitted but audited and surfaced as a warning

Real-world SaaS platforms with reseller models (Twilio sub-accounts, Stripe Connect, Microsoft CSP) operate on regime 3. Resellers buy capacity in expectation that not all sub-tenants will use their full allocation simultaneously. Aggregate validation reflects an accountant's view of the system; the operational reality follows a banking model where deposits are not held one-to-one in vault.

The enforcement path also forces a decision. When a customer's request is checked, three semantic options exist for how the parent's quota is involved:

1. The customer's own counter is the only check; the parent's counter is a separate concern
2. Both customer and parent counters are decremented; the request fails if either is exhausted
3. Only the parent's counter is decremented; the customer's "limit" is a soft contract not enforced at the counter level

---

## Decision

We adopt **soft limits with warning** for plan assignment, and **independent enforcement counters** at the consumed tenant only.

### Plan assignment rules

| Rule | Behavior |
|---|---|
| Per-tenant ceiling | A sub-tenant's plan limits must each be ≤ its direct parent's plan limits. Violations are rejected with `DomainException("plan.exceeds_parent_limit")`. |
| Aggregate overbooking | The sum of sub-tenant limits may exceed the parent's limit. The assignment succeeds, an `AggregateLimitExceeded` audit event is recorded, and the parent's tenant admin receives a warning in the response payload. |
| Constraint check on parent change | When a tenant is moved (see [ADR-001](001-tenant-hierarchy.md)), each of the moved tenant's existing limits is re-validated against the new parent. If any limit exceeds the new parent's limit, the move is rejected. |

### Enforcement rules

The Enforcement service decrements **only the consumed tenant's counter** on each request. A customer's request never decrements the reseller's counter; the reseller's counter reflects only requests made directly against the reseller's own API keys (if any).

This is the banking model: the reseller "owns" capacity that it has resold, but the act of resale transfers consumption tracking to the sub-tenant. The reseller's overall exposure is observable through aggregation jobs in the Usage service, not through real-time counter coupling.

### Validation flow on plan assignment

```
   AssignPlanCommand(targetTenantId, newPlan)
              │
              ▼
   ┌────────────────────────┐
   │ Resolve parent chain   │   (cached; falls back to recursive CTE)
   └──────────┬─────────────┘
              │
              ▼
   ┌────────────────────────┐
   │ Per-limit ceiling      │   reject if any limit > parent limit
   │ check against parent   │
   └──────────┬─────────────┘
              │ pass
              ▼
   ┌────────────────────────┐
   │ Aggregate calculation  │   sum of sibling limits + new limit
   │ over siblings          │
   └──────────┬─────────────┘
              │
              ├── ≤ parent limit ──► commit, no warning
              │
              └── > parent limit ──► commit, emit AggregateLimitExceeded,
                                     return warning in response
```

The aggregate calculation runs in the same transaction as the per-limit check, but its outcome does not block the commit.

---

## Consequences

### Benefits

- **The model matches how SaaS reseller programs actually operate.** Operators of these platforms expect to oversell capacity. A system that forbids it would either be unusable for real reseller scenarios or force resellers to over-purchase plans they will never fully use.

- **The enforcement path stays simple and fast.** Coupling parent and child counters at request time would double the Redis operations on every check, introduce ordering constraints (which counter is decremented first?), and create rollback complexity when one succeeds and the other fails. Independent counters mean the hot path involves exactly one tenant's state.

- **The warning surfaces a real risk without blocking legitimate operations.** Resellers who deliberately oversell know what they are doing; the warning is a confirmation that the oversold state has been recorded. Resellers who oversell by accident have a signal to investigate before the situation matters in production.

- **Audit trail remains complete.** Every overbooking is recorded with the assignment that caused it, the resulting aggregate, and the parent's limit at that moment. Retrospective analysis of capacity disputes is possible without reconstructing state from counter histories.

### Trade-offs

- **No system-enforced safety net against runaway overbooking.** A reseller can oversell to any multiple of its own capacity. The audit log records this, but no built-in mechanism prevents it. Operators relying on the system to flag dangerous patterns must build that detection on top of the audit events.

- **The reseller's counter is not a meaningful capacity indicator.** A reseller with a 100k call plan and ten customers each having 50k limits will see its own counter at zero (assuming the reseller makes no direct calls), while the customers collectively consume 500k. Operators and dashboards must make this distinction explicit, or the reseller will appear underutilized when in fact its capacity has been fully delegated.

- **Aggregate calculation requires a sibling lookup on every assignment.** Each `AssignPlan` operation reads all siblings of the target tenant to compute the aggregate. This is a bounded query (typical resellers have tens to low hundreds of customers, not thousands) but it scales linearly with sibling count. Caching the aggregate per parent is possible but introduces invalidation complexity disproportionate to the gain at this scale.

- **Move operations re-validate per-limit but not aggregate.** When a tenant is moved to a new parent, only the per-limit ceiling is re-checked; the aggregate impact on the new parent is recorded as an audit event but does not block the move. This is consistent with the soft-limit philosophy but means a malicious or careless move can leave a parent's aggregate in a worse state than direct assignment would have.

### When to revisit

- If platform operators report that uncontrolled overbooking is causing operational issues (e.g. resellers exhausting customer-level limits while parent capacity is technically available for direct calls), a soft cap with configurable threshold (e.g. "warn at 100%, reject at 200%") could be added without changing the core model.
- If real-time aggregate visibility becomes important (a reseller dashboard showing live capacity utilization across all customers), a denormalized aggregate counter per reseller maintained by an event consumer in the Usage service could provide it. The cost is the standard event-driven consistency lag, which is acceptable for a dashboard but would not be acceptable for enforcement.
- If a future business model requires hard capacity coupling between parent and child (e.g. a metered plan where parent capacity must be physically accounted for), the enforcement model would need to shift to coupled counters. This is a larger change and should be treated as a new decision rather than an incremental update.
