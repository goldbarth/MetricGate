# Engineering Note: AI-Assisted Development

**Date:** 2026-06-01  
**Status:** Accepted  
**Category:** Process / methodology (not an architecture decision — deliberately kept out of the numbered ADR series)

---

## Context

MetricGate was built solo, part-time, with AI assistance (Claude Code) as the primary implementation aid. Development was interleaved with job applications, company research, and coursework, so calendar time tells you nothing about effort.

The scope and issue docs originally carried calendar estimates — "12 weeks", per-phase week ranges ("Week 1–3"). These turned out to be meaningless: a planned "two-week phase" routinely landed in a single focused session. Rather than silently delete the estimates and leave a credibility gap ("how long did this *actually* take?"), this note documents the real effort, how it was measured, and the trade-off the speedup carries.

The honesty problem is specific: an AI-assisted timeline looks implausibly fast next to conventional solo estimates. Left unexplained, that invites two wrong readings — either the project is trivial, or the numbers are inflated. Neither is true. This note exists to make the accounting verifiable and to name what the speed costs.

---

## Decision

1. **Drop calendar estimates from planning docs.** Wall-clock weeks mix idle gaps (job search, courses) with dense work bursts and carry no signal. Removed from `scope-v1-en.md`, `scope-v1-de.md`, `metricgate-issues.md`.

2. **Account effort by commit-timestamp delta, not calendar.** The only ground-truth signal is the git history. Focused time per working day ≈ first-commit-to-last-commit span. This is a *proxy* (it includes breaks), reported as such — not invented precision.

3. **State the without-AI baseline explicitly** so the speedup is honest rather than hidden.

4. **Name the trade-off** (below). The note is not a victory lap; the speed has a real cost in hands-on depth.

---

## Evaluation

### Measured effort (commit-timestamp deltas)

9 working sessions, calendar span 2026-05-05 → 2026-06-01 (~4 weeks, part-time):

| Date | Commits | Span (first → last) | ~Focused |
|---|---|---|---|
| 2026-05-05 | 4 | 15:45 → 17:57 | 2.2 h |
| 2026-05-06 | 1 | single commit | ~0.3 h |
| 2026-05-07 | 7 | 09:52 → 12:05 | 2.2 h |
| 2026-05-21 | 16 | 10:25 → 19:36 | ~7 h (incl. breaks) |
| 2026-05-22 | 9 | 10:53 → 16:50 | 6.0 h |
| 2026-05-26 | 8 | 14:27 → 19:55 | 5.5 h |
| 2026-05-27 | 7 | 11:13 → 12:56 | 1.7 h |
| 2026-05-29 | 8 | 12:59 → 14:49 | 1.8 h |
| 2026-06-01 | 4 | 12:26 → 14:31 | 2.1 h |

Raw span sum ≈ 31 h; honest focused total **≈ 30 h** (the 05-21 long day includes breaks).

### Comparison

| | Estimate | Basis |
|---|---|---|
| Without AI assistance | ~250–400 h | 62 issues at conventional solo pace (setup/docs ~1–2 h, feature + tests ~4–8 h, ADRs ~1–2 h) → avg ~4–6 h/issue |
| With AI assistance (measured) | ~30 h focused | commit-timestamp deltas across 9 sessions |
| **Speedup** | **~8–13×** | raw build time only |

### Pattern observed

Work happens in **dense bursts on single days**, not spread across calendar weeks. Whole "two-week phases" from the original plan collapsed into one ~6 h session (e.g. the entire Enforcement service + caching layer, 9 issues, on 2026-05-22). Gaps between burst days are availability gaps (job search, coursework), not development time.

---

## Trade-offs

**The speedup is raw build time, not learning time.** This is the central honest caveat.

- **Cost — less low-level repetition.** Generating wiring-level implementations quickly means fewer reps of the keystroke-level technical depth — the muscle memory you build by typing boilerplate, fighting the compiler, and debugging your own mistakes. That hands-on depth is genuinely thinner than it would be after 300 h of manual work.

- **Compensation — effort shifts upward.** The time that *isn't* spent typing goes into understanding and validating **design patterns and high-level architecture**: reading generated code critically, writing the ADRs (001–009), owning the system-design decisions (service boundaries, cache invalidation under cascade, counter strategy, idempotency) rather than the keystroke-level ones. The review and architecture burden is *higher* per unit of code, not lower.

- **Net.** AI compresses the *typing*, not the *thinking*. The engineering value moved from low-level implementation toward architecture, review, and decision-making. The risk to manage is accepting generated code without understanding it; the mitigation is the ADR discipline and critical review that the saved time funds.

---

## Consequences

- Planning docs carry **no calendar estimates**; effort is accounted by commit-delta in the README "Effort accounting" section, which links here.
- Future effort is planned in **focused sessions**, not weeks ("one Enforcement-sized chunk ≈ one ~6 h session").
- The trade-off is accepted knowingly: deliberate, ongoing investment in architecture understanding (ADRs, design-pattern study, code review) compensates for thinner low-level repetition.
- This note is **process documentation**, not an architecture ADR, and is intentionally filed outside `docs/adrs/` to keep the numbered series pure-architecture.
