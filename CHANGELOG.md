# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
