# Decision notes

## Decisions taken on 2026-12-14

### Order states

- Set: `Creating`, `Created`, `Paid`, `Cancelled`, `Failed`, `Unknown`.
- `Unknown` exists only for create: the provider call ended without a clear answer (timeout, network error, 5xx, open circuit).
- Terminal: `Paid`, `Cancelled`, `Failed`.
- Same transition twice returns the current state (idempotent). Cancel on `Paid`, pay on `Cancelled`, and pay or cancel on `Creating`, `Unknown` or `Failed` return 409.
- **Change from the original plan:** the first plan had `CancelPending` (cancel locally first, confirm later). Replaced with "local state changes only after the provider confirms". Reasons:
  - The brief asks what happens if you cancel locally and the provider does not respond. With this rule we never cancel locally without the provider, so that case cannot leave the two sides disagreeing.
  - Pay and cancel already have the provider id, so a failed call can simply be retried. Pending states would add more states to test and a reconciliation path for something a retry already solves.
  - Cost: the user sees a 502/503 and has to retry, instead of seeing "cancel pending".

### Create and consistency

- Persist the order as `Creating` (with the chosen provider) before calling the provider, so there is always a local trace.
- Provider OK: `Created` + `ProviderOrderId`. Provider 4xx: `Failed` (it rejected the order, nothing was created). Timeout, network error, 5xx or open circuit: `Unknown` (it may or may not have created it).
- Create with outcome `Unknown` returns 202 with the order. A retry with the same `Idempotency-Key` returns that same order.
- Never retry the POST create: the providers have no idempotency key, so a retry could create two orders.
- With in-memory storage, a crash of our process loses everything anyway. So the realistic "provider created it but we did not register it" case is an exception or timeout between the provider call and the local update, which is what `Unknown` covers.

### Reconciliation (create only)

- Problem: if the create times out we do not have the provider's order id, and neither provider accepts an external reference in the create payload. So "reconcile with GET /Order/{id}" is not possible for create.
- Approach: when the detail of an order in `Creating` or `Unknown` is read, call the provider's `GET /Order` and look for a match on method and products (name and price, any order), skipping provider ids already linked to another local order.
- Changed in phase 3a: the first idea also used amount and a time window. Per the swagger, `GET /Order` returns `OrderModel`, which has no creation date, so there is no time window. Amount is left out because it is derived from the products and we do not know yet if the provider's amount includes fees.
- Reconciliations run one at a time, so two `Unknown` orders with the same payload cannot both link the same provider order.
- Race with a create in flight (found in review): order B with the same payload can already exist at the provider while its create response has not arrived, so B has no `ProviderOrderId` yet. Without care, reconciling A would link A to B's provider order. Fix: the local state is read after the provider list, and if a create with the same payload is still `Creating`, the result is `Deferred` (A stays `Unknown`, retried on the next read). Rejected alternative: one lock per provider shared by create and reconcile; simpler, but it would serialize every create to that provider.
  - One match: link it, take its status.
  - Zero: `Failed`.
  - Several: stay `Unknown`, log it.
- This is a heuristic. Two identical orders can be ambiguous, and the provider sandbox is probably shared by other candidates, so "several" may be common. That is why "several" does not guess.
- With more time: a background job reconciling instead of on read, and asking providers for an external reference field.

### Create details (phase 3a)

- Any provider error other than a 4xx rejection leaves the order `Unknown`, not only timeouts: for example a 200 whose body we cannot read means the provider probably created it. Only a 4xx is a definite "no" (`Failed`).
- Validation errors (no products, no provider for the method) happen before anything is saved and free the `Idempotency-Key`, so the client can fix the payload and reuse it.
- Once an order is saved, the create never throws, so the key stays bound to that order: a retry returns it instead of creating another one.
- A retry with the same key returns the order as it is now (for example already paid), not a copy of the first response.
- The shared creation does not use the request's cancellation token: if the first client disconnects, other requests with the same key still get the result.
- Each order has its own async lock. The create holds it while calling the provider, so a detail read cannot reconcile an order whose create is still in flight.

