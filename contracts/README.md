# kart-cart-service contracts

- `api-contract.yaml` — the approved OpenAPI 3.0.3 contract (`kart-platform/docs/services/kart-cart-service/api-contract.yaml`, mirrored from `kart-shared/contracts/kart-cart-service/api-contract.yaml`). Every `/v1/*` path/operation here is exercised live by `tests/ContractTests`.
- `message-bus-manifest.json` — the config-driven RabbitMQ topology (BRD §9): exchanges, external exchanges this service binds to, its one published event (`CartCheckedOut`), and its two consumer queues (`InventoryReservationFailed`, `UserDataErased`) with their own dead-letter queues and retry ladders. Declared idempotently at startup by `RabbitMqTopologyStartupHostedService` and re-declared by every hosted service's own reconnect loop — this file is the single source of truth for topology; there is no manual `rabbitmqctl` setup anywhere.

Both files are vendored into `src/Api`'s and `src/Infrastructure`'s build output (`Content Include ... CopyToOutputDirectory`) so the running service and its tests always read the same copy checked into this repo.
