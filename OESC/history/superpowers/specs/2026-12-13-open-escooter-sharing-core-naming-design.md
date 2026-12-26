# Open E-Scooter Sharing Core — naming and positioning (design)

Date: 2026-12-13 · Status: approved by project owner

## Intent
The project is repositioned as an **e-scooter sharing core** (ARCHITECTURE.md K30). The owner wants
the name itself to state the full definition — that it is **open source** and a **core** — so that
anyone landing on the repo (recruiter, interviewer, contributor) understands it from the name alone.

## Goals / non-goals
- Goal: product name, repo name and description carry "open-source e-scooter sharing core".
- Goal: code namespace moves from `ScooterShare` to `EScooterSharing`.
- Non-goal: any architectural or behavioural change; multi-operator support; publishing NuGet packages.
- Anti-goal: breaking or entangling the in-progress roadmap step 4.2.

## Approaches considered
1. **Brand-like name** (Dockless, Kickstand) — memorable, but does not say "open" or "core". Rejected by owner.
2. **Short open name** (OpenScooter Core) — says open + core, but not the full definition. Rejected by owner.
3. **Full definition as name** — *chosen*: "Open E-Scooter Sharing Core".

Namespace options: `EScooterSharing` (*chosen*: readable; "Open"/"Core" stay in the product name),
`EScooterSharingCore`, `OpenEScooterSharingCore` (too long).

## Decisions
| Where | Value |
|---|---|
| Product name (README title, docs) | Open E-Scooter Sharing Core |
| GitHub repo name | `open-escooter-sharing-core` (GitHub redirects the old URL) |
| GitHub description | Open-source e-scooter sharing core: fleet (MDS), geofencing (GBFS), rentals, payments, MQTT telemetry. .NET 10. |
| Root namespace / project prefix | `EScooterSharing` (e.g. `EScooterSharing.Modules.Fleet`) |

## Sequencing (constraint: one PR per step, 4.2 uncommitted)
1. **Now — PR `docs/core-positioning`:** product name + positioning in README, ARCHITECTURE.md (header, K30),
   CLAUDE.md, CHANGELOG; this design doc. No code changes.
2. **After this PR merges — owner approval:** rename the GitHub repo and set its description/topics; update the local `origin` URL.
3. **After 4.2 merges — separate PR `refactor/rename-namespace`:** `ScooterShare` → `EScooterSharing` across
   namespaces, project/folder names, `.slnx`, `ActivitySource`/`Meter` names, Dockerfiles/compose, CI, docs.

## Left to the builder (step 3, to be planned then)
Whether infrastructure identifiers (database names, RabbitMQ vhost, container names, Postman collection
file name) are renamed too, and how to verify (build without warnings, full test suite, architecture tests).