### Cheapest provider down: fallback only if the request was never sent (decided 2026-12-14)

- If the cheapest provider cannot be reached and we know the request never left (circuit open, connection refused, DNS failure), try the next cheapest provider that supports the method.
- After a timeout or a 5xx, never: the first provider may have created the order, and creating it again elsewhere would duplicate it. Those stay `Unknown`.
- If no provider can be reached, the order is `Failed`: it surely does not exist anywhere.
- Trade-off: the customer pays the more expensive provider's fee without being asked. In practice only Card has two providers (PagaFacil 1% vs CazaPagos tiers).
- The order records the provider actually used, and its fees are that provider's.
- How: the selector returns the full ranking (`RankByFee`, stable sort so ties keep registration order). The create walks it and only moves on when `ProviderUnavailableException.RequestSent` is false. The order is saved once, in `Creating`, and `ReassignProvider` (only allowed in `Creating`) switches it to the next provider. The adapters (phase 4) decide `RequestSent`: false for open circuit, connection refused and DNS failure; true for timeouts and 5xx.

### Reads

- List from the local store: fast and does not break when a provider is down.
- Detail calls the provider's GET and updates the local status if it differs. If the provider is down, return local data marked as not verified.
- This is how "all operations are propagated to the provider" is read for get/list.

### Fees

