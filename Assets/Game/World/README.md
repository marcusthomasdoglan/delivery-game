# World 01a rainforest layout

`DeliveryGame.World.RainforestMapGenerator` is a public sealed MonoBehaviour implementing the existing `DeliveryGame.Shared.IMapGenerator`. Assign `RainforestMapSettings`, then call `Generate(hostSeed)`. It returns and stores `CurrentLayout`, stores `LayoutData` and `LayoutHash`, and raises `MapReady` once after construction and dressing. `Clear()` removes generated objects and owned terrain, meshes, textures, and materials. The generator currently requires an identity world transform.

## Scene and tools

Open `Scenes/RainforestGeneratorTest.unity` and enter Play. `TestSeed` defaults to 1; gameplay must supply the host's seed explicitly. The camera starts at PlayerSpawn. Use WASD to move, Q/E vertically, right mouse to look, and left Shift to move faster. This is a free-fly inspection camera, not a gameplay controller or a collision test.

Use **Delivery Game > World > Rainforest Generator**, or select the generator, to generate by seed, advance to a different reproducible seed, clear, inspect the hash/counts, and validate. Select the generator to see track widths, routes, approaches, house pads, door arrows, diagnostic labels, rivers, crossings, and spawns in Scene view. `ShowMasks` adds mask-bit annotations. Labels are editor diagnostics only; no house labels or directions are drawn in the game.

`DeliveryGame.World.EditorTools.RainforestSetup.Generate` creates missing settings, placeholder materials/prefabs, and the test scene. It preserves existing settings and placeholder assets; it rebuilds the dedicated test scene. Interactive setup asks Unity to save modified scenes first. Do not run setup with unrelated unsaved scenes in batch mode.

## Reviewer validation

Run these public static entry points in separate Unity invocations, with this project closed in other editors:

1. `-batchmode -quit -projectPath <project> -executeMethod DeliveryGame.World.EditorTools.RainforestSetup.Generate`
2. `-batchmode -projectPath <project> -executeMethod DeliveryGame.World.EditorTools.RainforestSetup.Validate`

Validate owns its batch exit: 0 on success and 1 on any failed check, generation/export exception, or cleanup failure. It creates an isolated preview scene, so an unsaved untitled active scene is not replaced and does not prevent validation. It closes its scene and clears generated resources on exit. Play-mode validation is rejected; use the separate inspector baseline check instead.

Outputs under `Docs/Terrain/`:

- `validation.txt`: seeds 1–20, hashes, pass/fail checks, labels, counts, lengths, grades, widths, colliders, timing, and determinism pairs for 1, 42, 12345, -7.
- `seed-1.png`, `seed-2.png`, `seed-3.png`: top-down diagrams made from CPU layout data, independent of camera rendering. Ground/track/water colors, yellow van routes, white houses, red door directions, green start, and bridge/ford overlays are shown.
- `seed-1-start.png`: ground-level camera capture when a graphics device is available. `-nographics` skips this image explicitly in the report; it does not skip the top-down diagrams or fail validation solely because rendering is unavailable.
- `determinism-baseline.txt`: created only after a completely successful first run; subsequent runs compare against it without overwriting it. After intentional layout/settings changes, remove this baseline deliberately before establishing a replacement. Do not remove it to conceal an unexplained mismatch.

Old preview images are removed before each validation run so they cannot be mistaken for new results. A failed seed is reported and the remaining seeds are attempted. Restart Unity and rerun Validate for a persisted comparison. Enter Play with each determinism seed and use **Check play-mode hash against persisted baseline** for the separate play-mode comparison. A single editor run cannot establish either restart or play-mode stability.

No Unity checks were run during this fix pass; see `Docs/Terrain/world-01a-fix-round-1-report.md` for status and remaining brief differences. Conditional EditMode test source exists, but the manifest does not directly list Unity Test Framework and this project has no asmdefs. The editor validation entry point is the available test runner; no test package or asmdef was added.

## Settings and replacement slots

Defaults include a 500 m square terrain, height 60 m/resolution 513, outer 25 m ridge, 18 m clearing, five houses, twelve monster candidates, one 12–16 m main river, zero to two 4–8 m tributaries, 7 m tracks, and 6 m van routes. House labels must be distinct, nonempty, and at least as numerous as the houses. Invalid labels stop generation. Route and house searches are bounded and report seed-specific fallback warnings; infeasible settings throw rather than returning an unreachable layout.

