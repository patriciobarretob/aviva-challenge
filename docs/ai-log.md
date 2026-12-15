# AI log

Running log of what the AI (Claude Code) proposed and what Patricio accepted, changed or discarded. Feeds `AI_USAGE.md`. Only real entries.

## 2026-12-14: review of the original plan and design decisions

### 1. Reconciliation of a create with unknown outcome

- **AI proposed:** pointed out that the original plan ("on unknown outcome, reconcile with provider GET") does not work for create: after a timeout we do not have the provider's order id, and neither provider accepts an external reference. Offered three options: `Unknown` + heuristic match over `GET /Order`, mark `Failed` and document, or retry the create.
- **Patricio:** accepted `Unknown` + heuristic match.
- **Why:** it answers the brief's consistency question directly. Retrying the create was discarded because it could duplicate orders at the provider.

### 2. Order state machine (changed)

- **AI proposed:** an intermediate state machine (`Creating`, `Created`, `Paid`, `Cancelled`, `Failed`, plus `Unknown`), with pay and cancel changing local state only after provider confirmation.
- **Patricio changed it:** `Unknown` only for create; pay/cancel return 502/503 and keep the order as it was when the provider does not answer, and retrying is safe because they are idempotent; reading the detail of an order in `Creating` or `Unknown` triggers reconciliation with the provider. This removes `CancelPending` from the original decision in `CLAUDE.md`.
- **Why:** pay and cancel already know the provider id, so a retry solves what a pending state would solve, with fewer states to test and defend. Reconciling on read avoids a background job.

### 3. Plan restructured into phases (changed)

- **AI proposed:** a step list where each step had its own mini plan and OK.
- **Patricio changed it:** split the work into phases. Before implementing each phase, write the unit tests and integration tests (where they apply) for what it builds. After implementing, the tests must pass before continuing, and he reviews the code at the end of each phase before the next one starts.
- **Why:** he wants a hard gate between phases and a review point to request changes.

### 4. .NET version (changed from the original plan)

- **AI proposed:** the original plan said ASP.NET Core 8. When checking the environment the AI found only the .NET 11 SDK installed, and noted that .NET 8 is out of support since November 2026. It offered .NET 10 LTS, .NET 11 or .NET 8.
- **Patricio:** chose .NET 10 LTS.
- **Why:** supported LTS, and the easiest choice to defend. .NET 11 was installed but is STS.

### 5. Provider API key not available yet

- **AI proposed:** move ahead with the domain (phase 2) and the API with fake providers (phase 3), which do not need the key, and write `scripts/probe.sh` now. Only the adapters (phase 4) are blocked. If the key never arrives, build the adapters from the swagger and document that they were not validated against the real providers.
- **Patricio:** accepted.

### 6. Phase 2 mini plan (accepted)

- **AI proposed:** fee rules as one `IFeePolicy` per provider in the Domain project, so a new provider means its adapter + its fee policy + one DI line (two classes, not one as the original plan said). Errors as domain exceptions mapped to HTTP codes later, instead of a `Result<T>` type. `Money` as a static rounding helper instead of a value object. xUnit with plain `Assert`, no FluentAssertions (commercial license since v8).
- **Patricio:** approved as proposed.

### 7. Phase 2 execution notes

- The .NET 10 SDK was not installed yet. The AI built with the .NET 11 SDK (it can target `net10.0`) and ran the tests with `DOTNET_ROLL_FORWARD=Major` (env var only, nothing in the repo) so the tests run on the 11 runtime. The gate has to be repeated on the real .NET 10 runtime once it is installed.
- All 123 tests passed on the first run, so the AI checked that they catch real mistakes by breaking the code on purpose, one change at a time: tier edge 1500 made exclusive (2 tests fail), tie going to the last provider (1 fails), banker's rounding (4 fail). Each change was reverted.

### 8. Review of the phase 2 code: the AI's `Order` leaked mutable lists (corrected)

