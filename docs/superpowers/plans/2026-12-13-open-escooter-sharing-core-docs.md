# Open E-Scooter Sharing Core — docs naming Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Apply the product name "Open E-Scooter Sharing Core" to the docs on branch `docs/core-positioning`.
**Architecture:** Docs only; no code, namespace or infrastructure change (namespace rename is a later PR after 4.2).
**Tech Stack:** Markdown.
**Spec:** `docs/superpowers/specs/2026-12-13-open-escooter-sharing-core-naming-design.md`

## Global Constraints
- Product name exactly: `Open E-Scooter Sharing Core`. Planned namespace exactly: `EScooterSharing`.
- README/CHANGELOG English; ARCHITECTURE.md/CLAUDE.md Turkish.
- No code file changes in this PR.

## Review Focus
- Links to `ARCHITECTURE.md`/`CLAUDE.md` in README still resolve (file names unchanged).
- K30 no longer claims "proje adı değişmez".
- Nothing claims the namespace is already `EScooterSharing`.

---

### Task 1: Apply product name to docs

**Files:** Modify `README.md` (title), `ARCHITECTURE.md` (title, "Kök namespace" line, K30), `CLAUDE.md` (title, summary), `CHANGELOG.md` (Changed entry).

- [ ] Step 1: README title → `# Open E-Scooter Sharing Core`; add line that the code namespace is still `ScooterShare` (rename planned).
- [ ] Step 2: ARCHITECTURE.md title → `# Open E-Scooter Sharing Core — Mimari Doküman`; "Kök namespace" line notes planned rename to `EScooterSharing` after 4.2; K30 updated with naming decision.
- [ ] Step 3: CLAUDE.md title/summary use the product name.
- [ ] Step 4: CHANGELOG entry mentions the new name.
- [ ] Step 5: Verify: `git grep -n "Open E-Scooter Sharing Core"` hits all four files; `git diff --stat` shows only docs.
- [ ] Step 6: Commit `docs: rename product to Open E-Scooter Sharing Core and position as core` (after owner approval).