- Local fee rules (the brief's table) decide which provider gets the order.
- The order stores and shows the fees the provider returned, because that is what it actually charges.
- If they differ from the local calculation, log a warning.
- CazaPagos `Quote` is used only as a cross check in an opt-in integration test.

### Provider selection

- Compare fees rounded to 2 decimals (`MidpointRounding.AwayFromZero`), because that is what the customer would pay.
- Tie: fixed registration order, deterministic and tested. Example: Card for 0.01 is 0.00 at both providers.
- In practice only Card has a real choice: Cash only exists at PagaFacil, Transfer only at CazaPagos. PagaFacil wins Card up to 5000, CazaPagos above 5000.
- Tier edges: "between 0 and 1500" includes 1500 because the next tier says "greater than 1500". Same for 500, 1000, 5000.
- Tiers are non monotonic at the edges (CazaPagos Card: fee at 1500 is higher than at 1500.01). Expected from the table, tested.

### Ids

- Internal `OrderId` is a sequential `int` (like the brief's example), generated with `Interlocked.Increment`.
- Provider id kept as `ProviderOrderId` (string, because PagaFacil uses uuid and CazaPagos a free string).

### Idempotency

- `Idempotency-Key` header required on create (400 if missing).
- Same key + same payload: original order. Same key + different payload: 409.
- Concurrent requests with the same key share one execution (`ConcurrentDictionary<string, Lazy<Task<...>>>`).
- Frontend: one key per intended order, reused on retries, renewed after a success. Button disabled while sending.

### API shape (phase 3b)

- Routes under `/api`: `GET /api/products`, `POST /api/orders`, `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders/{id}/pay`, `POST /api/orders/{id}/cancel`, plus `GET /health`.
- Create answers by the order's state: 201 `Created`, 202 `Unknown` (reconciled on detail), 502 when the provider rejected it, 503 when no provider could be reached. The 502/503 body is ProblemDetails with `orderId` and `failureReason`, so the client can still open the failed order.
- The order records why it failed (`ProviderRejected`, `NoProviderReached`, `NotFoundAtProvider`); the API uses it to pick 502 or 503.
- Errors: one `IExceptionHandler` maps domain and provider exceptions to ProblemDetails (400, 409, 422, 502, 503). Controllers have no try/catch.
- `Idempotency-Key` missing or longer than 100 characters is 400. The limit stops anyone filling the in-memory store with huge keys.
- `paymentMode` is nullable plus `[Required]`, and enums are read as text only. Otherwise a missing field would silently become `Cash` (the enum's 0) and `"paymentMode": 1` would be accepted.
- The list never calls providers; `stale` only appears in the detail.
- Until phase 4a registers real providers, the running API answers `/health` and `/api/products`, but creating an order returns 500 (no provider registered). Only the integration tests, with fake providers, exercise the order flow.

### Provider adapters (phase 4a)

- One shared `ProviderHttpClient` sends the requests and translates failures; each adapter only maps its contract.
  - 2xx: ok. 404 on `GET /Order/{id}`: null (kept for a provider that answers 404 properly).
  - Other 4xx, including 401/403: `ProviderRejectedException`. Never retried.
  - 5xx, 408, 429, timeout, broken connection, unreadable 2xx: `ProviderUnavailableException`, request sent.
  - Connection refused or DNS failure: `ProviderUnavailableException`, request **not** sent (allows the create fallback).
  - The caller's own cancellation is not translated.
- **The providers' 500 "Order not found" is treated like any 500** (Patricio's choice, as recommended): no parsing of error message text that is not in the contract. A lost order shows as stale in the detail, and pay or cancel answers 503.
- Exceptions and logs never carry a response body, because the create response contains the API key.
- A missing `status`, or `"None"`, makes the response unreadable (changed after Patricio's review). `None` is the default value of the provider's enum, what comes out when it was never assigned; the probe never showed it (new orders arrive as `Pending`). Reading it as `Pending` could leave a paid order `Created` with `stale: false`. Revisit if a provider really uses `None`.
  - Consequences: the detail of that order is `stale`; a create answered without `status` stays `Unknown`; and since reconciliation reads the whole `GET /Order`, one order without `status` in that list blocks reconciliation for that provider until it answers properly (the order stays `Unknown`, the detail stays `stale`). Loud rather than silent. Mention it in the README.
- Provider amounts are `double` in the DTOs and become `decimal` rounded to 2 decimals in the adapter. The provider's `amount` and `createdBy` are not mapped.
- Adapters are singletons that ask `IHttpClientFactory` for a client per call, so connection pooling and DNS refresh stay with the factory.
- `PROVIDER_API_KEY` missing: the API does not start. Every call would end in a 401, so failing at startup is clearer.
- Real provider tests are opt-in: they skip without `PROVIDER_API_KEY` and create real orders. Run with `set -a; . ./.env; set +a; dotnet test`.

### Resilience (phase 4b)

- `Microsoft.Extensions.Http.Resilience` (Polly v8). One pipeline per provider, registered by `AddProviderHttpClient`, which the app and the tests both use.
- Order, outside in: total timeout (15 s), retry, circuit breaker, attempt timeout (5 s).
- Retry: up to 2, exponential backoff with jitter from 200 ms, `Retry-After` respected. Transient only (network error, attempt timeout, 5xx, 408, 429); never another 4xx. **Never a POST** (`DisableFor(HttpMethod.Post)`): create has no idempotency key at the provider, and Quote is not worth it. GET and PUT are retried because the probe showed repeated pay/cancel return 200.
- A POST with connection refused is also not retried, even though it would be safe. The fallback to the next provider already covers it, and "POST never" is one rule instead of a rule with an exception.
- Circuit breaker: opens at 50% failures over 30 s with at least 10 requests, stays open 15 s. One circuit per provider for all its operations (that is why it is one pipeline with a retry predicate, not two clients). Only transient failures count; a 4xx does not open it.
- An open circuit becomes `ProviderUnavailableException(requestSent: false)`, which feeds the create fallback. A pipeline timeout becomes `requestSent: true`.
- Known nuance: in a GET or PUT the circuit can open between retries that were already sent, and that call reports `requestSent: false`. Only create reads `RequestSent`, and create is never retried, so for create it is exact. Fixing it for GET/PUT would need a handler that tracks attempts; not worth it today.
- The numbers are starting values for the latency seen in the probe (0.2 to 0.9 s), in `appsettings.json` under `Providers:Resilience`. They are not measured or tuned under load.

### Frontend (phase 5)

- React 19 + Vite + TypeScript + Mantine 9 + react-router, in `web/`. UI text in Spanish (Patricio's choice: the users are in Mexico and the catalog is in Spanish); types and API stay in English.
- Two screens, as the brief asks: products (catalog with checkboxes, payment method, total, create) and orders (grid with detail, pay, cancel, new order, refresh). Pay is included because the API supports it.
- Idempotency key: one key per payload until the server has an order for it. Same payload retried after a network error or a 500 reuses the key; a changed selection gets a new key; a response that carries an order (201, 202, or 502/503 with `orderId`) discards it. The button is disabled while sending, and a ref blocks a second submit that arrives before React re-renders.
- Pay and cancel change the row only with the API's answer, which already waited for the provider.
- The detail modal calls `GET /api/orders/{id}` (which refreshes or reconciles) and updates the row with the result. A `stale` detail shows a warning that the data is not verified.
- Error messages come from one map by status code. Loading the catalog or the list never calls a provider, so a load failure says "could not load" instead of blaming a provider (found in the manual run: a dev proxy 502 showed "the provider rejected the operation").
- Out of scope on purpose: quantities per product.
- **Fee preview (phase 5b, Patricio's choice "con vista previa").** `POST /api/orders/quote` takes the same body as create, validates it the same way (400, 422) and returns the amount, the provider create would choose, its fee and the full ranking, from `ProviderSelector.RankByFee`. It creates nothing, calls no provider and needs no Idempotency-Key. The fee table is not duplicated in the frontend. It is an estimate: the order can end at another provider (fallback) and stores the fees the provider actually returned; the UI says so. A 422 on the quote disables the create button.
- **Selection after create (Patricio's request).** When the server has an order (201 or 202), the selected products are cleared and the payment method stays; the result message stays until the next product is picked. Without an order (network error, 500) or with a failed one (502/503), the selection stays so the retry sends the same payload and reuses the key. Same rule as the idempotency key. The "Nueva orden" button in the result was removed.
- **Redesign (phase 5b).** Mantine theme: black primary, steel panels, one red accent for money, Inter Tight + Inter, light and dark following the system. Products screen as a checkout: selectable product cards, a summary panel with remove buttons, payment method cards, the preview, total and create; "Nueva orden" clears everything after a result. On narrow screens a bottom bar shows count and total and scrolls to the summary. Orders screen: counters per status that also filter, search by number, cancel asks for confirmation (it cannot be undone), detail in a side drawer (full screen on phones), rows become cards on phones. The accessible roles did not change, so the phase 5 tests still apply.
- Results are shown inline (Alert) instead of toasts: they stay visible and are easier to test.
- **A replay with the same Idempotency-Key returns the original order with its current state, not a snapshot of the create.** The status code follows that state: 201 for `Created`, `Paid` or `Cancelled`, 202 for `Unknown`, 502/503 for `Failed`. Reason: the client retried the same create and gets the same resource. The frontend picks its message from the order's status ("ya estaba registrada y está pagada", no new order was created), with one case per status, checked by the compiler. Answering 200 for replays would be a small change, but the idempotency integration tests would need adjusting; not needed for the challenge.
- Dev: `npm --prefix web run dev` proxies `/api` to `http://localhost:5080` (`API_URL` overrides it). Port 5000 is avoided because macOS uses it for AirPlay.

### Delivery (phase 6)

- `docker compose up --build` is the one command: an API image (sdk:10.0 build, aspnet:10.0 runtime, non-root user, port 8080) and a web image (Node build, nginx). nginx serves the frontend and proxies `/api` and `/health` to the API container, so the browser has one origin and no CORS is needed. The web starts after the API healthcheck passes (bash `/dev/tcp`, the image has no curl).
- The key goes in through `env_file: .env` at run time. `.env` is in `.dockerignore`; checked that the key is not in the image history, image config or container logs.
- Inside Docker the API runs on the real .NET 10 runtime (no roll forward), which also covers the gap of the local machine having only SDK 11.
- `run.sh` is the fallback without Docker (API on 5080, Vite on 5173); it checks `.env` and the key first and stops both processes on exit.
- `scripts/smoke.sh` checks health, web routes, products, list, quote and the missing key 400; `--create` also creates one real cash order and replays its key. Ran against both docker compose and run.sh.
- In-memory storage: restarting the API forgets local orders, which stay at the providers. Documented in the README.

### Runtime

- Target `net10.0` (current LTS, supported until November 2028) instead of .NET 8, which went out of support in November 2026.
- Found while checking the environment: the machine only had the .NET 11 SDK and runtime.

### Structure and delivery (unchanged)

- 4 projects: Domain, Application, Infrastructure, Api, plus unit and integration test projects.
- Frontend: React + Vite + TypeScript + Mantine (Table, Modal, MultiSelect out of the box, to spend the time on behavior instead of CSS).
- `docker compose up` as main path, `run.sh` as fallback.

### Way of working

- Work split in phases. Each phase: tests first (unit, and integration where it applies), then code, then the whole suite must pass, then Patricio reviews before the next phase.

## Findings from the real providers (phase 1)

### 2026-12-14, without key (`scripts/probe.sh --no-key`)

- Both hosts are reachable. `GET /Order` without the header returns `401` with body `{"message": "Missing ApiKey"}`.
- Latency without key: 0.2 to 0.5 s. This does not measure the app's cold start, since the key check may answer before the app does any work.
- Implication: a 401 means our configuration is wrong (missing or bad key). It is a 4xx, so it is never retried. The API should log it clearly and answer 502, not blame the user.

### 2026-12-14, with key (`scripts/probe.sh`)

Security

- **Both providers echo the API key back in `createdBy` on the create response.** `GET /Order` and `GET /Order/{id}` do not include it. Consequences: the adapters never map `createdBy`, never log raw response bodies, and `probe.sh` now replaces the key with `<redacted>` before printing. The first probe run printed it to a local scratch file only (not committed, not shared); it was redacted right after.

Create

- New orders start as `Pending` at both providers. Enums travel as text (`"Cash"`, `"CreditCard"`).
- `amount` is not the sum of products. PagaFacil: products + fees. CazaPagos create: products + fees + taxes, but `GET` and the list return products + fees for the same order. We never use the provider's `amount`; ours is the sum of products.
- Fee name is `"Sales Commision"` (sic) at both.
- CazaPagos adds `IVA` = 15% of (products + fee), in create, get, list and Quote.
- Neither provider validates products: an empty list and a price of 0 are accepted. Our own validation is the only guard.
- Fees and taxes come with more than 2 decimals (`0.0002`, `22.50015`, `107.625`). The adapters round them to 2 decimals with `AwayFromZero` at the boundary, as with all our money.

Fee table cross check (CazaPagos `Quote`)

- Card at 0.01, 1500, 1500.01, 5000, 5000.01 and Transfer at 0.01, 500, 500.01, 1000, 1000.01 all match the table once rounded. The upper bound of each tier is inclusive (1500 pays 2%, 1500.01 pays 1.5%), which confirms how we read the brief.

Transitions

- Repeated `pay` and repeated `cancel` return 200 at both. Retrying them is safe.
- **The providers do not enforce a state machine.** `cancel` after `pay` returns 200 and the order becomes `Cancelled`; `pay` after `cancel` returns 200 and it becomes `Paid`. Our local check (409 before calling the provider) is the only thing preventing those transitions.

Errors

- Unknown id on `GET /Order/{id}`, `pay` and `cancel`: **500** with `{"message": "Order not found"}` at both, not 404.
- PagaFacil with `Transfer`: 500 `{"message": "Unsupported method: Transfer"}`. CazaPagos with `Cash` or `Card`: 400 (validation error). We never send an unsupported method, because selection only picks providers that support it.
- PagaFacil with a malformed uuid: 400.

Reconciliation

- New orders show up in `GET /Order` right away, with method, products and status, but no date. Matching on method and products works.
- An extra `reference` field on create is accepted and ignored: it is not echoed back and not stored. The reconciliation heuristic stays.

Load

- 20 quick GETs per provider: all 200, no rate limiting seen. Latency 0.2 to 0.9 s, first call about 0.5 s (no noticeable cold start this time).
- The probe created real orders at both providers (named "Probe item").