- **AI wrote:** `Order` copied products, fees and taxes with `ToArray()` and exposed them as `IReadOnlyList<T>`. The copy protected against changes to the caller's array, but the exposed object was still an array: `((IList<Product>)order.Products)[0] = ...` changed a product and left `Amount` out of date.
- **Found by:** a code review Patricio brought back after reading phase 2 (source: TODO, Patricio to confirm). The same review suggested validating null product lists, which would otherwise end in a `NullReferenceException` (a 500) instead of a 400.
- **Fixed:** tests first (4 failed for the right reason), then the collections are copied and wrapped with `AsReadOnly()`, so a cast cannot write through them. Null products or a null entry throw `InvalidOrderException` (user input, will be 400). Null fees or taxes throw `ArgumentNullException` (they come from our adapters, so it would be our bug).
- **Lesson:** "read only" in the property type is not the same as read only in the object. The AI generated code that compiled, looked right and passed its own tests; it needed a reviewer reading the invariant (`Amount` = sum of products) to see the hole.

### 9. Language of code comments (changed)

- **AI wrote:** all code comments in English, following the original rule in `CLAUDE.md`.
- **Patricio changed it:** comments in files and functions (XML doc, inline, script) in Spanish. Identifiers, exception messages, commits and docs stay in English.
- **Why:** his preference; reason not recorded (TODO, Patricio can add it).

### 10. Phase 3 shape (changed)

- **AI proposed:** Minimal APIs for the endpoints; payload with name and price as in the brief; split phase 3 in 3a (Application) and 3b (API).
- **Patricio:** chose **Controllers** instead of Minimal APIs. Accepted the payload and the split.

### 11. Reconciliation without a time window (AI correction to its own plan)

- **AI found** while writing the phase 3a plan: the swagger's `GET /Order` returns `OrderModel`, which has no creation date, so the earlier plan ("match on method, amount, products and a time window") could not work. Proposed matching on method and products only, skipping linked ids; leaving amount out until the spike tells whether it includes fees.
- **Patricio:** approved with the 3a plan.

### 12. Phase 3a execution notes

- Choices the AI made inside the approved plan, flagged for review: any create error other than a 4xx leaves the order `Unknown` (not only timeouts); the shared creation ignores the request's cancellation token; reconciliations are serialized with one lock so two `Unknown` orders cannot link the same provider order.
- All new tests passed on the first full run, so the AI broke three behaviors on purpose: failed factory keeps the key (1 test fails), no pre-check before pay (1 fails), matcher ignores linked ids (2 fail). Reverted, rebuilt, and ran the suite 5 more times to check the concurrency tests are not flaky.

### 13. Review of phase 3a: reconciliation could link a provider order to two local orders (corrected)

