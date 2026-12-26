# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- Docs: project knowledge now lives in the `OESC/` Obsidian vault: `docs/design/` → `OESC/design/`, `docs/learning-notes/` → `OESC/learning/`, `docs/superpowers/`, `tasks/todo.md` and `ARCHITECTURE.md` → `OESC/history/`. Older entries below use the old paths.
- Docs (A1): `docs/design/` is now the source of truth; ARCHITECTURE.md became history with a K → ADR mapping; CLAUDE.md rules aligned with the new design (ADR-006/ADR-015 exceptions, two-tier license policy, new roadmap); competency table moved to `docs/design/competency.md`; ADR-018 updated.
- Docs: Redis stays as a derived read model (ADR-008 rewritten); roadmap step A2 (remove Redis) is cancelled.
- Docs: ADR-025 adds learning technologies to the roadmap in stages (Grafana with M1; SignalR, API gateway and k6 after M1; TimescaleDB and Kafka last).

### Added
- Flow viewer (`src/Tools/EScooterSharing.FlowViewer`, `demo` profile, <http://localhost:8090>): a development web page that drives one ride and shows the HTTP calls, integration events, MQTT messages and the scooter on a map.
- Rentals unlock flow (ARCHITECTURE.md §9.2, K33): the scooter's `ok` ack starts the trip (`active`, `TripStarted` → Fleet `on_trip`); a rejected ack, `DeviceCommandExpired` or `UnlockTimeoutSweeper` (rentals past `unlock_deadline`) fails it (`unlock_failed`, `RentalUnlockFailed` → Fleet `available`, Billing releases the hold). A late `ok` after the failure sends one compensating `lock`. New `rental_events` audit trail, `startedAt` in `GET /rentals/{id}`, settings `Rentals:UnlockSweepInterval`, `UnlockSweepBatchSize`, `CompensationLockTimeout`, metrics `rentals.unlock_timeouts`, `rentals.unlock_ack_latency`, `rentals.late_unlock_compensations`.

### Changed
- Code renamed from `ScooterShare` to `EScooterSharing`: namespaces, projects, folders, solution (`EScooterSharing.slnx`), Dockerfiles, OpenTelemetry names (`EScooterSharing.<Module>`), Postman collection. Infrastructure names `scootershare` → `escootersharing` (database, user, Compose project). Existing local data: run `docker compose -f deploy/docker-compose.yml down -v` once; Outbox rows and queued messages written under the old type names cannot be read after the rename.

### Fixed
- Concurrent requests could exhaust PostgreSQL's `max_connections` (`53300 too many clients`, HTTP 500) because EF built one connection pool per provider configuration. Each process now uses one shared `NpgsqlDataSource` capped by `Postgres:MaxPoolSize` (ARCHITECTURE.md K32).

### Changed
- Dependencies updated within .NET 10: StackExchange.Redis 3.5.0, xUnit v3 4.0.4 (via `xunit.v3.mtp-off`, so `dotnet test` keeps the VSTest runner and CI filters), xunit.runner.visualstudio 4.0.2, Microsoft.NET.Test.Sdk 18.13.0, Microsoft.Extensions.TimeProvider.Testing 11.1.0.

### Security
- Patched CVE-2026-128145 (.NET denial of service): ASP.NET Core packages to 10.0.16 and `Microsoft.Bcl.Cryptography` pinned to 10.0.16 (it came in as 10.0.2 through `Microsoft.IdentityModel.*`).

### Changed
- Project renamed to **Open E-Scooter Sharing Core** and positioned as an e-scooter sharing core: README describes what the core covers and what stays outside it (ARCHITECTURE.md K30).

### Added
- Initial .NET 10 modular monolith structure (`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications`), `Telemetry` MQTT service, and `Simulator`.
- Docker Compose infrastructure setup (PostgreSQL/PostGIS, Redis, RabbitMQ, Mosquitto).
- CI workflow for build, unit/architecture tests, and Testcontainers integration tests.
- Fleet module: vehicle types, vehicle registration (`VehicleRegistered` via the Outbox) and an idempotent development seed (`Fleet:Seed`).
- Fleet module: MDS vehicle state machine with state history (`vehicle_state_history`) and `VehicleStateChanged` via the Outbox; invalid transitions are rejected with `fleet.invalid_state_transition`.
