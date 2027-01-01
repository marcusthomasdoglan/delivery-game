# World 01d rainforest

Use seed 1. Generator version 13 (vines over the river, a deep river) changes the layout hash. The 800 x 800 m terrain uses a 1025 by 1025 height grid, a 25 m boundary ridge, an 18 m start clearing, sixteen houses and twenty monster candidates. The 480 to 720 m trail target includes two branches. Tracks are 2.5 m wide. Sites reserve at least 25 m between house footprints and trail influence and exclude the forward 15-degree cone of each dead end. There are no house approaches. Foot routes are calculated after relief from the clearing and never painted, cleared or smoothed into terrain. Crossing lanes retain their 6 m geometry and the previous 4 m bridge modules. The legacy VehicleSpawn and VanRoutes names remain for compatibility. Route checks now measure walking access.

## Biomes, tighter paths and holes

The map is 800 x 800 m. `LayoutPlan.Biomes.cs` scatters two zones of each biome (`ZonesPerBiome`, `ZoneRadius`), away from the river mouth and the bridge.

- **Dark forest:** a closed roof of leaves (`ForestDressing.Canopy.cs`) hides the whole sky and shades the ground, so it stays dark at noon. Brush is dense.
- **Swamp:** it always rains. Shallow pools (`MapLayout.Pools`) lie on the ground and slow whoever wades through them (`FirstPersonPlayer.IsWading`).
- **Mist:** thick fog between the trees.

`MapLayout.Climate(p)` gives how dark, rainy and misty a point is, from 0 to 1. Look and fog are in the settings; rain and pools are drawn by `ForestRenderer.Biomes.cs`.

`LayoutPlan.Ways.cs` makes the forest feel like a labyrinth without being one. An invisible network of winding, forking paths decides where low hummocks rise and where tall brush grows (`ForestDressing.Biomes.cs`, Curtains). Plants above knee height stay off the paths. On the inside of sharper bends, figs and canopy trees rise above clusters of broad leaves and shrubs. The outside stays open for running, and the brush can be pushed through. `MazeStep`, `WayHalfWidth` and `HummockHeight` control it. `MapLayout.Lairs` lists spots behind the brush where the Hedgegrin can wait.

`HouseClearing` (17 m from the middle) keeps trees and bushes out of a circle around every house, so it can be seen. Only grass, flowers and low plants grow there.

`Cracks` and `Pits` are the holes. Every one has a way out on foot; validation checks this.

`Bushes` (0.67) is the share of bushes, broad-leaved shrubs and heliconias that is kept. They are dropped by their spot (`Thinned`), so the other random streams stay the same.

Bush leaves fade the closer they are to the eye, whichever bush they belong to (`BushVeil` is how solid they stay, 1 turns this off), and are gone within 0.45 m of it. `ForestRenderer.Thin` measures how deep the eye is in the brush and widens the fading range with it (1.6 to 5.5 m). `ForestPart` in `ForestWind.hlsl` cuts each bush at that range: the solid part is drawn as usual, the rest in `ForestLook.VeilPass`. Shadows and other players are not affected.

## River

The main river has no rhythm. `LayoutPlan.PlanRivers` strings bends of random length, width and lean together (`Wander`), then `RiverFits` keeps the first course with enough land between its bends. `RiverHalves` varies the width between `MainRiverWidth.x` and `.y` (18 to 42 m): slimmest at the bridge, the map edges and in tight bends. The bed lies almost 8 m deep (`MainDepth`) and drops off after the `Shallows` (3.2 m), because nobody can swim: see GP-11 and "Vines over the river".

`LayoutPolyline.Width` and `Waterway.Width` are the widest place; `HalfAt` and `HalfWidth` give the local value. Their `Distance` methods already allow for this, so distance minus `Width / 2` is always the distance to the bank.

`ForestDressing.Debris.cs` plans a winding lane down every river (`PlanLanes`, 3.4 m free on either side, in `Waterway.Lane`). Nothing solid may stand in it, and boats steer by it. Everywhere else lie fallen trees, logs, snags and rocks, about one per `DebrisSpacing` (19 m). `ForestDressing.RiverTrunks.cs` stands normal canopy trees and figs in the water below the closed roof of the dark forest, so that something holds the leaves up. Both have colliders, streams 138 to 140, and checks in the validation.

## Vines over the river

