# kart-cart-service

Cart lifecycle, merge, and expiry (BRD §2.1 item 7) — the last place a customer's intent is
mutable before Order takes over as sole Saga orchestrator. Built strictly against the approved
design docs in `kart-platform/docs/services/kart-cart-service/` (requirement-spec, architecture,
ddd-model, database-design, event-contract, design-decisions, edge-cases, api-contract,
message-bus-manifest, tickets) and `kart-platform/docs/standards/kart-conventions.md`.

## Architecture

- **CQRS, high-throughput read/write split**: PostgreSQL is the strongly-consistent write model
  (`carts`, `cart_line_items`, `cart_outbox_events`) — RLS-scoped, optimistic-concurrency-checked
  (a `version` column surfaced as an HTTP `ETag`/`If-Match`), Transactional-Outbox-backed. A
  **sharded, denormalized MongoDB read model** (`cart_read_model`, sharded on `ownerKey`) is the
  eventually-consistent CQRS query side, kept in sync via the same in-process Outbox-projection
  poller `kart-user-service`/`kart-product-service` already use. A **Redis cache-aside** layer sits
  in front of the Mongo read model for `GET /v1/cart`'s hot path.
  - This is a deliberate **amendment to the originally-approved design** (`database-design.md`'s
    "MongoDB Read Model (CQRS Query Side) — Amendment" section, `requirement-spec.md`'s amended
    Consistency row, `design-decisions.md`'s amended caching decision): the original design used
    Redis write-through directly over PostgreSQL with no Mongo at all, chosen specifically because
    "a user must never see a stale cart." The amendment follows the platform's general
    PostgreSQL-write/MongoDB-read CQRS pattern instead, for read-path horizontal scale-out at this
    service's 100K–1M RPS target. **Every mutating endpoint's own response still returns the
    fresh, just-committed PostgreSQL state directly** (never a cache/projection read) — a caller
    never sees a stale reflection of their own write; only a separate, later `GET` (a different
    session/device, or one landing inside the sub-second projection lag) observes the platform's
    standard eventual-consistency window, the same accepted trade-off every other Kart CQRS
    service already makes.
- **One Outbox, two independent pollers**: `OutboxRelayHostedService` relays the one
  externally-documented event (`CartCheckedOut`) onto RabbitMQ; `ReadModelProjectionHostedService`
  is a separate in-process poller that rebuilds the Mongo document from *current* PostgreSQL state
  for every mutation (including the internal-only `CartMutated` marker, never externally
  published) — see `OutboxEvent`'s doc comment for why there are two independent completion
  markers (`PublishedAt`, `ProjectedAt`) on one row.
- **Messaging**: a config-driven RabbitMQ topology (`contracts/message-bus-manifest.json`),
  declared idempotently at startup and by every hosted service's own reconnect loop. Publishes
  `CartCheckedOut`; consumes `InventoryReservationFailed` (from Inventory, co-consumer with Order)
  and `UserDataErased` (from User Service, ADR-0016, compliance-critical retry/paging tier).
- **Checkout-time stock validation**: a best-effort, fail-open gRPC call to
  `kart-inventory-service`'s `InventoryAvailabilityService.CheckAvailability`, wrapped in a Polly
  timeout + circuit breaker — a UX improvement (surface unavailability earlier), never a gate,
  since Inventory alone enforces the oversell invariant at reservation time.
- **CQRS vertical slices** (MediatR) under `src/Application/Features/`, one per ticket
  (CART-1..CART-9 in `tickets.md`), including the scheduled soft-expiry purge job (CART-9, an
  in-process 24h timer — no external cron dependency).
- **Result/Error pattern** (`Kart.Shared.Domain`) for expected business outcomes (version
  conflicts, the 100-line-item cap, checkout on an empty cart); exceptions are reserved for
  genuine infrastructure failures, translated once by `Kart.Shared.ErrorHandling`'s global
  exception handler — no local try/catch for translation anywhere in this codebase.
- **Row-Level Security**: every pooled PostgreSQL connection issues `SET LOCAL
  app.current_principal`/`app.current_principal_kind` (`CurrentPrincipalConnectionInterceptor`) —
  the same ambient accessor both RLS and this service's audit-actor stamping resolve from.

## Running locally

Requires PostgreSQL, MongoDB (a sharded cluster — `docker-compose.yml` +
`scripts/init-mongo-cluster.sh`), Redis, and RabbitMQ, plus a running `kart-identity-service`
(this service validates Identity-issued JWTs against its `/.well-known/jwks.json`) and
`kart-inventory-service` (checkout-time stock validation gRPC call, fails open if unreachable).

```bash
docker compose up -d
./scripts/init-mongo-cluster.sh
dotnet run --project src/Api/Kart.Cart.Api.csproj
```

Apply the EF Core migration against a real PostgreSQL instance:

```bash
dotnet ef database update --project src/Infrastructure/Kart.Cart.Infrastructure.csproj --startup-project src/Infrastructure/Kart.Cart.Infrastructure.csproj
```

## Testing

```bash
dotnet test KartCartService.sln
```

- **UnitTests**: pure Domain aggregate logic (`Cart`'s invariants — the 100-item cap, sum-on-merge,
  checkout idempotency, availability flagging) plus Application handlers against EF Core InMemory
  with NSubstitute test doubles for cache/read-model/gRPC/audit dependencies.
- **IntegrationTests**: full HTTP pipeline via `WebApplicationFactory<Program>` — PostgreSQL
  swapped for Sqlite in-memory, Redis/MongoDB swapped for in-process fakes (no lightweight
  embedded equivalent exists for either), JWT bearer auth swapped for a header-driven test scheme
  (`X-Test-Sub`/`X-Guest-Session-Id`), and every RabbitMQ-dependent hosted service removed (no
  real broker in this environment).
- **ContractTests**: asserts the vendored `contracts/api-contract.yaml` still defines the expected
  paths/operations, then exercises the same behavior live over HTTP.

## Docker build

Cross-repo-references `kart-shared/src/Kart.Shared.*` (no published NuGet feed exists yet — see
`kart-shared/README.md`), so the build context must be the `kart-commerce` parent directory:

```bash
cd .. && docker build -f kart-cart-service/Dockerfile -t kart-cart-service:latest .
```

## Deployment

`k8s/values.yaml` overrides `kart-infra`'s shared Helm chart (`kart-infra/helm/service-chart`):

```bash
helm install kart-cart-service ../kart-infra/helm/service-chart -f k8s/values.yaml
```
