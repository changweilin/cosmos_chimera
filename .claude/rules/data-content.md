---
paths:
  - "Data/**"
  - "tools/**"
---
# Game Data Rules

- `Data/` is the single source of truth for creatures, moves, traits, and planet types, validated against `Data/schemas/*.schema.json`.
- `Data/_catalog/` (`characters/`, `creatures/`, `moves/`, `relations/`, `character-creature-links.json`) is gitignored and synced via Google Drive.
- IDs: `snake_case`, globally unique, never reused (move deleted IDs to `Data/retired-ids.txt`).
- Stage AI-generated batches in `Data/_incoming/<batch-id>/`; pass `tools/validate-data` plus human review before moving to production directories.
- Use integer or integer-percent numeric fields (e.g. `resist_fire: 25` for 25%) to avoid cross-tool float drift.
- Relations form an undirected graph: store each edge once (`a < b` lexicographically); the importer expands it.
- Cultural archetypes: borrow traits/motifs only, not real names. Mark religiously sensitive entries `sensitivity: review` (see `docs/design/creature-concept-pipeline.md`).