Without the boat, the way across is hand over hand along a vine. `ForestDressing.Vines.cs` builds the places for it, before the trees are planted, so that the trees leave room.

- About every `VineCrossingSpacing` (95 m) along the main river, where it is at most `VineReach` (33 m) wide, a wooden deck on poles stands on either bank, `VineDeckHeight` (3.7 m) above the water. A leaning trunk with steps cut into it leads up. A lantern (`VineLantern`, `VineGlow`) shows the deck from afar at night.
- The vine runs from a tree behind one deck to a tree behind the other. It hangs low enough over the decks to be grabbed and keeps the feet of whoever hangs on it above a boat that passes below. Map 1 has 14 crossings.
- The old bridge has lost its middle (`BrokenBridge`) and is crossed along a vine as well. Turn the setting off for a whole bridge.
- All other lianas that hang low enough can be climbed too, and loose ends lead up to the vine they hang from. `MapLayout.Vines` holds every one of them as a line of points (`Shared/Vine.cs`), the same on every computer.
- Validation (`Validate rainforest dressing`) checks reach, sag, free space along the way and the ramps. `Run-Playtest.ps1 -Mode vines` lets a player walk up every ramp and cross every vine.

## Edge of the map

`RainforestMapGenerator.Border.cs` builds an invisible wall, half a metre up the foot of the boundary ridge on all four sides. It follows the banks where a river cuts through, so boats still pass. `CheckBorder` tries to get past it; `Run-Playtest.ps1 -Mode limits` lets a player run and jump at it.

## House setup and terrain

Every name in `HouseLabels` has a house of its own in `HouseDesigns`, in the same order: the Red House is the crooked tower with the red door, the Gray House the fallen stone head, and so on. Delivery Game > World > Build houses (`HouseSetup.cs`, also part of GenerateDressing) makes the prefabs from `Art/Environment/Houses` and fills that list. Each prefab has the model, a simplified MeshCollider with a plain box inside the walls, a DeliveryPoint in front of the door, and a sign post with a lantern and a shadowless DoorGlow. Windows glow at night and hardly by day. Where the models come from and how to swap one: `ArtSource/Environment/Houses/README.md`.

The sites are the ones the burrows had. A house only clears as much forest as it needs (`HouseDesign.Ground`), and its landing is at its own door (`HousePad.Door`). If a house cannot be reached on foot, only that one moves.

With an empty `HouseDesigns`, all sixteen are burrows again. The treehouses are no longer placed, but their prefabs and slots remain. Burrow figures below are from before the houses were enlarged.

Run RainforestSetup.GenerateDressing before validation. It rebuilds PF_House_Hobbit_A, PF_House_Hobbit_B, PF_House_Treehouse_A and PF_House_Treehouse_B in Placeholders/Houses, assigns both arrays in A/B order and sets HouseCount to 16. The source FBXs stay in Tripo. The wrappers use embedded base color or extract the original JPEG beside the model. Each has a ground-level DeliveryPoint, HouseSign, solid boxes and a shadowless DoorGlow.

Stream 63 shuffles three of each type independently of site selection. Each type cycles A/B/A. Sites use HouseSpacing 90 m, stay HouseStartDistance 110 m from the start and occupy at least three quadrants. Burrows use a 1.35x scale (11.34 m maximum horizontal span), sink 0.5265/0.486 m and have a rear and side berm up to 1.82 m high. DeliveryPoint stays 1.5 m beyond the scaled entrance. Treehouse spans remain 8.6/8.9 m. Treehouses sink 0.22/0.58 m to seat the trunk and stairs. ValidateDressing reports variant and mesh contact alongside the foot access and wall clearance. A separate flood checks every drop-off against the finished terrain and solid obstacles with a 0.39 m courier radius.

Off-route knolls use 27 m noise cells with up to 4.5 m peak-to-trough variation. Swells and roots add 0.55 and 0.13 m amplitudes at 10 and 4 m. Relief fades over 14 m around tracks, rivers and the start, and 7 m at house footprints and landings. Grounding blends over 2.5 m. Riverbanks are shaped so players can step off a boat anywhere: the bed rises over the last Shallows (5.5 m) to the water's edge, a nearly flat beach follows (BeachWidth 3 m, BeachRise 0.55 m), then the land climbs at ValleySlope (20 degrees) at most until it meets the natural ground, up to 32 m away. Hollows beside the river are filled above the water. The gorges at the map edge stay steep. Validation fails a map with a bank over 32 degrees or ground below the water within 14 m of the river, away from bridges. The bank uses the existing riverbed, bank mud and moss layers.