- **AI wrote:** a global `_reconcileLock` and stated (entry 12) that it prevents two `Unknown` orders from linking the same provider order. True between reconciliations, but the create path does not take that lock.
- **Found by:** a second code review Patricio brought back (source: TODO). Scenario: B's create is in flight, the provider already stored it, B has no `ProviderOrderId` yet; reading A's detail lists the provider orders, sees B's as unlinked and links A to it. Then B's response arrives and both point to the same provider id.
- **AI proposed two fixes:** (A) defer reconciliation when a create with the same payload is in flight, relying on reading local state after the provider list; (B) one lock per provider shared by create and reconcile.
- **Patricio chose A.** B would serialize every create to a provider.
- **Fixed:** a concurrency test that reproduces the scenario failed first for the right reason (A became `Created` with B's provider id). The matcher now takes the in-flight local orders and returns `Deferred`; matcher tests cover deferred, other payload not blocking, and no match still `None`. Suite run 5 times, no flakiness.
- **Lesson:** a lock only protects the code paths that take it. The AI's claim in its own log was broader than what the code did.

### 14. Review of the plan against external tips (partly changed)

- Patricio brought a list of tips for the challenge. The AI checked them against the plan: most were already covered (adapters per provider, fee rules per provider, boundary tests, decimal, key in env, small commits, state machine, idempotency, no retry on create).
- **New decision, cheapest provider down:** the AI recommended no fallback (fail, and mark `Failed` when the request was never sent). **Patricio chose** fallback to the next cheapest provider only when the request was never sent.
- **Skeleton early:** the AI recommended moving docker compose and `run.sh` right after phase 3b. **Patricio kept them in phase 6.**
- **Phase 4 split:** accepted as recommended (4a adapters, happy path end to end; 4b resilience).
- **Probe:** added a check for whether create accepts our own reference, as the tips suggest.
- **Fallback implemented** (plan approved): 15 new tests failed first against stub signatures; the 2 "no fallback after timeout / rejection" tests already passed and stay as regression guards. Mutation check: fallback even after a timeout makes 6 tests fail, ranking most expensive first makes 7 fail. The first mutation attempt did not compile (C# rejects a constant `when (true)` filter), so it was rewritten with a non-constant always-true filter.

### 16. Phase 3b: API and integration tests (plan approved as proposed)

- **AI proposed:** an order failure reason so the API can answer 502 (provider rejected) or 503 (no provider reached) on create, ProblemDetails from one exception handler, a 100 character cap on `Idempotency-Key`, nullable `paymentMode` with `[Required]` and text-only enums. Patricio approved the plan without changes.
- **Execution notes:** 25 of 27 integration tests failed first (the 2 that passed were `/health` and the 404 for a missing id, which ASP.NET Core already gave). Mutation check: accepting enums as numbers, answering 201 for an `Unknown` create, and a non-nullable `paymentMode` each make 1 test fail. A manual run of the API showed create returns 500 while no real provider is registered; this is expected until phase 4a.

### 17. Phase 4a: real providers and adapters

- **Probe finding:** both providers echo the API key in `createdBy` on create. The first probe run printed it into a local scratch file; it was redacted right away and never committed. AI changed `probe.sh` to redact it, and the adapters never map `createdBy` or put response bodies in exceptions (there is a test for that).
- **Finding that broke an assumption:** unknown ids return 500 `"Order not found"`, not 404. AI proposed two options: treat it like any 500, or recognize the message text. AI recommended the first; Patricio chose it.
- **Execution notes:** 45 adapter tests failed first against signature stubs. One stayed red after the first implementation: a `null` orderId escaped untranslated because mapping ran outside the translated read. Fixed by mapping inside it. Mutation check: connection refused counted as sent (1 test fails), 500 treated as a rejection (2 fail), taxes not rounded (2 fail). End to end run against both real providers: create, idempotent repeat, pay, cancel, 409 and detail all behaved as designed; the key did not appear in the API log.

### 18. Review of phase 4a: missing provider status read as Pending (corrected)

- **Found in review** (Source: TODO, Patricio): the DTO `status` was a non-nullable enum, so a 200 without `status` became `None`, and the adapter mapped `None` to `Pending`. A paid order could stay `Created` with `stale: false`.
- **Fix:** `status` is nullable; missing or `None` throws inside the translated read, so it surfaces as "unavailable, request sent". One test per adapter, plus a service test with the real adapter over a stub: a create answered without `status` stays `Unknown`, the detail stays `stale` while the list has no `status`, and it reconciles once the provider answers properly.
- **AI proposed, Patricio changed:** for an explicit `"None"`, AI recommended keeping it as `Pending` (it is a value in the swagger). Patricio chose to treat it as unreadable too: it is the enum's default value, the probe never showed it, and a loud failure (`Unknown`, `stale`) is better than a silent divergence. The test that pinned `None` as `Pending` was removed.

### 19. Phase 4b: resilience (plan approved as proposed)

- **AI proposed:** one pipeline per provider (total timeout, retry without POST, circuit breaker, attempt timeout), open circuit mapped to "not sent" so it feeds the fallback, and starting values documented as not measured. Patricio approved without changes.
- **Execution notes:** 10 resilience tests failed first. After implementing, 5 still failed: with the test circuit opening after 2 failures, a GET's third attempt was rejected by the circuit and reported "not sent" although two attempts had been sent. AI kept the behavior (only create reads `RequestSent`, and create never retries), documented the nuance, and split the test options into a lazy circuit for retry tests and an eager one for circuit tests. The 4 integration tests over the real adapters were written after the pipeline and passed at once, so they were checked by mutation: retrying POST (1 integration + 3 unit fail), only 1 retry (1 + 5 fail), open circuit reported as sent (2 unit fail).

### 20. Phase 5: frontend (plan approved, UI in Spanish)

- **AI proposed:** two screens with Mantine, one idempotency key per payload, inline messages from one status map, no quantities and no fee preview. Patricio approved and chose Spanish for the UI (AI's recommendation).
- **Execution notes:** 27 tests failed first against stubs. Mutation check: a new key on every attempt, keeping the key after a success, and showing actions on non-created orders each make 1 test fail. The double-click guard mutation survived: in the UI test the button is already disabled before the second click. AI added a hook test that calls submit twice in the same tick; the mutation then fails it.
- **Found in the manual run (browser, real providers):** the preview server could not read `.env` from its sandbox, and the API refused to start without the key (the phase 4a check working). A dev proxy 502 on the catalog showed "the provider rejected the operation"; load errors now have their own message, with tests. On mobile the products table scrolled sideways and the header title wrapped; fixed. Created a Card order (PagaFacil, fee 34.21) and a Transfer order (CazaPagos, fee 29.00, IVA 221.85), paid one, cancelled the other, opened the detail.

### 21. Review of phase 5: replayed order shown with the wrong message (corrected)

- **Found in review** (Source: TODO, Patricio): a replay can return a `Paid` or `Cancelled` order with 201, and the products screen showed anything that was not `Created` as "the provider did not confirm in time".
- **Fix:** one message per status in a `switch`; `Paid`/`Cancelled` say the order already existed and no new one was created. Tests per status failed first for `Paid` and `Cancelled`.
- **AI corrected itself:** the first version claimed in a comment that a missing case would not compile. Checking it (removing the `Failed` case) showed it did compile, because a React component may return `undefined`. Adding the `ReactElement` return type made a missing case a compile error (TS2366), checked the same way.

### 22. Phase 5b: redesign with fee preview

- **Patricio asked** for a more advanced and intuitive UI, using the design guidance available to the AI. He called it phase 6; AI pointed out that phase 6 is delivery in the plan and proposed 5b, with delivery after.
- **AI proposed** two scopes: UI only, or UI plus a quote endpoint so the customer sees provider and fee before creating (without copying the fee table into the frontend). Patricio chose the preview.
- **Execution notes:** backend first: 7 tests failed against a stub, then the endpoint (commit apart). Then 9 frontend tests failed first (preview, 422 blocks create, remove from summary, new order, cancel confirmation, filters, search). Mutation check: letting a 422 quote keep the button enabled fails 1 test; cancelling without the confirmation fails 3.
- **Found in the browser run:** the chosen payment method card did not look selected; dark mode showed light filter tiles because CSS `light-dark()` does not follow Mantine's color scheme attribute; on phones the summary was far below the catalog. Fixed with a filled selected state, variables keyed on `data-mantine-color-scheme`, two catalog columns and a bottom bar.

### 23. Phase 6: delivery (plan approved as proposed)

- **AI proposed:** Docker images for API and web, nginx as the single origin, compose with a healthcheck, `run.sh` as fallback, `.env.example`, a smoke script that by default creates nothing at the providers, and the README. Patricio approved without changes.
- **Execution notes:** both images built on the first try; smoke passed against docker compose (including one real cash order with `--create`) and against `run.sh`. Key checked absent from image history, image config, container logs and the run.sh log. Full suites with the key: 291 unit, 50 integration, 43 frontend.
- **Left to Patricio:** `DECISIONS.md`, `AI_USAGE.md` (the README links to them) and `TIME.md`.

### 24. Clear the selection after creating (Patricio's request)

- **Patricio asked** to reset the selected products after an order is created.
- **AI proposed** to tie it to the key rule: clear only when the server has an order (201, 202), keep it after a network error or a failed order so a retry repeats the same payload, keep the payment method, and remove the now useless "Nueva orden" button. Patricio approved.
- **Execution notes:** 4 tests failed first; the 2 "keeps the products" tests already passed (they guard what must not change). Mutation: clearing on every result fails 3 tests.

### 15. Other choices (accepted as recommended)

- Order list from the local store, detail refreshes from the provider.
- Store and show the provider's fees; local rules only choose the provider.
- Compare rounded fees for selection, tie broken by registration order.
- Keep the 4-project structure.
- Mantine as the UI component library.
- Sequential `int` as internal `OrderId`.
- `docker compose` + `run.sh` for delivery.
- Spike against the real providers before writing the domain.
