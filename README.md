# Open E-Scooter Sharing Core

An open-source **e-scooter sharing core**: the backend domain every e-scooter sharing
operator needs — vehicles and their MDS states, GBFS geofencing zones, rentals, pricing and
payment pre-authorization, and device telemetry and commands over MQTT. Apps (rider, admin)
and real payment or push providers plug in around it.

It is built as a .NET 10 modular monolith (`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`,
`Notifications`), a separate MQTT `Telemetry` service and a scooter `Simulator`.

> Status: work in progress. The **MVP** works on the simulator (find, rent, end a ride and get charged); it is a demonstration, not something to operate yet.
> The design (in Turkish) lives in [OESC/Tasarım/](OESC/Tasarım/01-vision.md); [ARCHITECTURE.md](OESC/Tarihçe/ARCHITECTURE.md) is the history of the current code; coding rules in [CLAUDE.md](CLAUDE.md).

## What the core covers

| Capability | Module | Status |
|---|---|---|
| Riders: registration, JWT + refresh tokens | `Identity` | Done |
| Vehicles: registry, MDS state machine with history | `Fleet` | Done |
| Devices: MQTT auth + ACLs, telemetry ingestion, commands with resend/expiry | `Telemetry` | Done |
| Geofencing: GBFS `geofencing_zones` import, ride rules with GPS tolerance | `Zones` | Done |
| Pricing, pre-authorization, capture and debt (fake provider) | `Billing` | Done |
| Rentals: start, unlock, ride, end | `Rentals` | Done |
| Notifications (e-mail, push) | `Notifications` | Planned |

**Outside the core (by design):** rider and admin apps (the core exposes an HTTP API + OpenAPI),
a real payment provider (behind an interface; a fake is included), real push delivery, and
multiple operators/cities (single operator; the data model does not block extending it).

## Stack

**In use:** .NET 10 · ASP.NET Core Minimal API · JWT + refresh tokens · PostgreSQL 17 + EF Core 10 ·
RabbitMQ + MassTransit 8 · hand-written Outbox/Inbox · Redis GEO · PostGIS + NetTopologySuite · OpenTelemetry → Aspire Dashboard ·
MQTT 5 device auth + per-device ACLs (Mosquitto 2.1 Dynamic Security + MQTTnet) ·
xUnit + Shouldly + Testcontainers + Respawn + NetArchTest · Docker Compose · GitHub Actions.

**Planned:** PostGIS zone queries · MQTT telemetry ingestion and device commands · GBFS v3 ·
role-based authorization + rate limiting · k6 load tests · test coverage · Kubernetes (kind) + Helm ·
Terraform · Trivy image scanning · continuous deployment ·
in-cluster monitoring (OTel Collector, Prometheus, Grafana, Loki, Tempo) with dashboards and alerts · SignalR · API gateway · TimescaleDB · Kafka (ADR-025).

## What this project demonstrates

Each area counts as done only when it has working code, tests and a written explanation.
Full table (in Turkish): [OESC/Tasarım/competency.md](OESC/Tasarım/competency.md).

| Area | How | Status |
|---|---|---|
| Testing | xUnit unit tests, integration tests against real containers (Testcontainers + Respawn), architecture tests, coverage in CI | In progress |
| Messaging | Hand-written Outbox/Inbox, idempotent consumers, `Idempotency-Key`, race conditions proven by tests | In progress |
| Security | JWT + refresh token rotation with reuse detection, role-based authorization, rate limiting | In progress |
| Database & observability | PostGIS geofencing, partitioned telemetry, query analysis, OpenTelemetry tracing across HTTP → RabbitMQ → MQTT, k6 load tests, Grafana dashboards and alerts | In progress |
| Architecture | Domain-Driven Design: modules as bounded contexts, aggregates, domain events, state machines | In progress |
| Infrastructure | Docker Compose, GitHub Actions CI/CD, Helm, Terraform, Kubernetes (kind) | Planned (milestone M3) |

## Getting started

Requirements: .NET 10 SDK, Docker.

```bash
docker compose -f deploy/docker-compose.yml up -d     # infrastructure
dotnet build
dotnet test                                           # needs Docker (Testcontainers)
docker compose -f deploy/docker-compose.yml --profile demo up -d --build   # everything + simulated scooters
```

The broker allows no anonymous clients. Each scooter logs in with its vehicle ID and a password derived from
`DEVICE_PROVISIONING_SECRET` (see `.env.example`); it can only publish to its own `v1/scooters/{id}/...` topics.
After pulling this change into an existing local setup, run `docker compose -f deploy/docker-compose.yml down -v` once
so vehicles registered earlier get device users too.

## Try the MVP

```bash
docker compose -f deploy/docker-compose.yml --profile demo up -d --build
scripts/demo-ride.sh   # needs curl and jq
```

The script signs a rider up, rents a simulated scooter, rides it for a few seconds, ends the ride and shows the
charge. The same ride runs as a test in `tests/EScooterSharing.EndToEndTests`. There is no way to pay off a debt yet:
with the seeded prices a ride longer than 25 minutes leaves one, and that rider cannot rent again.

### Watch a ride in the browser

With the `demo` profile running, open <http://localhost:8090>. The **flow viewer** drives a ride step by step (or all at
once) and shows what happens behind each step: the HTTP calls, the integration events on RabbitMQ, the MQTT messages
between the cloud and the scooter, and the scooter on a map with the geofencing zones. A `tok_decline` card shows the
failing payment. It is a development tool: it holds the broker's admin password, listens on localhost only and refuses
to start in production.

## Hard problems solved (and tested)

- Two people renting the same scooter at the same time
- Unlock command without an acknowledgement from the device

More (duplicate/out-of-order MQTT messages, GPS drift, lost connectivity) arrive in milestone M2.

## License

[MIT](LICENSE)