## Runtime

Assign Settings/RainforestMapSettings.asset to DeliveryGame.World.RainforestMapGenerator at the world origin with identity rotation and scale. Gameplay calls Generate(1). The generator builds the layout, passes its RainforestLayoutData snapshot to ForestDressing, runs optional IMapDressingStage extensions, fills MapLayout and raises MapReady. Clear removes generated children and owned assets and restores lighting and fog. GameWorld uses the same settings and requires no dressing references on the scene instance. Only the standalone test scene needs RainforestFlyCamera.

LayoutRandom streams 101 through 111 drive canopy regions and scatter independently of layout. The stage paints the generated terrain alphamaps without changing heights. It transforms local renderer and box bounds using each placed house's current transforms, reserves 1.65 m beyond those oriented bounds for trunks, large rocks and logs, and protects a 2.7 m wide by 3 m deep pocket centered on the drop-off. Understory keeps normal scale all the way to the walls. Each house needs at least one trunk and 30 plants in the 1.65 to 8 m band. Sparse sites get extra tree candidates at normal spacing. The full crown footprint also stays outside the start clearing. Trunks, large stones and plants avoid the track surfaces. Random trunk candidates use 7.6 m spacing in ordinary forest and 5.8 m in dark forest. Inside the ways, spacing increases to 10.8 m and 7.6 m respectively. Boundary bands use 8.3 m. Streams 136 and 137 grow trees and brush at bends. Sightline blockers can approach within 5.5 m. Trail edges receive no extra rows of trees. Canopies can overhang paths above walking height.

## The realistic look

Everything in the forest shares one look, kept in `Resources/ForestLook.hlsl`: photo surfaces laid on from three sides (so models keep their simple shapes and need no new textures), moss, wet gloss, light through leaves, and one way of lighting. `ForestWind.shader` uses it for trees, plants and stones, `ForestGround.shader` for the terrain, `ForestThing.shader` for what people made (boat, houses, packages, couriers, hand lights). `ForestThingSetup.Dress` gives a material that last shader; the setup scripts call it, so a rebuilt prefab keeps the look. The photos are in `Resources/Surfaces`, CC0, see `SOURCE.txt` there.

`ForestHorizon.hlsl` holds the color of the air in every direction. The sky and the haze on far trees both use it, so treetops melt into the sky behind them and never stand out brighter than it; change it there, not in one of the two.

`ForestLook.cs` hands the shaders their textures and sky colors and adds the pass of `ForestHaze.shader`: haze that turns golden toward the sun, low mist on the river, and sun shafts read from the shadow map (half size, up to 48 m away). `ForestRenderer.Picture.cs` grades the result (ACES, bloom, vignette, film grain). ACES swallows very dark tones, so judge the night in a build and not only in the editor; the daynight playtest fails when it gets much brighter than the chosen 12 of 255 on average. Light from lamps is evened out in `ForestLight`: less glare beside the lamp, more reach.

Each biome has a look of its own in the settings (`Dark`, `Rain`, `Mist`). `ForestRenderer.Mood` blends it in by day; at night only the fog stays thicker. `melt` in `ForestLook.cs` is how light far trees are against the sky: dark shapes at night, almost gone in thick mist.

None of this touches the layout. `DeliveryGame.World.ForestSkin` lists the kinds of surface.

## Mist, fireflies and fallen giants

`ForestDressing.Air.cs` places low mist along the rivers and fireflies near water, fallen leaves and trunks. They are flat sheets in one mesh per 48 m tile and kind; `Resources/ForestAir.shader` turns them to the camera and moves them. `ForestRenderer.Air.cs` draws them. How strong each one is belongs to the time of day: `Mist`, `Rays`, `Fireflies` and `Shine` in the sky settings (`Day`, `Golden`, `Dusk`, `Night`, `Dawn`). `Shine` is the glow of about a third of the mushroom groups.

`ForestDressing.Giants.cs` lays a huge fallen trunk over the way to a house, low end on the ground, high end against a tree, with at least 2.1 m of head room. They stay 9 m away from the first trail, where the Bellringer walks. A map needs at least three of them to pass validation; where no spot fits, a house has none. `FallenGiants` in the settings turns them off.

