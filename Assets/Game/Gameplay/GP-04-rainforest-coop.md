# Rainforest co-op

Open `Assets/Game/Scenes/RainforestCoop.unity` and press Play, then Host. A second
copy of the game joins with the host's IP address (UDP 7777). `GameplayTest` stays
the flat test course.

- **Delivery Game > Set up rainforest co-op scene** builds or refreshes the scene.
- `RunSession.seedPool` holds 36 maps that passed every rainforest check. About a
  third of random seeds fail one (steep steps, or houses that cannot be reached on
  foot) and one took 82 s to generate, so New Run does not use arbitrary seeds.
- `PackageSpawner.followPlayerSpawn` places packages in front of the start point.
- The forest draws for `Camera.main`, so player cameras are tagged MainCamera.
- The host checks reach against the newest received player position, because the
  smoothed one trails for about a second after a map load.

## Automated playtest

Build with `DeliveryGame.Testing.EditorTools.PlaytestBuild.SetupAndBuild`, then run
`Tools/Run-Playtest.ps1 -Mode coop | forestcoop | forest | seeds | colors`.

## Still open

- Play over the internet and on slower PCs has not been tested.
- The game freezes for 3 to 4 seconds while a map generates; there is no loading screen.
- The truck, monsters and the courier model are not in the game yet.
