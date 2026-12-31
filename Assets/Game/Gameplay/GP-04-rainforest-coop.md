# Rainforest co-op

Open `Assets/Game/Scenes/RainforestCoop.unity` and press Play, then Host. A second
copy of the game joins with the host's IP address (UDP 7777). `GameplayTest` stays
the flat test course.

- **Delivery Game > Set up rainforest co-op scene** builds or refreshes the scene.
- `RunSession.seedPool` holds 76 maps that passed every rainforest check. About two in
  five random seeds fail one (a steep riverbank, steep steps, thin tree cover, or houses that cannot be reached on
  foot), so New Run does not use arbitrary seeds. After a terrain change, check maps with
  `-Mode pool -Seeds 1,2,3` and put the GOOD ones in `RainforestCoopSetup.CheckedSeeds`.
- For now every run uses map 1: `RunSession.forceSeed` is on in the scene. Work goes into that map until it is
  approved. Then check the pool again (it was made for the smaller map), turn `forceSeed` off, and put
  the other seeds back into the `forest` and `chase` playtests.
- `PackageSpawner.followPlayerSpawn` places packages in front of the start point.
- The forest draws for `Camera.main`, so player cameras are tagged MainCamera.
- The host checks reach against the newest received player position, because the
  smoothed one trails for about a second after a map load.

## Automated playtest

Build with `DeliveryGame.Testing.EditorTools.PlaytestBuild.SetupAndBuild`, then run
`Tools/Run-Playtest.ps1 -Mode coop | forestcoop | boat | beach | forest | seeds | colors | daynight | lights | pool`.

## Still open

- Play over the internet and on slower PCs has not been tested.
- The game freezes for about 15 seconds while the map generates; there is no loading screen.
  `RunSession.readyTimeout` is 60 s so slower PCs are not left behind.
- Entering by land (the truck) and the courier model are not in the game yet.