## Ground carpet

How full the forest is: `Vegetation` in the settings (1.2 = 20 % more trees, plants and ground cover than the first version; at 1 it grows the first version). Extra trees go into the widest gaps first. `ForestDressing.OpenGround.cs` then grows thickets wherever nothing knee-high stands within `OpenGround` metres. `ClearingRadius` is the small gap at the old start point; the crew arrives by boat, so the 18 m clearing of the layout (`StartRadius`) only levels the ground there now.

ForestDressing.GroundCover.cs covers the whole floor with instanced clumps from four procedural meshes (grass, fern, leafy, clover) in three green materials. GenerateDressing saves them under World/GroundCover and rebuilds them in place on each run, so change GroundCoverKit.cs rather than the assets. Empty slots are built at runtime. Each clump has up to 160 triangles: a closed mat of eight broad leaves over the soil, with upright growth spread across it. CarpetSpacing (0.48 m) sets density and CarpetDistance (68 m) sets the draw range. Stream 114 drives the scatter.

Clumps are 0.40 to 0.65 m tall, about a quarter lower on the track, 0.15 to 0.25 m at doorways and 0.08 to 0.18 m in the start clearing. River water, the bridge, house walls and the cores of trunks, stones and logs stay empty. House outlines are measured from the mesh below 0.75 m, so the four Tripo house FBXs are imported as readable. Houses without readable meshes use their box colliders. The carpet has no colliders and casts no shadows. An emission gradient (Glow in GroundCoverKit.cs) keeps it green in unlit canopy shade. URP strips the _EMISSION keyword from saved materials unless the RealtimeDirectEmission flag is set, so always go through GroundCoverKit.EnableGlow. Runtime copies of the low art plants get a fainter glow from their own base map.

KneePlants (6500 candidates, stream 115) adds art plants at 0.55 to 0.95 scale between the thickets, mostly in dark zones, plus a row along the riverbanks. `ForestGround.shader` draws the soil: mud, leaf litter and moss from the terrain's painted layers.

## Forest floor, moss and wind

`ForestDressing.Floor.cs` decides where fallen leaves lie: patches that follow the seed, thicker around the big trees, never on the river bank, at doors or in the clearing. There the carpet uses the `Litter` and `Sorrel` kinds of `GroundCoverKit` instead of knee-high green. Moss cushions and mushrooms (`FloorKit.cs`) stand in the same patches. None of it has a collider, and nothing changes the layout, the trees or the walking routes.

`Resources/ForestWind.shader` draws the forest models in the shared look; its shadow and depth passes are those of URP Lit. `ForestWind.hlsl` moves the vertices in the wind and grows moss on wood and stone near the ground and on top. `ForestDressing.Enliven` sets both per model from its measured size: only the crown of a tree moves, plants bend from the foot, vines swing from the top. Bamboo and lianas stand still; moving bamboo would give the stalker away. `Resources/ForestWind.mat` keeps the instanced shader variants in player builds (menu `Delivery Game > World > Save ground cover and wind material`). When URP is upgraded, compare the passes in the shader with the new `Lit.shader`.

`ForestSkin` in `ForestWind.hlsl` decides what each model is made of and lays the photo surfaces of `ForestLook.hlsl` over its plain colors. `ForestRoots` and `ForestWave` in the same file bend the roots to the ground and move the leaves; the forward pass calls them one after the other, so that the surface stays put on a swaying plant.

Settings: `Litter` (0 = green everywhere), `Wind` (0 = still), `Moss` (0 = none). All shapes and textures are generated in code; no outside assets.

Under trees with roots it is so dark that bare soil and dead leaves looked like a black hole. `GreenFeet` marks those spots: no leaves fall there, and low plants in brighter greens (`ShadeKinds`, `ShadeGlow`) cover the whole foot.

## Roots on bumpy ground

No tree, stump or root cluster may show air under its roots, and roots are solid.

