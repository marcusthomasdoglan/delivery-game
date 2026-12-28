# World 01a — fix round 1 report

## 1. Branch and shared interface

Branch verified: `world/01a-rainforest-layout`. No branch switch, commit, push, or Unity invocation was performed.

`Assets/Game/Shared/MapLayout.cs` exists and matches the supplied interface summary: Seed, PlayerSpawn, VehicleSpawn, DeliveryPoints (Id, DropOff, HouseLabel), MonsterSpawns, Generate(int), and MapReady. No shared interface was created or edited. The required declaration remains `public sealed class RainforestMapGenerator : MonoBehaviour, IMapGenerator` in namespace `DeliveryGame.World`. There is one MapReady invocation after construction, output population, and dressing. The gameplay FlatTestMapGenerator stub was not touched or referenced.

The task's explicit 01a exception was followed: retain drivable tracks and VehicleSpawn, with no anchor placement or foot-trail conversion. The 01a diagnostic camera remains 1.5 m. Fixed warehouse/road/entrance and dressing were not added.

## 2. Scope and changes

All changes are under `Assets/Game/World/` and `Docs/Terrain/`. No package, ProjectSettings, art, shared, gameplay, other scenes, or .vscode changes. No applicable AGENTS.md was found in the checkout or checked parent paths, so no conflict was found. No asmdefs were introduced; the existing manifest does not directly list Test Framework.

Validation now uses an isolated editor preview scene instead of additive NewScene. It therefore does not require saving an untitled active scene. Setup/generation exceptions and cleanup failures enter the report; cleanup closes the preview scene. Batch mode explicitly exits 0 for pass or 1 for failure. Seeds continue after individual failures. A baseline is written only after a successful complete run.

Top-down previews remain data-derived PNGs. Ground capture explicitly selects the validation scene, and its light is moved there too. With a null graphics device, ground capture is skipped with a report explanation, while top-down exports continue. Old previews are removed at the start of validation to avoid stale evidence. Rendering failures on a graphics-capable run remain failures, rather than silently passing.

Replaced the obsolete FindFirstObjectByType call with FindAnyObjectByType. Strengthened validation for 2 m route-clearance sampling, monster distance from routes and pads, four boundary colliders, door yaw verification against its dedicated stream, and door angles to approaches as well as tracks. Local foot reachability is now conditional on successful start-to-house route reachability. Label output uses placement order rather than HashSet enumeration. Dressing data now copies collection storage and house records rather than wrapping the plan's mutable lists.

Deleted both CoreHarness scratch artifacts and their metas. No WorldCompileCheck.dll or corresponding meta was found. Added the required README and its meta; existing metas were preserved.

## 3. Determinism pairs

| Seed | First hash | Second hash |
| --- | --- | --- |
| 1 | Not measured — Unity not run | Not measured |
| 42 | Not measured — Unity not run | Not measured |
| 12345 | Not measured — Unity not run | Not measured |
| -7 | Not measured — Unity not run | Not measured |

The reviewer must run Validate to obtain these values, then repeat after an editor restart and use the inspector baseline check in Play mode. No hashes were fabricated. GeneratorVersion remains 1 because this pass does not intentionally change generated layout values or hash format.

## 4. Seeds 1–20

For every seed 1 through 20, the hash, house count/labels, near-track count, dead ends, river widths/depths, bridge/ford counts, track length, maximum grade, minimum width, monster count, timing, and validation outcome remain **not measured in this pass**. Validate writes these measurements and per-check pass/fail values into `Docs/Terrain/validation.txt` when the reviewer runs it.

The earlier reviewer reported compilation success and successful RainforestSetup.Generate, but Validate crashed before measurements. Those results apply to the previous source revision. Compilation and validation of this fix still require the reviewer; static review is not a replacement.

## 5. Previews

No new PNGs or screenshot were generated because Unity must not be run in this sandbox. Expected outputs after reviewer validation are `Docs/Terrain/seed-1.png`, `seed-2.png`, `seed-3.png`, and, with graphics enabled, `seed-1-start.png`. A `-nographics` run explicitly reports the last image as skipped. Top-down previews require no camera rendering.

## 6. Timing, markers, and river boundary

Generation time is unmeasured. Validate enforces the 5,000 ms budget and reports measured runtime construction time. Performance is not claimed to pass.

The placeholder builder defines both DeliveryPoint and HouseSign, plus floor, porch, four stairs, walls, stilts, and colliders. Runtime placement preserves existing delivery marker positions, creates/logs a fallback only when missing, and logs absent signs or colliders. Actual instantiated marker/collider/foot-access results for each seed are reported by Validate. No assigned artist prefab was modified.

