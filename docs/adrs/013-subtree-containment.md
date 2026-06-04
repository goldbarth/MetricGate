# ADR-013: Subtree Containment — Shared Rule, Separate Application

**Date:** 2026-06-04 **Status:** Accepted

---

## Context

[ADR-012](012-bff-user-authorization.md) placed user authorization at the BFF: before forwarding a mutating admin action, the BFF checks that the target resource lies within the caller's subtree. The same notion of "within the subtree" also governs the **read** path — when a tenant admin loads their subtree (#174), the BFF must scope the result to the caller's own subtree and not leak a foreign reseller's hierarchy.

So two paths need the same predicate — *is X within caller Y's subtree?* — the read scoping (#174) and the mutation authorization (#176a). The question is how to structure that predicate across the two paths. It is a security-design question, not a refactoring preference, because the predicate **is** the tenant-isolation boundary; how it is shared or duplicated determines how it can fail.

Two principles pull in opposite directions:

- **Single source of truth.** One rule, one implementation, no drift. Two encodings of the same rule can diverge silently, and a divergence in an authorization predicate is a security bug. [ADR-012](012-bff-user-authorization.md)'s own revisit note says: consolidate to one authoritative implementation rather than maintaining two.
- **Isolation of security-critical code.** The mutation check is the more dangerous of the two (a permissive mutation check is a full isolation breach; a permissive read leaks structure but mutates nothing). Security-critical logic should not be coupled to functional logic such that a harmless change to read behavior silently alters authorization.

The tension is real because "shared" is ambiguous. It can mean sharing the rule, or sharing the rule *and the data path* — and only one of those is safe.

---

## Decision

**Share the rule; separate the data acquisition and the application.**

There is exactly one pure containment function — conceptually `isInSubtree(target, callerSubtreeRoot, hierarchy) -> bool` — that encodes the V1 ancestor-chain semantics once. It is stateless, side-effect-free, and knows nothing of HTTP, read, or mutation. Both paths call it. But each path acquires its hierarchy data independently and decides independently what to do with the verdict. The shared unit is the rule, not the data path.

### Option A — Shared, including the data path (rejected)

|               |                                                                                                                                                                                                                                            |
| ------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | Maximally DRY: read and mutation share one fetch and one check, a single code path end to end. Nothing to keep in sync because there is only one of everything.                                                                            |
| **Costs**     | Couples the security verdict to the read path's data sourcing. If the read path later changes how it fetches the subtree — caching, pagination, a performance-driven partial result — the mutation check's data basis silently changes with it. A functional change to read behavior becomes an authorization change. This is exactly the coupling that makes shared security code dangerous. |
| **Verdict**   | Rejected. Sharing the data path means a harmless-looking read optimization can silently weaken the mutation authorization. The thing being shared is the wrong thing.                                                                      |

### Option B — Fully separate, two implementations (rejected for this case)

|               |                                                                                                                                                                                                                              |
| ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | The mutation check is hardened independently; a change to the read path cannot touch it. Each path owns its containment logic end to end.                                                                                   |
| **Costs**     | Two encodings of the same rule. [ADR-012](012-bff-user-authorization.md) names drift between two encodings as a security risk explicitly. Mitigation is test parity, but test parity catches drift after the fact; it does not prevent the second implementation from being subtly wrong from the start. |
| **Verdict**   | Rejected **for this case**, because read and mutation containment are the *same predicate* (target ∈ caller-subtree). Forcing one rule into two implementations manufactures the drift risk that consolidation is meant to avoid. (See "When to revisit" — if the predicates were to differ, this verdict flips.) |

### Option C — Shared rule, separate acquisition and application (chosen)

|               |                                                                                                                                                                                                                                                          |
| ------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Strengths** | Shares exactly what is drift-dangerous (the rule "what does 'in the subtree' mean") and separates exactly what is coupling-dangerous (where the data comes from, what is done with the verdict). One rule means no drift; independent data paths mean a read change cannot alter the mutation verdict. Satisfies [ADR-012](012-bff-user-authorization.md)'s anti-drift guidance and the isolation goal at once. |
| **Costs**     | Slightly more structure than Option A: a deliberate seam between the resolver (data) and the rule (predicate), and a discipline that each path passes its own data into the shared function rather than reaching into a shared fetch.                       |
| **Verdict**   | Chosen. It is the only option that gets both principles instead of trading one for the other.                                                                                                                                                            |

### Implementation of the chosen path

**The rule.** One pure function encodes the V1 ancestor-chain containment semantics. It takes a target node, a subtree root, and hierarchy data, returns a boolean, and has no side effects and no knowledge of transport or caller intent. This is the single place where "in the subtree" is defined.

**The data.** A `SubtreeResolver` (or equivalent) fetches hierarchy data from Plans, the authoritative owner. It is separate from the rule. The read path (#174) calls the resolver and uses the data to render; the mutation check (#176a) calls the resolver and passes the data to the containment function for the 403 decision. The resolver may cache or evolve its fetching strategy without touching the rule, because the rule receives hierarchy as an argument rather than sharing a fetch.

**The application.** Each path applies the verdict in its own context. Read: do not return nodes outside the caller's subtree. Mutation: reject a target outside the caller's subtree with 403 before any Plans write. The verdict is one rule; the consequence of the verdict is path-specific.

**Test strategy.** Because the rule is shared, it is tested **once, exhaustively** — every containment edge: self, direct child, deepest descendant, sibling-outside, ancestor-outside, foreign tree. Because the application is separate, **each path additionally** gets its own tests that it applies the rule and acts correctly on the result: that read does not serve foreign subtrees, and that mutation rejects foreign targets with 403. The rule is tested once; the application is tested per path. This is the concrete form of the test-parity requirement in [ADR-012](012-bff-user-authorization.md): the V1 Plans-handler isolation cases (#15) exist as BFF tests, now split into a shared rule suite plus per-path application suites.

---

## Consequences

### Benefits

- **No drift in the predicate.** One implementation of "in the subtree" means read and mutation can never disagree about the boundary — the failure mode that [ADR-012](012-bff-user-authorization.md) flags is structurally excluded, not merely tested against.

- **No coupling in the data path.** Because the rule receives hierarchy as an argument, a change to how the read path fetches or caches its subtree cannot silently alter the mutation authorization. The dangerous coupling of Option A is absent.

- **Cheaper, stronger tests.** The exhaustive edge-case suite runs once against the pure function. Per-path tests stay small — they verify application, not the rule's correctness — and the security-critical edges are not re-proven in two places where they could be proven inconsistently.

### Trade-offs

- **A discipline, not just a structure.** The separation only holds if every path passes its own data into the shared function rather than reaching into a shared fetch. A future contributor who "simplifies" by having the mutation check reuse the read endpoint's data path reintroduces Option A's coupling. The seam between resolver and rule must be respected, and that respect is a convention the tests do not fully enforce.

- **The rule must stay pure.** If side effects, caching, or transport concerns leak into the containment function, it stops being a safely shareable predicate. Keeping it pure is an ongoing constraint.

### When to revisit

- **The read and mutation predicates diverge.** This decision rests on read containment and mutation containment being the *same* predicate (target ∈ caller-subtree). If the domain ever distinguishes them — e.g., read permitted across the whole subtree but mutation only on direct children — then they are two rules, not one, and Option B (separate implementations) becomes correct. The shared-rule choice is valid precisely as long as the predicate is one.
- **The pure function accumulates concerns.** If containment starts needing per-request state, external lookups, or path-specific branching, the "one pure rule" premise is breaking; reassess whether it is still one rule.