- **Shape.** Delivery Game > World > Measure tree roots (RootSetup.cs) reads the art and writes Settings/TreeRoots.asset. Corners on the underside of a root are drawn down into the soil, so the root itself tapers into the ground. The foot is buried 0.6 m. PF_Env_CanopyTree_A is the open tree: its roots are stretched 0.9 m taller, so a player can walk under the trunk. Of two legs with less than `LegsApart` between them only the thicker one stays. Run the menu item again after changing a tree model, or the game keeps using the old one.
- **Ground.** The trunk stays upright. The model is slanted (a shear, so nothing moves sideways) until its foot follows the hill. Then everything below about 3 m bends to the ground right under it: ForestRoots in ForestWind.hlsl does it for the picture, Bend in ForestDressing.Roots.cs for the collider. Keep the two the same.
- **Collision.** Each foot has its own mesh collider named Roots, with the bent shape. Closed trees keep a capsule down to the ground as a solid core. In the open tree it starts above the players. All of them together take about 0.3 s to make.
- **Placing.** A tree turns in steps of 45 degrees until no root lies on a trail, a van route, a doorstep or in open water. The roots of two trees keep `RootsApart` between them, so there is always a way through. Open trees are rare and stand at least `OpenApart` from each other. Rocks and logs keep clear of them.
- **Check.** ScanRoots looks up from the ground every 20 cm under every tree, and tries to walk a player under every open one. The validation fails on a single gap. The cliff around the map, where nobody can go, is left out.

## Lianas

ForestDressing.Lianas.cs strings lianas from trunk to trunk after everything else is placed (stream 116), so it never moves other props. River spans come first, then every tree tries up to two neighbours 4 to 15.5 m away. LianaKit bends one straight piece into eleven sagging ropes and two loose ends when the map is built, and each gap uses the nearest shape, stretched to fit. Both ends sit in the middle of the wood, with a turn of vine around the trunk. TrunkShapes holds the measured trunk of each tree model, because the trunks curve.

Lianas have no colliders. They keep 2.3 m above the ground, 3.4 m above tracks, van routes and bridges, and 3.3 m above the water, and stay out of the start clearing and house pockets. ValidateLianas measures the bent meshes against those limits and writes the counts. LianaChance, RiverLianaSpacing and LianaDistance in the settings control the amount and draw distance.

The model is LianaPiece_A, made with Tripo HD v3.1 (source and settings in ArtSource/Environment/Rainforest/blender/process_liana.py). After changing it or any tree model, run process_liana.py in Blender if needed, then "Delivery Game > World > Set up liana model", which bakes the piece, its material and TrunkShapes. A replacement runs along +Z from 0 to LianaPieceLength metres with its core on the axis. Keep it light (2,400 triangles now), because long spans repeat it up to about sixteen times. An empty slot uses a built-in twisted vine.

## Replacement slots

GenerateDressing fills empty slots with reusable assets under Placeholders and preserves assigned replacements. At runtime empty slots get transient equivalents. Use ground-center pivots, unit root scale, static MeshFilter and MeshRenderer children, and instancing-compatible materials. Supply an upright capsule for each trunk. Separate upper crowns from lower geometry for tighter footprint tests. A single mesh spanning trunk and canopy reserves its full width near paths. Root LODGroup transitions use approximate distance at a 60 degree field of view. Plants and small stones contribute no colliders.

| Group | RainforestMapSettings fields |
|---|---|
| Trees | PF_Env_CanopyTree_A, PF_Env_CanopyTree_B, PF_Env_Palm_A |
| Understory | PF_Env_Broadleaf_A, PF_Env_Bush_A |
| Ground cover | PF_Env_Fern_A, PF_Env_Undergrowth_A |
| Rocks | PF_Env_Rock_L_A, PF_Env_Rock_L_B, PF_Env_Rock_S_A |
| Waterline | PF_Env_WaterPlant_A (stems extend below the waterline) |
| Fallen timber | PF_Env_FallenLog_A (long axis +Z, root BoxCollider) |
| Creepers | PF_Env_Vine_A (upper attachment pivot, strands extend down) |
| Ground | TL_RainforestLeafLitter, TL_RainforestDirtPath, TL_RainforestMud, TL_RiverbankMud, TL_Riverbed |
| River | Water accepts M_Env_RiverWater. The opaque fallback is #14282C. |
| Buildings | HouseDesigns holds one building per name in HouseLabels: ground-centered, facing +Z, with Ground (the widest side) and Door (where its step is). Without it, HobbitHousePrefabs and TreehousePrefabs accept ground-centered buildings facing +Z. When both arrays are empty, Houses supplies legacy prefabs or an empty Houses array uses PF_House_Placeholder behavior. |

