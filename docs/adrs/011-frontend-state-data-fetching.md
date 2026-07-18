# ADR-011: Frontend State and Data Fetching — Signals/httpResource vs RxJS

**Date:** 2026-07-18 **Status:** Accepted

---

## Context

[ADR-010](010-frontend-auth-bff.md) settled *how the admin frontend authenticates* — a BFF holds the tokens, the browser holds a session cookie. It did not settle *how the Angular client manages state and fetches data*. That is a distinct decision, and the V2 scope flagged it as ADR-worthy while leaving open whether it warranted a standalone record or folded into the scope. The reactivity split took on enough weight in implementation (it shaped every admin view and the demo widget) that it is recorded here.

The client is **Angular 21, zoneless** — change detection is driven by signals, not by `zone.js` monkey-patching. Angular now offers two reactive paradigms that can both express "fetch data and render it": **signals** (with the experimental `httpResource` for HTTP reads) and **RxJS** observables. The question is which paradigm owns which state, in an app that has both a large request/response surface and one genuinely time-dimensioned feature.

Two shapes of state exist in the frontend, and they are not the same problem:

1. **The admin slice — request/response reads keyed on a selection.** The tenant subtree keyed on the viewed root ([#174/#175](../metricgate-v2-issues.md)); the plans of the selected owner tenant (#178); the effective plan and parent ceiling for the selected tenant (#181). Each is a dependent load: a parameter changes, the read re-runs, and the view needs loading and error states. This is the bulk of the frontend.
2. **The demo widget — a history accumulated over time.** The check-path widget (#184) fires requests at the Enforcement `/check` API and (#185) accumulates the results into a live history that visualizes token-bucket refill and fixed-window behavior *across requests over time*. The value here is the sequence and its timing, not a single current response.

---

## Decision

**Signal-first with `httpResource` for the admin slice; RxJS reserved for genuinely time-dimensioned state (the demo widget's request history).** The split follows the nature of the state, not paradigm preference.

### Option A — RxJS everywhere (rejected)

|               |                                                                                                                                                                                                                                                                                                            |
| ------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | One paradigm across the whole app. RxJS is mature, and its operators are powerful for composition. It is the historically idiomatic Angular data-fetching approach, so patterns are well documented.                                                                                                          |
| **Costs**     | For simple parameter-keyed reads it is heavier than the problem: manual subscription and teardown, `async` pipe or hand-rolled signal bridging in a zoneless app, and loading/error state managed by hand. Every dependent read reimplements what `httpResource` gives declaratively — a signal-keyed loader with `isLoading()`/`error()`/`value()` built in. |
| **Verdict**   | Wrong weight for the dominant case. The admin slice is request/response, not stream composition; RxJS everywhere pays stream-machinery cost on reads that do not need it.                                                                                                                                     |

### Option B — Signals everywhere (rejected)

|               |                                                                                                                                                                                                                                                                                                          |
| ------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | One paradigm, and it aligns perfectly with the zoneless change-detection model. No RxJS on the learning surface at all.                                                                                                                                                                                    |
| **Costs**     | Signals model *current value*, not *values over time*. Accumulating a request history with ordering, timing, and windowing is exactly what a stream expresses cleanly (`scan` folding events into a running series); forcing it into `effect`s and manual arrays re-implements stream plumbing, badly, for the one case that is genuinely temporal. |
| **Verdict**   | Wrong tool for the demo widget. The time dimension is the whole point of that feature, and signals are the paradigm that abstracts time away.                                                                                                                                                              |

### Option C — Signals-first, RxJS for time (chosen)

|               |                                                                                                                                                                                                                                                                                                          |
| ------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | Each part uses the tool that fits. `httpResource` gives the admin slice declarative, parameter-keyed reads with first-class loading/error state and zero subscription bookkeeping; RxJS gives the one time-dimensioned feature a real stream. Signal-first matches zoneless change detection, and `toSignal` bridges the single RxJS island back into the signal world so the template stays uniform. |
| **Costs**     | Two paradigms coexist in one app. Contained deliberately: RxJS appears only where state is genuinely time-dimensioned, and the boundary is a written rule rather than a per-case judgment. `httpResource` is still experimental in Angular 21.                                                              |
| **Verdict**   | Chosen. The split is principled, not stylistic — it tracks the shape of the state, and the boundary is small and named.                                                                                                                                                                                    |

### Implementation as realized

**The admin slice is `httpResource`.** Each read is a resource keyed on a signal: the subtree loader re-runs when `viewRoot` changes (#174/#175), the plans loader when the selected owner changes (#178). Parameters are signals, the loader re-runs on change automatically, and `isLoading()`/`error()`/`value()` are consumed directly in the template — a read error surfaces as an error panel (`role="alert"`), a load in flight as a status line, with no manual subscription.

**The demo widget history is RxJS.** Each check is pushed onto a `Subject`; a `merge` of an "append" and a "clear" stream is folded with `scan` into a capped running series, `shareReplay`-buffered so a late subscriber sees the current history (#185). The component reads it back as a signal via `toSignal`, so the RxJS island is invisible to the zoneless template. Plotting the series against the wall-clock instant of each check is what makes refill legible in the gaps between requests — the time axis is the justification for the stream.

**Mutations are a fire-and-await action, not a resource.** Create/move/assign submit to the BFF and return a discriminated result or a mapped `UiError` (#176b/#177/#179); this is neither a resource nor a stream, and is modelled as a plain `async` method with `try/catch`. Backend `ProblemDetails` (RFC 9457) is parsed into form-level and field-level UI state, with every status producing a defined state and no silent failure (#187).

**The boundary is a standing constraint,** documented in `src/Bff/CLAUDE.md`: *"Data fetching is signal-first … Reserve RxJS for genuinely time-dimensioned cases (the demo widget's request history). Don't mix the two for the same job."*

---

## Consequences

### Benefits

- **Each part uses the fitting tool.** Declarative dependent reads with built-in loading/error state for the admin slice; a real stream with `scan`/`shareReplay` for the one temporal feature. Neither pays the other's cost.
- **Signal-first matches zoneless change detection.** Signals are the change-detection trigger, so the whole surface — including the RxJS island, bridged by `toSignal` — renders through one uniform mechanism.
- **Loading and error states are first-class.** `httpResource` exposes them as signals, so the read views did not have to hand-roll state machines for "loading", "error", "empty", "loaded".

### Trade-offs

- **Two paradigms in one codebase.** A reader must know where the boundary is. It is mitigated by keeping RxJS to a single, named case and by writing the rule down, but the cognitive surface is larger than a single-paradigm app.
- **`httpResource` is experimental.** The admin slice depends on an API Angular may still change. Accepted because the slice uses exactly its supported core (a parameter-keyed GET with loading/error), and any breaking change is localized to the resource declarations in the service layer.

### When to revisit

- **`httpResource` is dropped or materially changed before it stabilizes.** Fall back to a thin signal-wrapping fetch helper in the service layer; the components, which only read `value()`/`isLoading()`/`error()`, would be largely unaffected.
- **A second genuinely time-dimensioned feature appears.** Confirm the RxJS boundary still tracks "time" and has not crept into request/response state that `httpResource` should own.
- **Cross-view shared state grows.** If the app needs coordinated state across many views, revisit whether ad-hoc service signals still suffice or a signal store is warranted — a larger decision than this one.
