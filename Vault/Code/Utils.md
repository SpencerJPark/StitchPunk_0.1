# _Scripts/Utils — Helpers

`StitchPunk.Utils` holds pure helpers and rules that systems, authoring and tools share. Since 2026-12-12 they
sit in a subfolder named after the feature that owns them (`AI/`, `Economy/`, `World/`, `Presentation/`,
`Physics/`, `Terrain/`, `CrowdLife/`, `BehaviorCommands/`), mirroring `Components/`. Only feature-agnostic
helpers stay at the root (`EntityUtils`, `BlobLibraryUtils`, `EnumUtils`, `EnumLogNames`, `GameObjectUtils`,
`Preconditions`).

- A new helper goes in its feature's folder; if no folder fits, make one rather than adding to the root.
- Folders are only for navigation: the assembly is one, and there are no namespaces per folder.
- Two files created in `StitchPunk.Utils` in the same second once made Unity silently drop one (see [[Gotchas]],
  "Unity can silently drop one `.cs`"). If a caller shows CS0103 for a type that plainly exists, check that first.