- `Houses`: seeded selection; empty or null entries use the runtime hut. Expected door +Z, child `DeliveryPoint` and `HouseSign`, colliders on navigable geometry. Artist marker positions are preserved; the returned drop-off faces the door. A missing delivery marker is added to the instance and logged. Missing signs/colliders are logged; assets are never edited.
- `BridgeDeck`, `BridgeRamp`: 4 m modules, 6 m clear deck, rails outside the lane. Deck `JoinEnd` is (0,0,4); ramp `JoinEnd` is (0,-0.8,4). Both ramps run outward from deck height. Empty slots use collidable runtime placeholders.
- `Ford`: optional fixed 8 m by 10 m dressing with a 6 m clear lane. The terrain supplies the shallow collidable bed. Empty means no ford dressing, not no crossing.
- `StartDepot`: optional rear-clearing slot with `StartDepotPoint`. Empty places no depot. Oversized colliders that encroach on spawn reservations cause an error.
- `Water`: URP Lit material. Empty uses an opaque, matte dark-water placeholder. `GroundMaterial` and `TrackMaterial` supply flat terrain-layer colors; `StructureMaterial` and `DoorMaterial` color fallbacks. All slots can be empty.

Rivers are level and carved into terrain. The final 4 m of each bed blend closed against the perimeter ridge. Invisible perimeter colliders block escape. Track color comes only from the track corridor mask, including shoulders; off-road approaches contribute no paint. Routes use analytic grid clearance and terrain slopes, without physics queries or NavMesh. Bridge decks/ramps have their own colliders, while terrain supplies ground and ford collision.

## Determinism and dressing

`LayoutRandom` is an integer xorshift stream derived from seed plus fixed stage ID. Generation uses ordered operations and no Unity/System random source or clock for layout decisions. Stopwatch is timing telemetry only; Time.deltaTime appears only in the test camera. The versioned FNV-1a layout hash includes millimetre terrain/positions, hundredth-degree rotations, thousandth-unit scales, placed-object records, all MapLayout values/labels, polylines, and masks.

Implement `IMapDressingStage.Dress(RainforestLayoutData data)` on a component attached to the generator or on the assigned settings ScriptableObject. With none assigned generation still completes. Layout output is copied before dressing. Data exposes seed, terrain handle, river polylines/widths/levels/depths, crossings/types, tracks/approaches/van routes and widths, house pads/yaws/drop-offs, start/spawn poses, boundary band, monster poses, placed-object type/slot/transform records, height snapshots, and Start/Boundary/Water/Riverbank/HousePad/Track/VanRoute/Approach masks. Collections and height/mask storage are snapshots. Treat the Unity Terrain handle as read-only; Unity object references cannot enforce immutability. Parent dressing objects under the generated terrain's parent so Clear removes them.

## Known limits and scope

- This pass retains drivable tracks, VehicleSpawn, 1.5 m diagnostic camera height, and identity placement from the 01a brief. Foot trails, RainforestAnchor placement, warehouse, fixed road, entrance, and dressing are deferred as requested.
- The current network is a rotated, seeded curved template with one short branch, not the brief's grid-grown track network. House sampling uses constrained bands. Routes/approaches use grid search; no optional track loops are generated. These are implementation differences, not proven acceptance.
- Map size is explicitly restricted to 500 x 500. Some exposed settings describe contracts rather than controlling all construction: the start sampling bands, track guide coordinates, crossing modules, and placeholder hut dimensions are constrained in code. Changing these requires retuning, not merely editing the asset.
- Terrain occlusion is not currently used to prefer hidden house sites. No vegetation or artificial blockers are added. Gentle terrain is selected for approaches without a later corrective terrain-shaping pass.
- Navigation validation is analytic. Local house access supports upright box colliders; arbitrary mesh/stilt-house geometry needs a compatible validator. Collider presence checks do not prove all runtime vehicle clearances or player collision behavior. Visual review, actual gameplay traversal, and cross-process measurements remain reviewer work.

These limitations mean full sections 3–15 compliance is not claimed solely from this source review.
