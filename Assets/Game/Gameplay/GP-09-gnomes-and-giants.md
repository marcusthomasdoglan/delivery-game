# GP-09: gnomes, Bellringer and Hedgegrin

All three are in `Assets/Game/Scenes/RainforestCoop.unity`, next to the bamboo stalker (GP-08).

- **Gnome squad** (`GnomeSquad.cs`): eight gnomes in the small clearing. The lobby camera looks at them, so
  the lobby shows rainforest seed 1 until a session starts and the host picks a map.
- **Bellringer** (`BellringerPatrol.cs`): a giant that walks up and down the first trail. Its place comes from the shared
  session clock, so nothing extra goes over the network.
- **Hedgegrin, not in the game for now** (switched off in the scene until the map is approved; tick `HedgegrinAmbush` on `RunSession` to bring it back) (`HedgegrinAmbush.cs`, on `RunSession`): a bush that jumps out within 4 m, chases for up to 14 s, then runs off.
  It hides again out of sight near a player (`MapLayout.Lairs`), so it can wait behind any bend.
  The host moves it. It does not hurt anyone yet, and leaves alone players who are seated, held or caught.
- `Delivery Game > Set up rainforest co-op scene` adds all of them. Art sources are in `ArtSource/Monsters`.
- `Tools/Run-Playtest.ps1 -Mode forestcoop` checks that host and client both have them, also after New Run.
