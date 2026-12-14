# CharacterRig Finish + Hardening — Design Spec

> **Status:** ◐ checked 2026-12-14: items 1, 2, 3, 5 done. Item 1: `verify-characterrig.md` rewritten for the tag model (not yet run in the Editor, which is the close-out). Items 2, 3, 5 confirmed in code (`PartLibraryBakingSystem` warnings, `DesignApplyUtil.SetTag` guard, `DesignApplyUtilTests` with 11 tests). Item 6 is moot: `SortLayers` no longer exists. Item 4 built 2026-12-14 (pbc-rh4, option (b)): gate PASS, `PartIdentityTests` 2/2 and both revert mutants fail as expected. Needs rebake (`PartLibraryBakingSystem` BakingVersion 2).
> **Raw source:** [`../Claude/Code_Audit_2026-07.md`](../Claude/Code_Audit_2026-07.md) item #1 — [in-flight]; "nothing below it should start until this closes."

---

**Skills Needed:**
- `dots-test` — `DesignApplyUtilTests` EditMode fixture (§5)

---

## 1. Purpose & v1 scope

Close out the partially-landed CharacterRig: stale verification doc, silent-failure gaps in the `PartLibrary` bake, a capacity ceiling that fails at runtime instead of bake, and one enum decision that's cheap now and expensive later. This is finish-work on committed code (`d66333e`), not new architecture.

## 2. Work items (from the audit, execution order)

1. ✅ *(rewritten 2026-12-14; the shipped model is `UnitPartSO.group` + `PartDesign` tags baked to `PartDef`/`PartDesignDef`, `PartTagRange` is no longer a type)* **Rewrite `verify-characterrig.md` against the shipped tag model** — it still describes `ExplicitTable`/`StrideFormula`/`colorAxis` (the abandoned shape×color grid); the shipped design is tag-driven `PartTagRange` lists + `CharacterPalette` string groups. Rewrite the checklist **before** running verification or it chases fields that no longer exist.
2. ✅ *(built 2026-07-03)* **Bake warnings in `PartLibraryBakingSystem.cs`:**
   - Duplicate `PartDefinitionSO.id` → currently last-one-wins silently → `Debug.LogWarning` naming both SOs.
   - `ToFixed` / `CopyFromTruncated` → tags > ~29 bytes can silently collide → log on truncation with the offending tag.
   (Same medicine as the BehaviorBakeValidation plan — silent-last-one-wins is the codebase's recurring bake hazard; consider a tiny shared `BakeWarn` util if a third case appears.)
3. ✅ *(built 2026-07-03 — guard lives in `DesignApplyUtil.SetTag`: warns + drops instead of throwing; ceiling comment added to the component)* **`CharacterPalette.groups` capacity guard** — `FixedList512Bytes` ÷ 64-byte `PaletteEntry` ≈ 7 entries; groups are free-text and designed to grow, so the 8th fails at **runtime**. Add a bake/apply-time guard logging at ≥ 6 distinct groups. Note the ceiling in the component comment (the audit watch-list item about FixedList payloads on save-path components applies here).
4. ✅ *(decided 2026-12-14, owner Q-RH: option (b); built by pbc-rh4 — the enum is `UnitPartId`, not `PartDefId`. The 17 `Male*` members were renamed in place to body-slot names (`Head`, `Torso`, …) with every integer value unchanged, and `UnitPartSO.variant` (`PartVariant`: `Male` default, `Female`, `Child`, `Rotter`) is baked onto `PartDef.variant`. Nothing selects on the variant yet. Direction stays on texture-array slices, so variant is the only new dimension. `PartLibraryBakingSystem` `[BakingVersion]` 1→2: needs rebake.)* **`PartDefId` gender prefixing** (`Male*`, 17 values today) — (a) append-only enum doubling per variant (Female*/Child*/Rotter*) vs (b) `PartDefinitionSO` grows a variant dimension and the enum stays body-slot-shaped. *Recommendation: decide with the Direction_System decision in the same sitting — both reshape part authoring, and B-style variant dimensions compound (gender × direction) if both go dimensional.*
5. ✅ *(built 2026-07-03 — 11 tests in `Tests/DesignApplyUtilTests.cs`, including the capacity-guard drop)* **`DesignApplyUtilTests` EditMode fixture** — `SliceAtOffset` / `TagPoolSize` stride-and-offset math: documented edge cases (empty-tag double-count avoidance, clamp-to-fallback) become characterization tests via `dots-test`. The whole design pipeline is about to lean on this math.
6. ✅ *(built 2026-07-03 — `sortPass`/`compareIndex`/`swapTemp`)* **Trivial:** `CharacterRigAuthoring.Baker.SortLayers` used `i`/`j` loop names — RULES.md violation, renamed.

## 9. Build phases

Items are independent; suggested order 5 → 2 → 3 → 6 (code, can land now) then 1 → run verification (Editor session) with 4 decided before any new part SOs are authored.

## 10. Verification

Item 2: author a deliberate duplicate-id SO pair → bake warns; delete → clean. Item 3: dummy rig with 7 palette groups → guard fires. Item 5: EditMode suite green. Item 1: run the rewritten checklist end-to-end in the Editor — that IS the rig's verification close-out.

## Open decisions (collected)

- [x] §2.4 — PartDefId variant strategy: option (b), decided 2026-12-14.
- [ ] §2.2 — warn vs hard-fail on duplicate part ids (recommend warn, consistent with BehaviorBakeValidation's recommendation).

## Build log

- **2026-12-14 (pbc-docs):** rewrote `Verification/verify-characterrig.md`; every field it names was grepped. Items 2, 3, 5 present in code; item 6's `SortLayers` method is gone.
- **2026-12-14 (pbc-rh4):** item 4 built and proven: `UnitPartId` members renamed in place to body slots (ints unchanged), `UnitPartSO.variant` (`PartVariant`, default `Male`) baked to `PartDef.variant`. Editor compile clean, `PartIdentityTests` 2/2 pass, mutant ac5b6667 fails both tests. Needs rebake: `PartLibraryBakingSystem` `[BakingVersion]` 2. Follow-up: nothing reads `variant` yet and the blob is still keyed by `UnitPartId` alone, so a second variant SO for the same slot collides (duplicate warning, last-one-wins) until a (slot, variant) lookup is specced.