The original RainforestRoundedPlaceholder meshes automatically use the rich runtime kit until GenerateDressing replaces their references. Generated leaf surfaces use two-sided matte materials. Large rocks and logs use the root box if supplied. Water plants and bank logs may enter the river mask, with crossings and tracks still reserved.

BankPlantSpacing sets the spacing of bank samples in meters (default 1.15). ForestLogAttempts (210) and ExtraTuftAttempts (65000) control additional scatter candidates before exclusions. Counts vary with clearance. Validation expects logs on both land and water.

BridgeDeck, BridgeRamp, Ford and StartDepot retain the 01a contracts. The five TerrainLayer fields supersede the original ground and track materials. Track paint and the vegetation clearing field are checked for a 25 m setback.

## Light and performance

The stage reuses an enabled scene directional light, preferring WorldSun. The light, sky, ambient color and fog follow the time of day, see Gameplay/GP-06-day-night.md. Without a clock the map shows daytime. The sun stands ahead of players who arrive by boat, so the river lies in the light. Unlit houses get shadowless #D09A45 door lights. The main camera inside SafeZone_Warehouse blends to 20 percent density over one second. Warehouse lights are left alone. The trigger must exist when Generate runs.

ForestRenderer submits GPU instances in 24 m chunks to Camera.main. Default chunk-center ranges are 50 m for cover, 70 m for plants and 150 m for trees and large stones. Aerial captures draw all chunks without fog. Graphics hardware must support instancing. A null graphics device still allows CPU validation.

## Reviewer workflow

Run separate Unity sessions with the project closed elsewhere. Use the prefix DeliveryGame.World.EditorTools.RainforestSetup. for each -executeMethod below. Use -batchmode -projectPath <project> and add -quit for setup commands only. Validation exits with 0 on success and 1 on failure.

1. Generate rebuilds the standalone Scenes/RainforestGeneratorTest.unity and supplies missing 01a assets. Skip this step if the test scene already exists.
2. GenerateDressing creates missing placeholder assets and wires the shared settings into the test scene. Enter Play for WASD, Q/E, right mouse look and Shift acceleration.
3. Validate runs seed 1 layout checks and writes Docs/Terrain/validation.txt, seed-1.png, seed-1-start.png and a versioned determinism-baseline-v6.txt after success. Rerun in a fresh process for a persisted comparison.
4. ValidateDressing generates twice and writes Docs/Terrain/dressing-validation.txt with hashes, generation times, counts and clearance checks. Use a graphics device for the nine 1920 x 1080 renders. With -nographics the report records the skip. The editor menu is Delivery Game > World > Validate rainforest dressing.

Images in Docs/Terrain use dressing-topdown-seed1.png, dressing-aerial-seed1.png and dressing-eye-{clearing,trail,darkzone,house,hobbit,treehouse,river}-seed1.png. Eye height is 1.45 m. Hobbit and treehouse cameras look from 14 and 12 m away. The trail view looks toward house 0 from 20 m in the forest. Each chooses a front angle within 30 degrees without changing vegetation. Only the top-down PNG gets a shadow lift.

Validation checks tree presence in every 50 m square and all four boundary bands, plus mean horizontal nearest-neighbor spacing across the map and in dark zones. The collider audit scans the active ForestDressing subtree for trunk capsules and large stone and log boxes. Layout objects are siblings and inactive fallback templates are excluded.

## Bamboo

`ForestDressing.Bamboo.cs` plants about 46 groves on seed 1 near trails and routes, at least 34 m apart, from cane meshes made in `Shared/BambooKit.cs`. Their middles are kept free and are listed in `MapLayout.AmbushSpots`, where the bamboo stalker stands (see `Gameplay/GP-08-bamboo-stalker.md`). `MapLayout.LowCrowns` lists the palm and understory crowns that hide a player from it. Groves are not part of the layout hash.

## Limits

Only seed 1 is tuned. The trail uses seeded spline guides and houses use seeded rejection sampling across the interior. Terrain and route checks are analytic. The local house test supports upright box colliders. Visibility samples doors and roof centers from ten clearing positions against terrain and trunks. Dark-zone validation estimates overhead cover from crown bounds. Review the renders for actual brightness, sightlines and material quality, and check walking and warehouse fog in play mode. The standalone preview cannot test the warehouse.