River beds blend closed over the final 4 m against the boundary ridge; the terrain hides the water strip at that closure. Four invisible perimeter box colliders block escape.

## 7. Dressing extension

`IMapDressingStage.Dress(RainforestLayoutData)` is optional via a component on the generator or settings ScriptableObject. Its data exposes seed, terrain, height and mask snapshots, river centerlines/widths/levels/depths, crossing positions/types/dimensions, track/approach/van-route polylines and widths, house pads/yaws/drop-offs, start clearing, boundary band, spawn poses, and placed-object type/slot/position/rotation/scale records. No dressing stage is required. MapLayout is copied before dressing. The Terrain reference remains a Unity object and must be treated as read-only; the README documents that limitation.

## 8. Defaults, brief audit, and remaining work

No settings defaults or serialized settings were changed in this pass. No input is currently needed from Game Programmer or Asset Artist to run placeholder validation. Artist replacements still require the documented marker and collider contracts.

Source audit coverage:

| Brief sections | Findings |
| --- | --- |
| 3–4: interface/determinism | Existing interface preserved; stage RNG, clear-before-generate, versioned hash, one event call; actual cross-process stability pending. |
| 5–6: settings/stages | Default layout parameters exist, but not all settings control construction; template planning runs tracks before houses rather than the exact requested stage order. Bounded route/house retries and fallback are present. |
| 7–9: terrain/start/rivers | Terrain collider, ridge/walls, flat clearing, level carved rivers, visible water and spawn/depot reservations are implemented. Widths, clearances, and visual correctness need Unity measurements. |
| 10: houses | Seeded sites/yaw/labels, pads, placeholders, and markers exist. Terrain-occlusion preference is missing. |
| 11: tracks/routes/crossings | Curved seeded track template and branch; grid-searched approaches and van routes; modular bridge and shaped fords. Track growth itself is not grid-based, optional loops are absent, and approaches select gentle terrain without a corrective shaping pass. |
| 12: delivery/monsters/navigation | IDs/labels/poses and analytic route/local-house checks exist. Foot validation supports upright box colliders; collider-presence checks are not a full geometry/clearance proof. |
| 13: dressing | Optional hook and snapshot collections/masks present; Terrain handle read-only by contract. |
| 14: tools/docs | Existing scene/setup/assets preserved; editor API warning fixed; README added; validation/export flow repaired. |
| 15: validation/hash | Versioned quantized hash and broad validation exist; several checks strengthened. Actual seed results and visual/gameplay review pending. |

Known implementation differences retained from the previous run are documented rather than presented as passed acceptance: the 500 x 500 restriction, constrained house/start sampling bands, template tracks, fixed placeholder/module dimensions despite related exposed settings, missing terrain-occlusion preference, and absence of corrective approach shaping. A broader layout implementation pass is still needed for literal compliance with every requirement in sections 3–15. This fix addresses the reported validator failure and cleanup/documentation defects; it does not certify full World 01a acceptance.

Static checks: `git diff --check` passed; every remaining World asset/directory has a meta, including the new README; the new GUID occurs once; the interface is defined only in Shared. No scratch exe/dll/cs.txt artifacts remain under World. Search used:

```powershell
rg -n 'UnityEngine\.Random|System\.Random|System\.HashCode|Guid|DateTime|Time\.|frameCount|GetInstanceID|Stopwatch' Assets/Game/World/Runtime
```

Only generation telemetry (`Stopwatch.StartNew`) and free-fly camera motion (`Time.deltaTime`) matched. Neither influences layout decisions or the hash.

## Every added, changed, or deleted file

Added:

- `Assets/Game/World/README.md`
- `Assets/Game/World/README.md.meta`
- `Docs/Terrain/world-01a-fix-round-1-report.md`

Changed:

- `Assets/Game/World/Editor/RainforestGeneratorEditor.cs`
- `Assets/Game/World/Editor/RainforestPreviews.cs`
- `Assets/Game/World/Editor/RainforestSetup.cs`
- `Assets/Game/World/Runtime/RainforestLayoutData.cs`
- `Assets/Game/World/Runtime/RainforestValidation.cs`

Deleted:

- `Assets/Game/World/Tests/EditMode/CoreHarness.cs.txt`
- `Assets/Game/World/Tests/EditMode/CoreHarness.cs.txt.meta`
- `Assets/Game/World/Tests/EditMode/CoreHarness.exe`
- `Assets/Game/World/Tests/EditMode/CoreHarness.exe.meta`
